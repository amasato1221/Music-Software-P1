using MusicSoftware.Core.Modes;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>キー・速度のショートカット（Shift+矢印など、Issue #185）のテスト。</summary>
public class PlayerKeyboardTests
{
    private readonly PlayerFixture _f = new();

    private static KeyInput Key(string key, bool ctrl = false, bool shift = false) => new(key, true, false, ctrl, shift, false);

    [Theory]
    [InlineData("Up", 1, 1.0)]
    [InlineData("Down", -1, 1.0)]
    [InlineData("Right", 0, 1.05)]
    [InlineData("Left", 0, 0.95)]
    public void Shiftと矢印でキーと速度を変える(string key, int pitch, double speed)
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.True(vm.HandleKey(Key(key, shift: true)));
        Assert.Equal(pitch, vm.PitchSemitones);
        Assert.Equal(speed, vm.Speed, 3);
        Assert.Equal(new PlayerSettings().Volume, vm.Volume, 3);   // 音量は変えない
    }

    [Fact]
    public void ShiftとHomeでキー_ShiftとEndで速度を元に戻す()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PitchSemitones = 3;
        vm.Speed = 0.8;
        Assert.True(vm.HandleKey(Key("Home", shift: true)));
        Assert.Equal(0, vm.PitchSemitones);
        Assert.Equal(0.8, vm.Speed, 3);
        Assert.True(vm.HandleKey(Key("End", shift: true)));
        Assert.Equal(1.0, vm.Speed, 3);
    }

    [Fact]
    public void キーと速度は範囲で止まる()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PitchSemitones = 12;
        vm.Speed = 2.0;
        vm.HandleKey(Key("Up", shift: true));
        vm.HandleKey(Key("Right", shift: true));
        Assert.Equal(12, vm.PitchSemitones);
        Assert.Equal(2.0, vm.Speed, 3);
    }

    /// <summary>キー・速度の判定：A=Shift &amp;&amp; B=!Ctrl（条件の組み合わせ。真真だけがキー・速度、ほかは今までの操作）。</summary>
    [Theory]
    [InlineData(true, false, "pitch")]
    [InlineData(true, true, "volume")]   // Ctrl+Shift+↑ は今までどおり音量
    [InlineData(false, true, "volume")]
    [InlineData(false, false, "volume")]
    public void 上キーはShiftだけのときキー_それ以外は音量(bool shift, bool ctrl, string expected)
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.Volume = 0.5;
        Assert.True(vm.HandleKey(Key("Up", ctrl, shift)));
        Assert.Equal(expected == "pitch" ? 1 : 0, vm.PitchSemitones);
        Assert.Equal(expected == "pitch" ? 0.5 : 0.55, vm.Volume, 3);
    }

    [Theory]
    [InlineData(true, false, "speed")]
    [InlineData(true, true, "next")]
    [InlineData(false, true, "next")]
    public void 右キーはShiftだけのとき速度_Ctrlなら次の曲(bool shift, bool ctrl, string expected)
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayTrack(vm.Tracks[0]);
        Assert.True(vm.HandleKey(Key("Right", ctrl, shift)));
        Assert.Equal(expected == "speed" ? 1.05 : 1.0, vm.Speed, 3);
        Assert.Equal(expected == "next" ? vm.Tracks[1] : vm.Tracks[0], vm.CurrentTrack);
    }

    [Theory]
    [InlineData("Down", true)]
    [InlineData("Left", true)]
    [InlineData("Home", true)]
    [InlineData("End", true)]
    public void CtrlとShiftを両方押したDownLeftHomeEndはキー速度を変えない(string key, bool ctrl)
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PitchSemitones = 2;
        vm.Speed = 1.5;
        vm.HandleKey(Key(key, ctrl, shift: true));
        Assert.Equal(2, vm.PitchSemitones);
        Assert.Equal(1.5, vm.Speed, 3);
    }

    [Theory]
    [InlineData("Home")]
    [InlineData("End")]
    public void ShiftなしのHomeとEndは何もしない(string key)
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.False(vm.HandleKey(Key(key)));
    }
}
