using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Playlist;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>プレイリストの元に戻す・やり直し（Issue #171）のテスト。</summary>
public class PlaylistUndoTests
{
    private readonly PlayerFixture _f = new();

    private static string Song(int i) => TestPaths.Song(i);

    private static string[] Paths(PlayerViewModel vm) => vm.Tracks.Select(t => t.Path).ToArray();

    // ───────────── PlaylistManager.RestoreOrder ─────────────

    [Fact]
    public void 並びを戻す_null_例外() => Assert.Throws<ArgumentNullException>(() => new PlaylistManager(new Random(1)).RestoreOrder(null!));

    /// <summary>現在の曲 A=曲なし || B=新しい並びにある、の複数条件網羅（A真／A偽B真／A偽B偽）。</summary>
    [Theory]
    [InlineData(false, true, true)]    // 曲なし → 残った扱い
    [InlineData(true, true, true)]     // 現在の曲が並びにある → そのまま
    [InlineData(true, false, false)]   // 現在の曲が並びにない → 曲なし
    public void 並びを戻す_現在の曲(bool hasCurrent, bool keepCurrent, bool expected)
    {
        var m = new PlaylistManager(new Random(1));
        Track[] tracks = { new("/m/0.mp3"), new("/m/1.mp3"), new("/m/2.mp3") };
        m.Add(tracks);
        if (hasCurrent)
        {
            m.Select(0);
        }

        int changed = 0;
        m.CurrentChanged += (_, _) => changed++;
        Track[] order = keepCurrent ? new[] { tracks[2], tracks[0] } : new[] { tracks[2], tracks[1] };
        Assert.Equal(expected, m.RestoreOrder(order));
        Assert.Equal(order, m.Tracks);
        Assert.Equal(hasCurrent && keepCurrent ? tracks[0] : null, m.Current);
        Assert.Equal(hasCurrent && !keepCurrent ? 1 : 0, changed);
        Assert.Equal(hasCurrent && !keepCurrent ? false : hasCurrent, tracks[0].IsCurrent);
    }

    [Fact]
    public void 並びを戻す_シャッフル中は並びを作り直す()
    {
        var m = new PlaylistManager(new Random(1));
        Track[] tracks = { new("/m/0.mp3"), new("/m/1.mp3"), new("/m/2.mp3") };
        m.Add(tracks);
        m.Select(1);
        m.Shuffle = true;
        m.RestoreOrder(new[] { tracks[1], tracks[2] });
        Assert.Equal(2, m.PlayOrder.Count);
        Assert.Same(tracks[1], m.PlayOrder[0]);   // 現在の曲が先頭
        Assert.DoesNotContain(tracks[0], m.PlayOrder);
    }

    // ───────────── PlayerViewModel ─────────────

    [Fact]
    public void モードの履歴はプレイリストの履歴()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.False(vm.History.CanUndo);   // 起動時の復元は積まない
        using var module = (PlayerModeModule)PlayerMode.Create(_f.Context, _f.Deps);
        IUndoableMode undoable = module;
        Assert.NotNull(undoable.History);
    }

    [Fact]
    public void 曲の追加を元に戻す_やり直す()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        Assert.Equal("曲の追加", vm.History.UndoName);
        vm.AddFiles([Song(5)], playNow: false);
        vm.History.Undo();
        Assert.Equal(new[] { Song(0), Song(1) }, Paths(vm));
        vm.History.Redo();
        Assert.Equal(3, vm.Tracks.Count);
    }

    [Fact]
    public void 追加できる曲がなければ積まない()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.AddFiles(["/a/memo.txt"], playNow: false);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void 削除を元に戻すと同じ位置に戻る()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.SelectedTrack = vm.Tracks[1];
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Equal("曲の削除", vm.History.UndoName);
        vm.History.Undo();
        Assert.Equal(new[] { Song(0), Song(1), Song(2) }, Paths(vm));
    }

    [Fact]
    public void 範囲外の削除は積まない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.History.Clear();
        vm.RemoveAt(5);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void 再生中の曲の削除を元に戻すと曲は戻るが止まったまま()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();
        Track playing = vm.CurrentTrack!;
        vm.RemoveAt(vm.Tracks.IndexOf(playing));
        Assert.Equal(PlaybackState.Stopped, vm.State);
        vm.History.Undo();
        Assert.Contains(playing, vm.Tracks);
        Assert.Equal(PlaybackState.Stopped, vm.State);
    }

    [Fact]
    public void 再生中の曲の追加を元に戻すと止める()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.AddFiles([Song(3)], playNow: true);
        Assert.Equal(PlaybackState.Playing, vm.State);
        vm.SelectedTrack = vm.CurrentTrack;
        vm.History.Undo();
        Assert.Single(vm.Tracks);
        Assert.Null(vm.CurrentTrack);
        Assert.Null(vm.SelectedTrack);   // 選んでいた曲がなくなった
        Assert.Equal(PlaybackState.Stopped, vm.State);
        Assert.False(_f.Engine.IsLoaded);
    }

    [Fact]
    public void 選んだ曲が残るなら選んだまま()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.AddFiles([Song(3)], playNow: false);
        vm.SelectedTrack = vm.Tracks[0];
        vm.History.Undo();
        Assert.Same(vm.Tracks[0], vm.SelectedTrack);
    }

    [Fact]
    public void 全削除を元に戻す()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        _f.Dialogs.ConfirmResult = true;
        vm.ClearCommand.Execute(null);
        Assert.Equal("プレイリストを空にする", vm.History.UndoName);
        vm.History.Undo();
        Assert.Equal(3, vm.Tracks.Count);
    }

    [Fact]
    public void 上へ下へとドラッグの移動を元に戻す()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.SelectedTrack = vm.Tracks[2];
        vm.MoveUpCommand.Execute(null);
        Assert.Equal("曲の移動", vm.History.UndoName);
        Assert.True(vm.MoveTrack(0, 2));
        vm.History.Undo();
        vm.History.Undo();
        Assert.Equal(new[] { Song(0), Song(1), Song(2) }, Paths(vm));
    }

    [Fact]
    public void 動かない移動は積まない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.History.Clear();
        Assert.False(vm.MoveTrack(0, 5));   // 範囲外
        Assert.True(vm.MoveTrack(1, 1));    // 同じ位置
        vm.SelectedTrack = vm.Tracks[0];
        vm.MoveUpCommand.Execute(null);     // 先頭より上はない
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void 並べ替えを元に戻す()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.Tracks[0].Info = new TrackInfo("Z", "", "", TimeSpan.Zero);
        vm.Tracks[1].Info = new TrackInfo("A", "", "", TimeSpan.Zero);
        vm.SortCommand.Execute("Title");
        Assert.Equal("並べ替え", vm.History.UndoName);
        vm.History.Undo();
        Assert.Equal("Z", vm.Tracks[0].Title);

        // すでに並んでいれば積まない
        vm.History.Redo();
        vm.History.Clear();
        vm.SortCommand.Execute("Title");
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void プレイリストを開くを元に戻す()
    {
        string list = Path.Combine(TestPaths.Root, "l.m3u");
        _f.Files.Files[list] = "x.mp3\ny.mp3\n";
        PlayerViewModel vm = _f.CreateWithTracks(2);
        _f.Dialogs.OpenResults.Enqueue([list]);
        vm.OpenPlaylistCommand.Execute(null);
        Assert.Equal("プレイリストを開く", vm.History.UndoName);
        vm.History.Undo();
        Assert.Equal(new[] { Song(0), Song(1) }, Paths(vm));
    }
}
