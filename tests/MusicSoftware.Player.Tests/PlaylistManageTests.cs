using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Playlist;
using MusicSoftware.Player.Tests.Fakes;
using static MusicSoftware.Player.Tests.Fakes.TestPaths;

namespace MusicSoftware.Player.Tests;

/// <summary>プレイリストの複数選択・見つからない曲・名前を付けた複数のプレイリスト（Issue #180）のテスト。</summary>
public class PlaylistManageTests
{
    private sealed class Navigator : IModeNavigator
    {
        public string CurrentModeId { get; private set; } = ModeIds.Player;

        public void SwitchTo(string modeId) => CurrentModeId = modeId;
    }

    private sealed class Target(string id, string label, bool accept = true) : IAssetLoadTarget
    {
        public List<string?> Loaded { get; } = new();

        public string ModeId => id;

        public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? label : null;

        public bool LoadAsset(AssetReference asset)
        {
            Loaded.Add(asset.FilePath);
            return accept;
        }
    }

    private readonly PlayerFixture _f = new();

    private static string[] Paths(PlayerViewModel vm) => vm.Tracks.Select(t => t.Path).ToArray();

    // ───────────── 曲（見つからない印） ─────────────

    [Fact]
    public void 曲_見つからない印と説明_変わったときだけ知らせる()
    {
        var track = new Track(Song(0));
        var changed = new List<string?>();
        track.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(track.IsMissing);
        Assert.Null(track.MissingText);

        track.IsMissing = true;
        Assert.Contains(Song(0), track.MissingText);
        Assert.Equal(new[] { nameof(Track.IsMissing), nameof(Track.MissingText) }, changed);

        track.IsMissing = true;   // 同じ値なら知らせない
        Assert.Equal(2, changed.Count);
    }

    // ───────────── PlaylistManager.Replace ─────────────

    [Fact]
    public void 置き換え_nullは例外_範囲外はfalse()
    {
        var m = new PlaylistManager(new Random(1));
        m.Add([new Track("/m/0.mp3")]);
        Assert.Throws<ArgumentNullException>(() => m.Replace(0, null!));
        Assert.False(m.Replace(-1, new Track("/m/x.mp3")));
        Assert.False(m.Replace(1, new Track("/m/x.mp3")));
    }

    /// <summary>置き換える曲が現在の曲か × シャッフル中か（判定条件と条件の組み合わせ）。</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void 置き換え_同じ位置に入り_現在の曲とシャッフル順も差し替える(bool isCurrent, bool shuffle)
    {
        var m = new PlaylistManager(new Random(1));
        m.Add(Enumerable.Range(0, 3).Select(i => new Track($"/m/{i}.mp3")));
        m.Shuffle = shuffle;
        m.Select(isCurrent ? 1 : 0);
        Track before = m.Current!;
        int changed = 0;
        m.CurrentChanged += (_, _) => changed++;

        var replacement = new Track("/m/new.mp3");
        Assert.True(m.Replace(1, replacement));

        Assert.Same(replacement, m.Tracks[1]);
        Assert.Equal(isCurrent ? replacement : before, m.Current);
        Assert.Equal(isCurrent ? 1 : 0, changed);
        Assert.Contains(replacement, m.PlayOrder);
        Assert.DoesNotContain(m.PlayOrder, t => t.Path == "/m/1.mp3");
        Assert.Equal(3, m.PlayOrder.Count);
    }

    // ───────────── 複数選択 ─────────────

