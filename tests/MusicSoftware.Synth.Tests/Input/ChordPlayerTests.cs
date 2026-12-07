using MusicSoftware.Audio.Music;
using MusicSoftware.Synth.Input;

namespace MusicSoftware.Synth.Tests.Input;

/// <summary>ChordPlayer（鍵盤1つでコード）のテスト。</summary>
public class ChordPlayerTests
{
    [Fact]
    public void 構成音_基本形と転回形()
    {
        Assert.Equal(new[] { 60, 64, 67 }, ChordPlayer.BuildNotes(60, ChordTypes.Major, 0));
        Assert.Equal(new[] { 64, 67, 72 }, ChordPlayer.BuildNotes(60, ChordTypes.Major, 1));
        Assert.Equal(new[] { 67, 72, 76 }, ChordPlayer.BuildNotes(60, ChordTypes.Major, 2));
        Assert.Equal(new[] { 64, 67, 70, 72 }, ChordPlayer.BuildNotes(60, ChordTypes.Seventh, 1));
    }

    [Fact]
    public void 構成音_2音のコードは1回までしか転回しない()
    {
        // パワーコード（2音）の第2転回形は第1転回形と同じ
        Assert.Equal(new[] { 67, 72 }, ChordPlayer.BuildNotes(60, ChordTypes.Power, 2));
    }

    [Fact]
    public void 構成音_範囲外の音は除く_nullは例外()
    {
        Assert.Equal(new[] { 124 }, ChordPlayer.BuildNotes(124, ChordTypes.Major, 0));
        Assert.Empty(ChordPlayer.BuildNotes(125, ChordTypes.Major, 1));
        Assert.Throws<ArgumentNullException>(() => ChordPlayer.BuildNotes(60, null!, 0));
    }

    [Fact]
    public void コード名_転回形は分数コード()
    {
        Assert.Equal("C", ChordPlayer.ChordName(60, ChordTypes.Major, 0));
        Assert.Equal("C/E", ChordPlayer.ChordName(60, ChordTypes.Major, 1));
        Assert.Equal("Am7/E", ChordPlayer.ChordName(57, ChordTypes.MinorSeventh, 2));
        Assert.Equal("F", ChordPlayer.ChordName(125, ChordTypes.Major, 1));   // 音がないときはルートだけ
    }

    [Fact]
    public void 設定_範囲外は丸める_nullは例外()
    {
        var p = new ChordPlayer { Inversion = 9 };
        Assert.Equal(ChordPlayer.MaxInversion, p.Inversion);
        p.Inversion = -1;
        Assert.Equal(0, p.Inversion);
        Assert.Throws<ArgumentNullException>(() => p.Type = null!);
        Assert.Same(ChordTypes.Major, p.Type);
    }

    [Fact]
    public void オフ_押した鍵盤の音だけ()
    {
        var p = new ChordPlayer();
        Assert.Equal(new[] { 60 }, p.Press(60));
        Assert.Equal(new[] { 60 }, p.Release(60));
    }

    [Fact]
    public void オン_コードの音を鳴らし_離すと止める()
    {
        var p = new ChordPlayer { Enabled = true, Type = ChordTypes.Minor };
        Assert.Equal(new[] { 57, 60, 64 }, p.Press(57));
        Assert.Equal(1, p.PressedKeyCount);
        Assert.Equal(new[] { 57, 60, 64 }, p.Release(57));
        Assert.Equal(0, p.PressedKeyCount);
    }

    [Fact]
    public void 同じ鍵盤の2回目と_押していない鍵盤の離鍵は何もしない()
    {
        var p = new ChordPlayer { Enabled = true };
        p.Press(60);
        Assert.Empty(p.Press(60));
        Assert.Empty(p.Release(62));
    }

    [Fact]
    public void 共通の音は最後の鍵盤を離すまで鳴らし続ける()
    {
        var p = new ChordPlayer { Enabled = true };
        Assert.Equal(new[] { 60, 64, 67 }, p.Press(60));          // C
        p.Type = ChordTypes.Minor;
        Assert.Equal(new[] { 57 }, p.Press(57));                  // Am（C・E は鳴っている）
        Assert.Equal(new[] { 67 }, p.Release(60));                // C を離す → G だけ止まる
        Assert.Equal(new[] { 57, 60, 64 }, p.Release(57));
    }

    [Fact]
    public void 押している間に設定を変えても_押したときの音を止める()
    {
        var p = new ChordPlayer { Enabled = true };
        p.Press(60);
        p.Enabled = false;
        Assert.Equal(new[] { 60, 64, 67 }, p.Release(60));
    }
}
