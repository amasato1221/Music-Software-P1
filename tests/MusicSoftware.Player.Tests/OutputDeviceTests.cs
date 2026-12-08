using MusicSoftware.Audio.Modes;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>出力先のスピーカーを開いていないときの再生（メッセージを出して再生しない）。</summary>
public class OutputDeviceTests
{
    private readonly PlayerFixture _f = new();

    private static string Song(int i) => TestPaths.Song(i);

    /// <summary>PlayPause（停止中）の条件 A=曲がある、B=出力先を開いている の複数条件網羅。</summary>
    [Theory]
    [InlineData(true, true, true, 0)]     // 真・真：再生する
    [InlineData(true, false, false, 1)]   // 真・偽：メッセージを出して再生しない
    [InlineData(false, true, false, 0)]   // 偽・真：曲がない（メッセージなし）
    [InlineData(false, false, false, 0)]  // 偽・偽：曲がないので出力先は確かめない
    public void 再生_停止中(bool hasTracks, bool open, bool expectPlaying, int expectDialogs)
    {
        PlayerViewModel vm = _f.CreateWithTracks(hasTracks ? 1 : 0);
        _f.Output.IsDeviceOpen = open;

        vm.PlayPause();

        Assert.Equal(expectPlaying, vm.IsPlaying);
        Assert.Equal(expectDialogs, _f.Dialogs.Errors.Count);
        if (expectDialogs > 0)
        {
            Assert.Equal(OutputDeviceCheck.Message, _f.Dialogs.Errors[0]);
            Assert.Null(_f.Engine.LoadedPath);
        }

        if (!hasTracks)
        {
            Assert.Contains("再生する曲がありません", _f.Status.Messages);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 再生_一時停止から再開(bool open)
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        vm.PlayPause();
        Assert.Equal(PlaybackState.Paused, vm.State);
        _f.Output.IsDeviceOpen = open;

        vm.PlayPause();

        Assert.Equal(open ? PlaybackState.Playing : PlaybackState.Paused, vm.State);
        Assert.Equal(open ? 0 : 1, _f.Dialogs.Errors.Count);
        Assert.Equal(open ? "Play" : "Pause", _f.Engine.Calls[^1]);
    }

    [Fact]
    public void 再生中の一時停止は出力先を確かめない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        _f.Output.IsDeviceOpen = false;

        vm.PlayPause();

        Assert.Equal(PlaybackState.Paused, vm.State);
        Assert.Empty(_f.Dialogs.Errors);
    }

    /// <summary>PlayTrack の条件 A=一覧にある曲、B=出力先を開いている の複数条件網羅。</summary>
    [Theory]
    [InlineData(true, true, true, 0)]
    [InlineData(true, false, false, 1)]
    [InlineData(false, true, false, 0)]
    [InlineData(false, false, false, 0)]
    public void 曲を指定して再生(bool inList, bool open, bool expectPlaying, int expectDialogs)
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        _f.Output.IsDeviceOpen = open;

        vm.PlayTrack(inList ? vm.Tracks[1] : null);

        Assert.Equal(expectPlaying, vm.IsPlaying);
        Assert.Equal(expectDialogs, _f.Dialogs.Errors.Count);
        Assert.Equal(expectPlaying ? Song(1) : null, _f.Engine.LoadedPath);
    }

    /// <summary>AddFiles の条件 A=すぐ再生、B=曲を追加できた、C=出力先を開いている の判定条件・条件網羅。</summary>
    [Theory]
    [InlineData(true, true, true, true, 0)]
    [InlineData(true, true, false, false, 1)]
    [InlineData(true, false, false, false, 0)]
    [InlineData(false, true, false, false, 0)]
    public void 追加してすぐ再生(bool playNow, bool addable, bool open, bool expectPlaying, int expectDialogs)
    {
        PlayerViewModel vm = _f.CreateViewModel();
        _f.Output.IsDeviceOpen = open;

        vm.AddFiles([addable ? Song(0) : "/a/memo.txt"], playNow);

        Assert.Equal(expectPlaying, vm.IsPlaying);
        Assert.Equal(expectDialogs, _f.Dialogs.Errors.Count);
        Assert.Equal(addable ? 1 : 0, vm.Tracks.Count);
    }
}
