using MusicSoftware.Audio.Platform;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>メディアキー・タスクバー・Mac の「再生中」からの操作と、再生中の曲の知らせ（Issue #172）のテスト。</summary>
public class MediaControlTests
{
    private readonly PlayerFixture _f = new();

    [Fact]
    public void 作ると操作を受け取り始める_閉じると止めて曲なしを知らせる()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.True(_f.Media.HasSubscribers);
        vm.Dispose();
        Assert.False(_f.Media.HasSubscribers);
        Assert.Equal(NowPlayingInfo.Empty, _f.Media.Updates[^1]);
        vm.HandleMediaCommand(MediaCommand.PlayPause);   // 閉じた後は何もしない
        Assert.DoesNotContain("Play", _f.Engine.Calls);
    }

    [Fact]
    public void 操作はUIスレッドへ移してから行う()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        _f.Dispatcher.Immediate = false;
        _f.Media.Raise(MediaCommand.PlayPause);
        Assert.Equal(PlaybackState.Stopped, vm.State);
        _f.Dispatcher.RunPending();
        Assert.Equal(PlaybackState.Playing, vm.State);
    }

    [Fact]
    public void 再生一時停止は切り替える()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        _f.Media.Raise(MediaCommand.PlayPause);
        Assert.Equal(PlaybackState.Playing, vm.State);
        _f.Media.Raise(MediaCommand.PlayPause);
        Assert.Equal(PlaybackState.Paused, vm.State);
    }

    /// <summary>再生・一時停止は今の状態と違うときだけ切り替える（判定条件：命令の種類 × 再生中か）。</summary>
    [Theory]
    [InlineData(MediaCommand.Play, false, PlaybackState.Playing)]
    [InlineData(MediaCommand.Play, true, PlaybackState.Playing)]
    [InlineData(MediaCommand.Pause, true, PlaybackState.Paused)]
    [InlineData(MediaCommand.Pause, false, PlaybackState.Stopped)]
    public void 再生と一時停止は今と違うときだけ(MediaCommand command, bool playingBefore, PlaybackState expected)
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        if (playingBefore)
        {
            vm.PlayPause();
        }

        int calls = _f.Engine.Calls.Count;
        vm.HandleMediaCommand(command);
        Assert.Equal(expected, vm.State);
        if (command == MediaCommand.Play && playingBefore)
        {
            Assert.Equal(calls, _f.Engine.Calls.Count);   // すでに再生中なら何もしない
        }
    }

    [Fact]
    public void 一時停止中に再生で続きから()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        vm.PlayPause();
        vm.HandleMediaCommand(MediaCommand.Play);
        Assert.Equal(PlaybackState.Playing, vm.State);
    }

    [Fact]
    public void 次の曲_前の曲_停止()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.PlayPause();
        vm.HandleMediaCommand(MediaCommand.Next);
        Assert.Equal(TestPaths.Song(1), vm.CurrentTrack!.Path);
        vm.HandleMediaCommand(MediaCommand.Previous);
        Assert.Equal(TestPaths.Song(0), vm.CurrentTrack!.Path);
        vm.HandleMediaCommand(MediaCommand.Stop);
        Assert.Equal(PlaybackState.Stopped, vm.State);
    }

    [Fact]
    public void 知らない命令は何もしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.HandleMediaCommand((MediaCommand)99);
        Assert.Equal(PlaybackState.Stopped, vm.State);
    }

    [Fact]
    public void 曲と状態が変わるたびに知らせる()
    {
        _f.Tags.Infos[TestPaths.Song(0)] = new Models.TrackInfo("タイトル", "歌手", "アルバム", TimeSpan.FromSeconds(60), [1, 2, 3]);
        PlayerViewModel vm = _f.CreateWithTracks(1);
        _f.Media.Updates.Clear();

        vm.PlayPause();
        NowPlayingInfo playing = _f.Media.Updates[^1];
        Assert.Equal("タイトル", playing.Title);
        Assert.Equal("歌手", playing.Artist);
        Assert.Equal("アルバム", playing.Album);
        Assert.Equal([1, 2, 3], playing.Cover);
        Assert.True(playing.IsPlaying);
        Assert.True(playing.HasTrack);

        vm.PlayPause();
        Assert.False(_f.Media.Updates[^1].IsPlaying);
        Assert.True(_f.Media.Updates[^1].HasTrack);

        vm.RemoveAt(0);   // 曲を閉じる → 曲なし
        Assert.Equal(NowPlayingInfo.Empty, _f.Media.Updates[^1]);
    }
}
