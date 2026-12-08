using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests.Drums;

/// <summary>DrumPlayer のテスト。</summary>
public sealed class DrumPlayerTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private DrumLibrary Lib() => DrumTestUtil.Library(_dir);

    private static float Peak(DrumPlayer player, int frames = 256)
    {
        var buffer = new float[frames * 2];
        Assert.Equal(buffer.Length, player.Read(buffer));
        return buffer.Max(Math.Abs);
    }

    /// <summary>取り込んだ音（値 0.5 が frames フレーム）を鳴らす楽器を作る。</summary>
    private DrumPlayer UserSoundPlayer(int frames = 480)
    {
        Directory.CreateDirectory(Path.Combine(_dir.Path, "user"));
        DrumTestUtil.WriteWav(Path.Combine(_dir.Path, "user", "s.wav"), frames: frames);
        return new DrumPlayer(Lib(), "ドラム音: s.wav");
    }

    [Fact]
    public void 作成_nullは例外_音色がドラムでなければ既定のキット()
    {
        Assert.Throws<ArgumentNullException>(() => new DrumPlayer(null!));
        using var a = new DrumPlayer(Lib());
        Assert.Equal(DrumLibrary.DefaultKitPreset, a.PresetName);
        using var b = new DrumPlayer(Lib(), "ピアノ");
        Assert.Equal(DrumLibrary.DefaultKitPreset, b.PresetName);
        using var c = new DrumPlayer(Lib(), "ドラム: エレクトロ");
        Assert.Equal("ドラム: エレクトロ", c.PresetName);
        Assert.Equal(48000, c.WaveFormat.SampleRate);
        Assert.Equal(2, c.WaveFormat.Channels);
        Assert.Contains("ドラム: エレクトロ", c.PresetNames);
    }

    [Fact]
    public void NoteOn_音がある音だけ鳴り_最後まで鳴ると消える()
    {
        using DrumPlayer player = UserSoundPlayer(300);
        player.NoteOn(36, 1f);
        Assert.Equal(1, player.ActiveVoices);
        Assert.Equal(0.5f, Peak(player), 3);
        Assert.Equal(1, player.ActiveVoices); // 256 フレームではまだ終わらない
        Peak(player);
        Assert.Equal(0, player.ActiveVoices);
        Assert.Equal(0f, Peak(player));
    }

    [Fact]
    public void NoteOn_強さ0_音のない音は鳴らさない()
    {
        using var player = new DrumPlayer(Lib());
        player.NoteOn(36, 0f);
        player.NoteOn(60, 1f);
        Assert.Equal(0, player.ActiveVoices);
    }

    [Fact]
    public void NoteOn_長さ0の音は鳴らさない()
    {
        using DrumPlayer player = UserSoundPlayer(0);
        player.NoteOn(36, 1f);
        Assert.Equal(0, player.ActiveVoices);
    }

    [Fact]
    public void NoteOn_強さで音量が変わり_NoteOffでは止まらない()
    {
        using DrumPlayer player = UserSoundPlayer();
        player.NoteOn(36, 0.5f);
        player.NoteOff(36);
        Assert.Equal(1, player.ActiveVoices);
        Assert.Equal(0.25f, Peak(player), 3);
    }

    [Fact]
    public void ハイハット_閉じると開いた音が止まる()
    {
        using var player = new DrumPlayer(Lib());
        player.NoteOn(46, 1f);
        player.NoteOn(36, 1f);
        Assert.Equal(2, player.ActiveVoices);
        player.NoteOn(42, 1f);
        Assert.Equal(2, player.ActiveVoices); // 開いたハイハットが消え、閉じた音が増える
        player.NoteOn(46, 1f);
        player.NoteOn(44, 1f);
        Assert.Equal(3, player.ActiveVoices);
    }

    [Fact]
    public void 同時に鳴らせる数を超えると古い音から消す()
    {
        using DrumPlayer player = UserSoundPlayer();
        for (int i = 0; i < DrumPlayer.MaxVoices + 3; i++)
        {
            player.NoteOn(36, 1f);
        }

        Assert.Equal(DrumPlayer.MaxVoices, player.ActiveVoices);
        player.AllNotesOff();
        Assert.Equal(0, player.ActiveVoices);
    }

    [Fact]
    public void 音量のコントロールチェンジ()
    {
        using DrumPlayer player = UserSoundPlayer();
        player.SetControl(7, 0.5f);
        player.SetPitchBend(2); // 何もしない
        player.SetControl(10, 0f); // 音量以外は無視
        player.NoteOn(36, 1f);
        Assert.Equal(0.25f, Peak(player), 3);

        player.SetControl(7, float.NaN); // 数でなければ 1
        player.AllNotesOff();
        player.NoteOn(36, 1f);
        Assert.Equal(0.5f, Peak(player), 3);
    }

    [Fact]
    public void LoadPreset_使えない音色名なら変えない()
    {
        using var player = new DrumPlayer(Lib());
        player.NoteOn(36, 1f);
        player.LoadPreset("ドラム: ないキット");
        Assert.Equal(DrumLibrary.DefaultKitPreset, player.PresetName);
        Assert.Equal(1, player.ActiveVoices);
        player.LoadPreset("ドラム: エレクトロ");
        Assert.Equal("ドラム: エレクトロ", player.PresetName);
        Assert.Equal(0, player.ActiveVoices);
    }

    [Fact]
    public void 破棄したら無音で_鳴らさない()
    {
        DrumPlayer player = UserSoundPlayer();
        player.NoteOn(36, 1f);
        player.Dispose();
        Assert.Equal(0, player.ActiveVoices);
        player.NoteOn(36, 1f);
        Assert.Equal(0, player.ActiveVoices);
        Assert.Equal(0f, Peak(player));
    }
}