    [Fact]
    public void 複数選択_nullは例外()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.Throws<ArgumentNullException>(() => vm.SetSelectedTracks(null!));
    }

    [Fact]
    public void 複数選択_一覧の順に並べ_重なりと一覧にない曲は除く_最後の曲を選択中にする()
    {
        PlayerViewModel vm = _f.CreateWithTracks(4);
        vm.SetSelectedTracks([vm.Tracks[3], vm.Tracks[1], vm.Tracks[3], new Track("/other.mp3")]);
        Assert.Equal(new[] { vm.Tracks[1], vm.Tracks[3] }, vm.SelectedTracks);
        Assert.Same(vm.Tracks[3], vm.SelectedTrack);
    }

    [Fact]
    public void 複数選択_選択中の曲が含まれていれば選択中はそのまま()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.SelectedTrack = vm.Tracks[0];
        vm.SetSelectedTracks([vm.Tracks[0], vm.Tracks[2]]);
        Assert.Same(vm.Tracks[0], vm.SelectedTrack);
        Assert.Equal(2, vm.SelectedTracks.Count);   // 選択中の設定で選択が1曲に戻らない
    }

    [Fact]
    public void 複数選択_空にすると選択中もなし()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.SetSelectedTracks([vm.Tracks[1]]);
        vm.SetSelectedTracks([]);
        Assert.Empty(vm.SelectedTracks);
        Assert.Null(vm.SelectedTrack);
        Assert.False(vm.CanRemoveSelected);
    }

    [Fact]
    public void 選択中の曲を変えると選択もその1曲_nullなら空()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.SetSelectedTracks([vm.Tracks[0], vm.Tracks[1]]);
        vm.SelectedTrack = vm.Tracks[2];
        Assert.Equal(new[] { vm.Tracks[2] }, vm.SelectedTracks);
        vm.SelectedTrack = null;
        Assert.Empty(vm.SelectedTracks);
    }

    [Fact]
    public void 削除_選んだ曲をまとめて外し_最初の位置の曲を選ぶ()
    {
        PlayerViewModel vm = _f.CreateWithTracks(5);
        string[] all = Paths(vm);
        vm.SetSelectedTracks([vm.Tracks[1], vm.Tracks[3]]);
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Equal(new[] { all[0], all[2], all[4] }, Paths(vm));
        Assert.Equal(all[2], vm.SelectedTrack!.Path);
    }

    [Fact]
    public void 削除_最後の曲までまとめて外すと前の曲を選び_全部外すと選択なし()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.SetSelectedTracks([vm.Tracks[1], vm.Tracks[2]]);
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Equal(Song(0), vm.SelectedTrack!.Path);

        vm.SetSelectedTracks(vm.Tracks.ToList());
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Empty(vm.Tracks);
        Assert.Null(vm.SelectedTrack);
    }

    [Fact]
    public void 削除_何も選んでいなければ何もしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.SelectedTrack = null;
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Equal(2, vm.Tracks.Count);
    }

    /// <summary>
    /// まとめて動かす：選んだ曲の有無 × 先頭の曲が上端を越えるか × 最後の曲が下端を越えるか（複数条件の組み合わせ。動かせない条件が1つでも真なら動かさない）。
    /// </summary>
    [Theory]
    [InlineData(new int[0], -1, "abcde")]          // 選んでいない
    [InlineData(new[] { 0, 2 }, -1, "abcde")]      // 先頭が上端を越える
    [InlineData(new[] { 1, 3 }, -1, "badce")]      // 上へ動かせる（並びを保つ）
    [InlineData(new[] { 1, 2 }, -1, "bcade")]      // 隣り合う曲も入れ替わらない
    [InlineData(new[] { 2, 4 }, 1, "abcde")]       // 最後が下端を越える
    [InlineData(new[] { 1, 3 }, 1, "acbed")]       // 下へ動かせる
    [InlineData(new[] { 2, 3 }, 1, "abecd")]       // 隣り合う曲も入れ替わらない
    public void まとめて上下に動かす(int[] selected, int offset, string expected)
    {
        PlayerViewModel vm = _f.CreateWithTracks(5);
        vm.SelectedTrack = null;
        vm.SetSelectedTracks(selected.Select(i => vm.Tracks[i]).ToList());
        (offset < 0 ? vm.MoveUpCommand : vm.MoveDownCommand).Execute(null);
        Assert.Equal(expected, string.Concat(vm.Tracks.Select(t => Path.GetFileNameWithoutExtension(t.Path))));
    }

    [Fact]
    public void 送る_何曲も選ぶと見つかる曲を一覧の順にまとめて送る()
    {
        var navigator = new Navigator();
        var router = new AssetLoadRouter(navigator);
        var sampler = new Target(ModeIds.Sequencer, "サンプラーのパッドへ");
        var reject = new Target(ModeIds.Recorder, "オーディオ編集で開く", accept: false);
        router.Register(sampler);
        router.Register(reject);
        _f.AudioSend.Router = router;
        PlayerViewModel vm = _f.CreateWithTracks(4);
        vm.Tracks[2].IsMissing = true;
        vm.SetSelectedTracks([vm.Tracks[3], vm.Tracks[2], vm.Tracks[0]]);

        Assert.True(vm.CanSendSelected);
        IReadOnlyList<AudioSendMenuItem> menu = vm.CreateSendMenu();
        Assert.Equal(new[] { "サンプラーのパッドへ", "オーディオ編集で開く" }, menu.Select(m => m.Label).OrderByDescending(l => l.StartsWith("サ", StringComparison.Ordinal)));
        menu.Single(m => m.Label == "サンプラーのパッドへ").Command.Execute(null);
        Assert.Equal(new[] { Song(0), Song(3) }, sampler.Loaded);
        Assert.Equal("2 曲を「サンプラーのパッドへ」へ送りました", _f.Status.Messages[^1]);

        menu.Single(m => m.Label == "オーディオ編集で開く").Command.Execute(null);
        Assert.Equal("0 曲を「オーディオ編集で開く」へ送りました", _f.Status.Messages[^1]);   // 受け取られなかった曲は数えない
    }

    [Fact]
    public void 送る_何曲も選んでも送り先がなければ選べない項目だけ()
    {
        _f.AudioSend.Router = new AssetLoadRouter(new Navigator());
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.SetSelectedTracks(vm.Tracks.ToList());
        IReadOnlyList<AudioSendMenuItem> menu = vm.CreateSendMenu();
        Assert.All(menu, m => Assert.False(m.Command.CanExecute(null)));
    }

    [Fact]
    public void 送る_見つからない曲だけを選ぶと送れない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.Tracks[0].IsMissing = true;
        vm.SelectedTrack = vm.Tracks[0];
        Assert.False(vm.CanSendSelected);
        Assert.True(vm.CanLocateSelected);
        Assert.True(vm.CanRemoveSelected);
    }

    // ───────────── 見つからない曲 ─────────────

    [Fact]
    public void 追加_ないファイルは見つからない曲として残しタグは読まない()
    {
        _f.AllFilesExist = false;
        _f.ExistingFiles.Add(Song(0));
        PlayerViewModel vm = _f.CreateViewModel();
        vm.AddFiles([Song(0), Song(1)], playNow: false);
        Assert.Equal(new[] { false, true }, vm.Tracks.Select(t => t.IsMissing));
        Assert.True(vm.HasMissingTracks);
        Assert.Equal(TimeSpan.Zero, vm.Tracks[1].Info.Duration);   // タグを読んでいない
    }

    [Fact]
    public void 再生_見つからない曲は止めて知らせ_次へ進まない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        _f.AllFilesExist = false;
        vm.PlayTrack(vm.Tracks[0]);
        Assert.True(vm.Tracks[0].IsMissing);
        Assert.True(vm.HasMissingTracks);
        Assert.Equal(PlaybackState.Stopped, vm.State);
        Assert.DoesNotContain("Load", _f.Engine.Calls.Select(c => c.Split(':')[0]));
        Assert.Contains("曲が見つかりません", _f.Status.Messages[^1]);
    }

    [Fact]
    public void 再生_見つかるようになった曲は印を外して再生する()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.Tracks[0].IsMissing = true;
        vm.PlayTrack(vm.Tracks[0]);
        Assert.False(vm.Tracks[0].IsMissing);
        Assert.Equal(PlaybackState.Playing, vm.State);
    }

    [Fact]
    public void 場所を探す_曲がnull_一覧にない_見つかる曲なら何もしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.LocateMissing(null);
        vm.LocateMissing(new Track("/other.mp3") { IsMissing = true });
        vm.LocateMissing(vm.Tracks[0]);
        Assert.Empty(_f.Dialogs.OpenFilters);
    }

    [Fact]
    public void 場所を探す_選ぶ画面を閉じたら何もしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.Tracks[0].IsMissing = true;
        vm.LocateMissing(vm.Tracks[0]);
        Assert.Single(_f.Dialogs.OpenFilters);
        Assert.True(vm.Tracks[0].IsMissing);
    }

    [Fact]
    public void 場所を探す_選んだファイルに置き換え選択中も移し_同じフォルダのほかの見つからない曲も直す()
    {
        string oldFolder = Path.Combine(Root, "old");
        string newFolder = Path.Combine(Root, "new");
        _f.AllFilesExist = false;
        _f.ExistingFiles.UnionWith([Path.Combine(newFolder, "1.mp3"), Path.Combine(newFolder, "2.mp3"), Song(4)]);
        PlayerViewModel vm = _f.CreateViewModel();
        vm.AddFiles(
        [
            Path.Combine(oldFolder, "1.mp3"),     // 選び直す曲
            Path.Combine(oldFolder, "2.mp3"),     // 同じフォルダ・新しいフォルダにある → 直る
            Path.Combine(oldFolder, "3.mp3"),     // 同じフォルダ・新しいフォルダにない → そのまま
            Path.Combine(Root, "other", "2.mp3"), // ほかのフォルダ → そのまま
            Song(4),                              // 見つかる曲 → そのまま
        ], playNow: false);
        vm.SelectedTrack = vm.Tracks[0];
        _f.Dialogs.OpenResults.Enqueue([Path.Combine(newFolder, "1.mp3")]);

        vm.LocateMissingCommand.Execute(null);

        Assert.Equal(
            new[] { Path.Combine(newFolder, "1.mp3"), Path.Combine(newFolder, "2.mp3"), Path.Combine(oldFolder, "3.mp3"), Path.Combine(Root, "other", "2.mp3"), Song(4) },
            Paths(vm));
        Assert.Equal(new[] { false, false, true, true, false }, vm.Tracks.Select(t => t.IsMissing));
        Assert.Same(vm.Tracks[0], vm.SelectedTrack);
        Assert.Equal(TimeSpan.FromSeconds(60), vm.Tracks[1].Info.Duration);   // 直した曲のタグを読む
        Assert.Equal("場所を直しました（同じフォルダの曲も合わせて 2 曲）", _f.Status.Messages[^1]);
    }

    [Fact]
    public void 場所を探す_引数の曲を直し_1曲だけなら曲名で知らせる_選択中は変えない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.Tracks[1].IsMissing = true;
        vm.SelectedTrack = vm.Tracks[0];
        string replacement = Path.Combine(Root, "found", "z.mp3");
        _f.Dialogs.OpenResults.Enqueue([replacement]);

        vm.LocateMissingCommand.Execute(vm.Tracks[1]);

        Assert.Equal(replacement, vm.Tracks[1].Path);
        Assert.Same(vm.Tracks[0], vm.SelectedTrack);
        Assert.False(vm.HasMissingTracks);
        Assert.StartsWith("場所を直しました（", _f.Status.Messages[^1]);
        Assert.DoesNotContain("合わせて", _f.Status.Messages[^1]);
    }

    [Fact]
    public void 見つからない曲を外す_あれば外して件数を知らせ_なければ知らせない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.RemoveMissingCommand.Execute(null);
        Assert.Equal(3, vm.Tracks.Count);
        Assert.Empty(_f.Status.Messages);

        vm.Tracks[0].IsMissing = true;
        vm.Tracks[2].IsMissing = true;
        vm.RemoveMissingCommand.Execute(null);
        Assert.Equal(new[] { Song(1) }, Paths(vm));
        Assert.False(vm.HasMissingTracks);
        Assert.Equal("見つからない曲を 2 件外しました", _f.Status.Messages[^1]);
    }

    [Fact]
    public void M3Uを開く_見つからない曲も残して件数を知らせる()
    {
        string m3u = Path.Combine(Root, "list.m3u8");
        _f.Files.Files[m3u] = $"#EXTM3U\n{Song(0)}\n#EXTINF:10,題名\n{Song(1)}\n";
        _f.AllFilesExist = false;
        _f.ExistingFiles.Add(Song(0));
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.True(vm.OpenRecentFile(m3u));
        Assert.Equal(new[] { false, true }, vm.Tracks.Select(t => t.IsMissing));
        Assert.Equal("題名", vm.Tracks[1].Title);
        Assert.Contains(_f.Status.Messages, m => m.StartsWith("見つからない曲が 1 件あります", StringComparison.Ordinal));
    }

    // ───────────── 名前を付けた複数のプレイリスト ─────────────

    [Fact]
    public void 前の版の設定_1つのプレイリストをプレイリスト1として読む()
    {
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings { Playlist = [Song(0), Song(1)] };
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal(new[] { "プレイリスト 1" }, vm.PlaylistNames);
        Assert.Equal("プレイリスト 1", vm.CurrentPlaylistName);
        Assert.Equal("プレイリスト 1", vm.PlaylistNameEdit);
        Assert.Equal(new[] { Song(0), Song(1) }, Paths(vm));
        Assert.False(vm.DeletePlaylistCommand.CanExecute(null));
    }

    [Fact]
    public void 復元_名前が空や重なるものは捨て_今のプレイリストを開く_なければ最初()
    {
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings
        {
            Playlist = [Song(9)],   // 名前付きがあれば使わない
            Playlists =
            [
                new NamedPlaylist { Name = " 練習 ", Paths = [Song(0)] },
                new NamedPlaylist { Name = "", Paths = [Song(1)] },
                new NamedPlaylist { Name = "練習", Paths = [Song(2)] },
                new NamedPlaylist { Name = "ライブ", Paths = null! },
                new NamedPlaylist { Name = "作業", Paths = [Song(3)] },
            ],
            CurrentPlaylist = "作業",
        };
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal(new[] { "練習", "ライブ", "作業" }, vm.PlaylistNames);
        Assert.Equal("作業", vm.CurrentPlaylistName);
        Assert.Equal(new[] { Song(3) }, Paths(vm));
        Assert.True(vm.DeletePlaylistCommand.CanExecute(null));

        vm.CurrentPlaylistName = "ライブ";   // 曲のないプレイリスト（null）も開ける
        Assert.Empty(vm.Tracks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ない名前")]
    public void 復元_今のプレイリストの名前がない_または見つからなければ最初を開く(string? current)
    {
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings
        {
            Playlists = [new NamedPlaylist { Name = "A", Paths = [Song(0)] }, new NamedPlaylist { Name = "B", Paths = [Song(1)] }],
            CurrentPlaylist = current,
        };
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal("A", vm.CurrentPlaylistName);
        Assert.Equal(new[] { Song(0) }, Paths(vm));
    }

    [Fact]
    public void 新しいプレイリスト_空いている番号の名前で作って切り替え_元の曲は取っておく()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.NewPlaylistCommand.Execute(null);
        Assert.Equal(new[] { "プレイリスト 1", "プレイリスト 2" }, vm.PlaylistNames);
        Assert.Equal("プレイリスト 2", vm.CurrentPlaylistName);
        Assert.Empty(vm.Tracks);
        Assert.True(vm.DeletePlaylistCommand.CanExecute(null));
        Assert.Equal("プレイリスト「プレイリスト 2」に切り替えました（0 曲）", _f.Status.Messages[^1]);

        vm.CurrentPlaylistName = "プレイリスト 1";
        Assert.Equal(new[] { Song(0), Song(1) }, Paths(vm));
    }

    [Fact]
    public void 新しいプレイリスト_番号の名前が使われていれば次の番号()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.PlaylistNameEdit = "プレイリスト 2";
        vm.RenamePlaylistCommand.Execute(null);   // 1つだけのプレイリストが「プレイリスト 2」
        vm.NewPlaylistCommand.Execute(null);      // 2 は使われているので 3
        Assert.Equal(new[] { "プレイリスト 2", "プレイリスト 3" }, vm.PlaylistNames);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("プレイリスト 1")]
    [InlineData("ない名前")]
    public void 切り替え_nullや今と同じ名前やない名前なら何もしない(string? name)
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.NewPlaylistCommand.Execute(null);
        vm.CurrentPlaylistName = "プレイリスト 1";
        int messages = _f.Status.Messages.Count;
        vm.CurrentPlaylistName = name!;
        Assert.Equal("プレイリスト 1", vm.CurrentPlaylistName);
        Assert.Equal(messages, _f.Status.Messages.Count);
    }

    [Fact]
    public void 切り替え_再生中の曲は止めない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayTrack(vm.Tracks[0]);
        vm.NewPlaylistCommand.Execute(null);
        Assert.Equal(PlaybackState.Playing, vm.State);
    }

    [Theory]
    [InlineData("", "プレイリストの名前を入れてください")]
    [InlineData("   ", "プレイリストの名前を入れてください")]
    [InlineData("B", "「B」という名前のプレイリストがすでにあります")]
    [InlineData(" b ", "「b」という名前のプレイリストがすでにあります")]
    public void 名前を変える_空やほかと重なる名前は変えない(string input, string message)
    {
        PlayerViewModel vm = Create2Playlists();   // A（今）と B
        vm.PlaylistNameEdit = input;
        vm.RenamePlaylistCommand.Execute(null);
        Assert.Equal(new[] { "A", "B" }, vm.PlaylistNames);
        Assert.Equal(message, _f.Status.Messages[^1]);
    }

    [Theory]
    [InlineData(" 練習用 ", "練習用")]
    [InlineData("a", "a")]   // 今のプレイリストと大文字小文字だけ違う名前は変えられる
    public void 名前を変える_前後の空白を除いて変える(string input, string expected)
    {
        PlayerViewModel vm = Create2Playlists();
        vm.PlaylistNameEdit = input;
        vm.RenamePlaylistCommand.Execute(null);
        Assert.Equal(new[] { expected, "B" }, vm.PlaylistNames);
        Assert.Equal(expected, vm.CurrentPlaylistName);
        Assert.Equal(expected, vm.PlaylistNameEdit);
    }

    [Fact]
    public void 名前の入力欄_nullは空にする()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.PlaylistNameEdit = null!;
        Assert.Equal(string.Empty, vm.PlaylistNameEdit);
    }

    /// <summary>消す：プレイリストが2つ以上か × 確認で「はい」か（複数条件の組み合わせ）。</summary>
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void 消す_2つ以上あり確認で消すを選んだときだけ消す(bool two, bool confirm, bool deleted)
    {
        PlayerViewModel vm = two ? Create2Playlists() : _f.CreateWithTracks(1);
        _f.Dialogs.ConfirmResult = confirm;
        int count = vm.PlaylistNames.Count;
        int confirms = _f.Dialogs.ConfirmCount;
        vm.DeletePlaylistCommand.Execute(null);
        Assert.Equal(deleted ? count - 1 : count, vm.PlaylistNames.Count);
        Assert.Equal(two ? confirms + 1 : confirms, _f.Dialogs.ConfirmCount);   // 1つだけなら確認も出さない
    }

    [Fact]
    public void 消す_後ろのプレイリストを開き_最後を消したら1つ前()
    {
        PlayerViewModel vm = Create2Playlists();
        vm.NewPlaylistCommand.Execute(null);   // A, B, プレイリスト 3
        vm.CurrentPlaylistName = "A";
        vm.DeletePlaylistCommand.Execute(null);
        Assert.Equal("B", vm.CurrentPlaylistName);
        Assert.Equal(new[] { Song(1) }, Paths(vm));
        Assert.Equal("プレイリスト「A」を消しました", _f.Status.Messages[^1]);

        vm.CurrentPlaylistName = "プレイリスト 3";
        vm.DeletePlaylistCommand.Execute(null);
        Assert.Equal("B", vm.CurrentPlaylistName);
        Assert.False(vm.DeletePlaylistCommand.CanExecute(null));
    }

    [Fact]
    public void 保存_全プレイリストと今の名前と今の曲を書く_表示中の一覧の変更も含める()
    {
        PlayerViewModel vm = Create2Playlists();
        vm.AddFiles([Song(5)], playNow: false);   // A に足す（まだ書き戻していない）
        vm.CurrentPlaylistName = "B";
        vm.SaveState();
        var saved = (PlayerSettings)_f.Settings.Sections[ModeIds.Player];
        Assert.Equal("B", saved.CurrentPlaylist);
        Assert.Equal(new[] { Song(1) }, saved.Playlist);
        Assert.Equal(new[] { "A", "B" }, saved.Playlists.Select(p => p.Name));
        Assert.Equal(new[] { Song(0), Song(5) }, saved.Playlists[0].Paths);

        vm.AddFiles([Song(6)], playNow: false);   // B の表示中の変更も保存する
        vm.SaveState();
        saved = (PlayerSettings)_f.Settings.Sections[ModeIds.Player];
        Assert.Equal(new[] { Song(1), Song(6) }, saved.Playlists[1].Paths);
    }

    // ───────────── 元に戻す（#171 との合わせ） ─────────────

    [Fact]
    public void 元に戻す_まとめて削除と移動は1回で戻る()
    {
        PlayerViewModel vm = _f.CreateWithTracks(5);
        string[] all = Paths(vm);
        vm.History.Clear();
        vm.SetSelectedTracks([vm.Tracks[1], vm.Tracks[3]]);
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Equal(new[] { "曲の削除" }, vm.History.UndoNames);
        Assert.True(vm.History.Undo());
        Assert.Equal(all, Paths(vm));

        vm.SetSelectedTracks([vm.Tracks[1], vm.Tracks[3]]);
        vm.MoveUpCommand.Execute(null);
        Assert.Equal(new[] { "曲の移動" }, vm.History.UndoNames);
        Assert.True(vm.History.Undo());
        Assert.Equal(all, Paths(vm));
    }

    [Fact]
    public void 元に戻す_見つからない曲を外すと場所を探すは1回で戻る()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.Tracks[0].IsMissing = true;
        vm.Tracks[2].IsMissing = true;
        vm.History.Clear();
        vm.RemoveMissingCommand.Execute(null);
        Assert.Equal(new[] { "見つからない曲を外す" }, vm.History.UndoNames);
        Assert.True(vm.History.Undo());
        Assert.Equal(3, vm.Tracks.Count);

        _f.Dialogs.OpenResults.Enqueue([Path.Combine(Root, "found", "a.mp3")]);
        vm.LocateMissing(vm.Tracks[0]);
        Assert.Equal("場所を探す", vm.History.UndoName);
        Assert.True(vm.History.Undo());
        Assert.Equal(Song(0), vm.Tracks[0].Path);
        Assert.True(vm.Tracks[0].IsMissing);
    }

    [Fact]
    public void 元に戻す_プレイリストを切り替えると前のプレイリストの操作は戻さない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        Assert.True(vm.History.CanUndo);
        vm.NewPlaylistCommand.Execute(null);
        Assert.False(vm.History.CanUndo);
        Assert.Empty(vm.Tracks);
    }

    /// <summary>A（曲 a、今のプレイリスト）と B（曲 b）を持つ ViewModel を作る。</summary>
    private PlayerViewModel Create2Playlists()
    {
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings
        {
            Playlists = [new NamedPlaylist { Name = "A", Paths = [Song(0)] }, new NamedPlaylist { Name = "B", Paths = [Song(1)] }],
            CurrentPlaylist = "A",
        };
        return _f.CreateViewModel();
    }
}
