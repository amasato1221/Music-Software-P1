using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Features;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>PlayerViewModel のテスト（詳細設計書 4.3・4.4）。</summary>
public class PlayerViewModelTests
{
    private readonly PlayerFixture _f = new();

    private static string Song(int i) => TestPaths.Song(i);

    private static KeyInput Key(string key, bool ctrl = false, bool down = true, bool repeat = false, bool alt = false) =>
        new(key, down, repeat, ctrl, false, alt);

    // ───────────── 作成と設定の復元 ─────────────

    [Fact]
    public void 作成_引数null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlayerViewModel(null!, _f.Deps));
        Assert.Throws<ArgumentNullException>(() => new PlayerViewModel(_f.Context, null!));
    }

    [Fact]
    public void 作成_設定なし_既定値()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal(0.8, vm.Volume);
        Assert.Equal(0.8f, _f.Engine.Volume, 4);
        Assert.Equal(80, vm.VolumePercent);
        Assert.False(vm.IsMuted);
        Assert.False(vm.Shuffle);
        Assert.Equal(RepeatMode.None, vm.Repeat);
        Assert.True(vm.EqualizerEnabled);
        Assert.Equal("フラット", vm.EqualizerPreset);
        Assert.Empty(vm.Tracks);
        Assert.Equal(PlaybackState.Stopped, vm.State);
        Assert.Equal("曲が選ばれていません", vm.NowPlayingTitle);
        Assert.Equal(string.Empty, vm.NowPlayingSubtitle);
        Assert.Null(vm.CoverImage);
        Assert.Equal(0, vm.Progress);
        Assert.Equal(10, vm.EqualizerBands.Count);
        Assert.Equal(9, vm.EqualizerPresetNames.Count);
        Assert.Equal([15, 30, 45, 60, 90], vm.SleepTimerChoices);
    }

    [Fact]
    public void 作成_保存した設定を復元_非対応は除き存在しない曲は見つからない曲として残す()
    {
        _f.AllFilesExist = false;
        _f.ExistingFiles.UnionWith([Song(0), Song(1), "/x/readme.txt"]);
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings
        {
            Volume = 0.3,
            Muted = true,
            Shuffle = true,
            Repeat = RepeatMode.All,
            EqualizerEnabled = false,
            EqualizerPreset = "ロック",
            EqualizerGains = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10],
            Playlist = [Song(0), Song(5), Song(1), "/x/readme.txt"],
        };

        PlayerViewModel vm = _f.CreateViewModel();

        Assert.Equal(0.3, vm.Volume);
        Assert.True(vm.IsMuted);
        Assert.Equal(0f, _f.Engine.Volume);
        Assert.True(vm.Shuffle);
        Assert.Equal(RepeatMode.All, vm.Repeat);
        Assert.False(vm.EqualizerEnabled);
        Assert.False(_f.Engine.EqualizerEnabled);
        Assert.Equal("ロック", vm.EqualizerPreset);
        Assert.Equal(10f, vm.EqualizerBands[9].Gain);
        Assert.Equal(10f, _f.Engine.Gains[9]);
        Assert.Equal([Song(0), Song(5), Song(1)], vm.Tracks.Select(t => t.Path));
        Assert.Equal([false, true, false], vm.Tracks.Select(t => t.IsMissing));
        Assert.Equal(TimeSpan.FromSeconds(60), vm.Tracks[0].Info.Duration);   // タグも読む
    }

    [Fact]
    public void 作成_設定の値がnullや不足_既定で補う()
    {
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings
        {
            Volume = 0,
            EqualizerGains = null!,
            EqualizerPreset = null!,
            Playlist = null!,
        };

        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal(0f, _f.Engine.Volume);   // 音量 0 でもエンジンへ反映する
        Assert.All(vm.EqualizerBands, b => Assert.Equal(0f, b.Gain));
        Assert.Equal("カスタム", vm.EqualizerPreset);
        Assert.Empty(vm.Tracks);

        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings { EqualizerGains = [3] };
        vm = _f.CreateViewModel();
        Assert.Equal(3f, vm.EqualizerBands[0].Gain);
        Assert.Equal(0f, vm.EqualizerBands[1].Gain);
    }

    [Fact]
    public void 設定の保存()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.Volume = 0.5;
        vm.IsMuted = true;
        vm.Shuffle = true;
        vm.Repeat = RepeatMode.One;
        vm.EqualizerEnabled = false;
        vm.EqualizerPreset = "ジャズ";
        vm.SaveState();

        var saved = (PlayerSettings)_f.Settings.Sections[ModeIds.Player];
        Assert.Equal(0.5, saved.Volume);
        Assert.True(saved.Muted);
        Assert.True(saved.Shuffle);
        Assert.Equal(RepeatMode.One, saved.Repeat);
        Assert.False(saved.EqualizerEnabled);
        Assert.Equal("ジャズ", saved.EqualizerPreset);
        Assert.Equal(3f, saved.EqualizerGains[0]);
        Assert.Equal([Song(0), Song(1)], saved.Playlist);
    }

    // ───────────── 曲の追加 ─────────────

    [Fact]
    public void 追加_null_例外() => Assert.Throws<ArgumentNullException>(() => _f.CreateViewModel().AddFiles(null!, false));

    [Fact]
    public void 追加_非対応は読み飛ばし_プレイリストは中身を追加()
    {
        string list = Path.Combine(TestPaths.Root, "list.m3u8");
        _f.Files.Files[list] = "#EXTINF:1,題名X\nx.mp3\nmissing.mp3\n";
        _f.AllFilesExist = false;
        _f.ExistingFiles.Add(Path.Combine(TestPaths.Root, "x.mp3"));
        PlayerViewModel vm = _f.CreateViewModel();
        _f.Tags.Failing.Add(Path.Combine(TestPaths.Root, "x.mp3"));   // タグが読めない → 題名はプレイリストのまま

        int added = vm.AddFiles([Song(0), "/a/memo.txt", list, "/a/b.doc"], playNow: false);

        Assert.Equal(3, added);   // 見つからない曲も灰色で残す（Issue #180）
        Assert.Equal("題名X", vm.Tracks[1].Title);
        Assert.False(vm.Tracks[1].IsMissing);
        Assert.True(vm.Tracks[2].IsMissing);
        Assert.True(vm.HasMissingTracks);
        Assert.Contains("対応していない形式のファイルを 2 件読み飛ばしました", _f.Status.Messages);
        Assert.Contains("見つからない曲が 1 件あります（灰色で残しています。右クリックの「場所を探す…」で選び直せます）", _f.Status.Messages);
        // 読み飛ばしは「注意」で、どのファイルかを履歴の詳しい内容で読める
        StatusNotice unsupported = _f.Status.Notice("対応していない形式のファイルを 2 件読み飛ばしました");
        Assert.Equal(StatusKind.Warning, unsupported.Kind);
        Assert.Equal("・memo.txt\n・b.doc", unsupported.Detail);
        StatusNotice missing = _f.Status.Notice("見つからない曲が 1 件あります（灰色で残しています。右クリックの「場所を探す…」で選び直せます）");
        Assert.Equal(StatusKind.Warning, missing.Kind);
        Assert.Equal("・" + Path.Combine(TestPaths.Root, "missing.mp3"), missing.Detail);
        Assert.Contains(_f.Logger.Messages, m => m.StartsWith("WARN タグを読めませんでした", StringComparison.Ordinal));
        Assert.Equal(PlaybackState.Stopped, vm.State);
    }

    [Fact]
    public void 追加_読めないプレイリスト_ステータスに出して続ける()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        _f.Files.Throw = new IOException("読めない");
        Assert.Equal(1, vm.AddFiles([Path.Combine(TestPaths.Root, "bad.m3u"), Song(0)], playNow: false));
        Assert.Contains("プレイリストを読み込めませんでした：bad.m3u", _f.Status.Messages);
        Assert.Equal(StatusKind.Error, _f.Status.Notice("プレイリストを読み込めませんでした：bad.m3u").Kind);
    }

    [Fact]
    public void 追加_すぐ再生_追加した最初の曲()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.AddFiles([Song(1), Song(2)], playNow: true);
        Assert.Equal(PlaybackState.Playing, vm.State);
        Assert.Equal(Song(1), _f.Engine.LoadedPath);
    }

    [Fact]
    public void 追加_すぐ再生でも曲がなければ何もしない()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal(0, vm.AddFiles(["/a/memo.txt"], playNow: true));
        Assert.Equal(PlaybackState.Stopped, vm.State);
    }

    /// <summary>ApplyTrackInfo の条件 A=現在の曲、B=読み込み済み の複数条件網羅。</summary>
    [Fact]
    public void タグの反映_現在の曲で読み込み済みのときだけ再生中の表示も更新()
    {
        _f.Tags.Infos[Song(0)] = new TrackInfo("曲0", "歌手", "盤", TimeSpan.FromSeconds(5), [1, 2]);
        _f.Tags.Infos[Song(1)] = new TrackInfo("曲1", "", "", TimeSpan.FromSeconds(5));
        _f.Dispatcher.Immediate = false;
        PlayerViewModel vm = _f.CreateViewModel();

        // 真・真：再生中の曲 → 表示も更新
        vm.AddFiles([Song(0), Song(1)], playNow: true);
        _f.Dispatcher.RunPending();
        Assert.Equal("曲0", vm.NowPlayingTitle);
        Assert.Equal("歌手 ／ 盤", vm.NowPlayingSubtitle);
        Assert.Equal([1, 2], vm.CoverImage);
        Assert.Equal("曲1", vm.Tracks[1].Title);   // 偽：現在の曲でない → 曲の情報だけ

        // 真・偽：現在の曲だが読み込めなかった → 表示は「曲なし」のまま
        _f.Engine.FailingPaths.Add(Song(2));
        vm.AddFiles([Song(2)], playNow: true);
        _f.Dispatcher.RunPending();
        Assert.Same(vm.Tracks[2], vm.CurrentTrack);
        Assert.Null(vm.NowPlaying);
        Assert.Equal("c", vm.Tracks[2].Title);
    }

    [Fact]
    public void 再生中の表示_アーティストだけ()
    {
        _f.Tags.Infos[Song(0)] = new TrackInfo("曲0", "歌手", "", TimeSpan.Zero);
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        Assert.Equal("歌手", vm.NowPlayingSubtitle);
    }

    [Fact]
    public void Enqueue_UIスレッドならその場_それ以外は移してから()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Throws<ArgumentNullException>(() => vm.Enqueue(null!, false));

        vm.Enqueue([Song(0)], playNow: false);
        Assert.Single(vm.Tracks);

        _f.Dispatcher.OnUiThread = false;
        _f.Dispatcher.Immediate = false;
        vm.Enqueue([Song(1)], playNow: false);
        Assert.Single(vm.Tracks);
        _f.Dispatcher.Immediate = true;
        _f.Dispatcher.RunPending();
        Assert.Equal(2, vm.Tracks.Count);
    }

    // ───────────── 削除・移動・検索 ─────────────

    /// <summary>条件 A=Playlist.RemoveAt 成功、B=再生中の曲 の複数条件網羅。</summary>
    [Theory]
    [InlineData(1, true)]    // 真・真 → 曲を閉じる
    [InlineData(0, false)]   // 真・偽 → 再生は続ける
    [InlineData(9, false)]   // 偽・（評価されるが関係ない）→ 何もしない
    public void RemoveAt_複数条件網羅(int index, bool closes)
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.PlayTrack(vm.Tracks[1]);
        vm.RemoveAt(index);
        Assert.Equal(closes, !_f.Engine.IsLoaded);
        Assert.Equal(closes ? PlaybackState.Stopped : PlaybackState.Playing, vm.State);
        Assert.Equal(index == 9 ? 3 : 2, vm.Tracks.Count);
        if (closes)
        {
            Assert.Null(vm.NowPlaying);
            Assert.Empty(vm.WaveformPeaks);
        }
    }

    [Fact]
    public void MoveTrack_プレイリストへ渡す()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        Assert.True(vm.MoveTrack(0, 2));
        Assert.Equal(Song(0), vm.Tracks[2].Path);
        Assert.False(vm.MoveTrack(0, 5));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("タイトル", true)]
    [InlineData("歌手", true)]
    [InlineData("アルバム", true)]
    [InlineData("A.MP3", true)]     // ファイル名・大文字小文字を区別しない
    [InlineData("ない", false)]
    public void Matches_検索(string search, bool expected)
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.Tracks[0].Info = new TrackInfo("タイトル", "歌手", "アルバム", TimeSpan.Zero);
        vm.SearchText = search;
        Assert.Equal(expected, vm.Matches(vm.Tracks[0]));
    }

    [Fact]
    public void Matches_null_例外_検索文字nullは空()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Throws<ArgumentNullException>(() => vm.Matches(null!));
        vm.SearchText = null!;
        Assert.Equal(string.Empty, vm.SearchText);
    }

    // ───────────── 再生／一時停止 ─────────────

    [Fact]
    public void 再生中_一時停止_再開()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();
        Assert.True(vm.IsPlaying);
        vm.PlayPause();
        Assert.Equal(PlaybackState.Paused, vm.State);
        Assert.False(vm.IsPlaying);
        Assert.Equal("Pause", _f.Engine.Calls[^1]);
        vm.PlayPause();
        Assert.Equal(PlaybackState.Playing, vm.State);
        Assert.Equal("Play", _f.Engine.Calls[^1]);
    }

    /// <summary>停止中の再生ボタン。条件 A=選択あり、B=選択が現在の曲と違う の複数条件網羅。</summary>
    [Theory]
    [InlineData(2, 0, "c")]    // 真・真 → 選択した曲
    [InlineData(0, 0, "a")]    // 真・偽 → 現在の曲
    [InlineData(-1, 1, "b")]   // 偽・（評価されない）→ 現在の曲
    public void 停止中の再生_複数条件網羅(int selected, int current, string expected)
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.PlayTrack(vm.Tracks[current]);
        vm.Stop();
        vm.SelectedTrack = selected >= 0 ? vm.Tracks[selected] : null;
        vm.PlayPause();
        Assert.Equal(expected, vm.CurrentTrack!.Title);
        Assert.Equal(PlaybackState.Playing, vm.State);
    }

    [Fact]
    public void 停止中の再生_現在の曲なし_再生順の先頭()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.PlayPause();
        Assert.Equal(Song(0), _f.Engine.LoadedPath);
    }

    [Fact]
    public void 停止中の再生_選択が一覧にない曲_現在の曲なしなら先頭()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.SelectedTrack = new Track("/other.mp3");
        vm.PlayPause();
        Assert.Equal(Song(0), _f.Engine.LoadedPath);
    }

    [Fact]
    public void 停止中の再生_曲がない_メッセージ()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.PlayPause();
        Assert.Contains("再生する曲がありません", _f.Status.Messages);
        Assert.Equal(PlaybackState.Stopped, vm.State);
    }

    [Fact]
    public void PlayTrack_nullや一覧にない曲は何もしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayTrack(null);
        vm.PlayTrack(new Track("/other.mp3"));
        Assert.Empty(_f.Engine.Calls);
    }

    [Fact]
    public void 再生できないファイル_メッセージを出し自動で次へ進まない()
    {
        _f.Engine.FailingPaths.Add(Song(0));
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();
        Assert.Contains("再生できませんでした（a）", _f.Status.Messages);
        StatusNotice failed = _f.Status.Notice("再生できませんでした（a）");
        Assert.Equal(StatusKind.Error, failed.Kind);
        Assert.Contains("broken file", failed.Detail);   // 元の文は履歴の詳しい内容でだけ読める
        Assert.Contains(_f.Logger.Messages, m => m.StartsWith("WARN 再生できませんでした", StringComparison.Ordinal));
        Assert.Equal(PlaybackState.Stopped, vm.State);
        Assert.Same(vm.Tracks[0], vm.CurrentTrack);
        Assert.DoesNotContain("Load:" + Song(1), _f.Engine.Calls);
    }

    [Fact]
    public void 停止_先頭へ戻る()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        vm.Seek(TimeSpan.FromSeconds(30));
        vm.Stop();
        Assert.Equal(PlaybackState.Stopped, vm.State);
        Assert.Equal(0, vm.PositionSeconds);
    }

    // ───────────── 次へ・前へ・曲の終わり ─────────────

    [Fact]
    public void 次へ_次がある_次の曲を再生()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();
        vm.Next(true);
        Assert.Equal(Song(1), _f.Engine.LoadedPath);
        Assert.Equal(PlaybackState.Playing, vm.State);
    }

    [Fact]
    public void 次へ_最後でリピートなし_停止()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        vm.Next(true);
        Assert.Equal(PlaybackState.Stopped, vm.State);
    }

    [Fact]
    public void 曲の終わり_次の曲へ_1曲リピートなら同じ曲()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();
        _f.Engine.RaiseEnded();
        Assert.Equal(Song(1), _f.Engine.LoadedPath);

        vm.Repeat = RepeatMode.One;
        _f.Engine.RaiseEnded();
        Assert.Equal(Song(1), _f.Engine.LoadedPath);
        Assert.Equal(2, _f.Engine.Calls.Count(c => c == "Load:" + Song(1)));
    }

    /// <summary>OnPlaybackEnded の条件 A=破棄済み、B=!HasEnded の複数条件網羅。</summary>
    [Fact]
    public void 曲の終わり_複数条件網羅()
    {
        _f.Dispatcher.Immediate = false;
        PlayerViewModel vm = _f.CreateWithTracks(3);
        _f.Dispatcher.RunPending();
        vm.PlayPause();
        _f.Dispatcher.RunPending();

        // 偽・真：通知が届く前に別の曲を読み込んだ（HasEnded が解除された）→ 何もしない
        _f.Engine.RaiseEnded();
        vm.PlayTrack(vm.Tracks[2]);
        _f.Dispatcher.RunPending();
        Assert.Equal(Song(2), _f.Engine.LoadedPath);

        // 偽・偽：通常 → 次へ（最後なので停止）
        _f.Engine.RaiseEnded();
        _f.Dispatcher.RunPending();
        Assert.Equal(PlaybackState.Stopped, vm.State);

        // 真・（評価されない）：破棄後に届いた → 何もしない
        vm.PlayTrack(vm.Tracks[0]);
        _f.Dispatcher.RunPending();
        _f.Engine.HasEnded = true;
        vm.Dispose();
        int loads = _f.Engine.Calls.Count;
        _f.Dispatcher.Pending.Add(() => { });
        _f.Dispatcher.RunPending();
        Assert.Equal(loads, _f.Engine.Calls.Count);
        Assert.False(_f.Engine.HasEndedSubscribers);
    }

    [Fact]
    public void 曲の終わり_破棄後に通知が届いても何もしない()
    {
        _f.Dispatcher.Immediate = false;
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();
        _f.Dispatcher.RunPending();
        _f.Engine.RaiseEnded();   // 通知はためておく
        vm.Dispose();
        _f.Dispatcher.RunPending();
        Assert.Equal(Song(0), _f.Engine.LoadedPath);
    }

    /// <summary>「前へ」の条件 (A=再生中 || B=一時停止) &amp;&amp; C=3秒超え の複数条件網羅。</summary>
    [Theory]
    [InlineData(PlaybackState.Playing, 10, "seek")]
    [InlineData(PlaybackState.Playing, 3, "prev")]   // ちょうど3秒は「超え」ではない
    [InlineData(PlaybackState.Paused, 10, "seek")]
    [InlineData(PlaybackState.Paused, 1, "prev")]
    [InlineData(PlaybackState.Stopped, 10, "prev")]
    [InlineData(PlaybackState.Stopped, 1, "prev")]
    public void 前へ_複数条件網羅(PlaybackState state, double seconds, string expected)
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.PlayTrack(vm.Tracks[1]);
        _f.Engine.Position = TimeSpan.FromSeconds(seconds);
        if (state == PlaybackState.Paused)
        {
            vm.PlayPause();
        }
        else if (state == PlaybackState.Stopped)
        {
            vm.Stop();
            _f.Engine.Position = TimeSpan.FromSeconds(seconds);
        }

        vm.Previous();

        if (expected == "seek")
        {
            Assert.Equal(Song(1), _f.Engine.LoadedPath);
            Assert.Equal(TimeSpan.Zero, _f.Engine.Position);
        }
        else
        {
            Assert.Equal(Song(0), _f.Engine.LoadedPath);
            Assert.Equal(PlaybackState.Playing, vm.State);
        }
    }

    [Fact]
    public void 前へ_先頭でリピートなし_曲の先頭へ()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();
        _f.Engine.Position = TimeSpan.FromSeconds(2);
        vm.Previous();
        Assert.Equal(Song(0), _f.Engine.LoadedPath);
        Assert.Equal(TimeSpan.Zero, _f.Engine.Position);
    }

    // ───────────── シーク・定期処理 ─────────────

    [Fact]
    public void シーク_読み込み前は何もしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PositionSeconds = 30;
        Assert.Equal(TimeSpan.Zero, _f.Engine.Position);
        Assert.False(vm.SeekCommand.CanExecute(0.5));
    }

    [Fact]
    public void シーク_位置と表示を更新()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.PositionSeconds = 30;
        Assert.Equal(30, vm.PositionSeconds);
        Assert.Equal("0:30", vm.PositionText);
        Assert.Equal("1:40", vm.DurationText);
        Assert.Equal(100, vm.DurationSeconds);
        Assert.Equal(0.3, vm.Progress, 6);
        Assert.Contains(nameof(PlayerViewModel.Progress), changed);

        Assert.True(vm.SeekCommand.CanExecute(0.5));
        vm.SeekCommand.Execute(0.5);
        Assert.Equal(50, vm.PositionSeconds);
        vm.SeekToRatio(2);
        Assert.Equal(100, vm.PositionSeconds);
        vm.SeekToRatio(-1);
        Assert.Equal(0, vm.PositionSeconds);
    }

    [Fact]
    public void 定期処理_読み込み前は位置を更新しない()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        _f.Engine.Position = TimeSpan.FromSeconds(5);
        vm.Tick();
        Assert.Equal(0, vm.PositionSeconds);
    }

    [Fact]
    public void 定期処理_再生位置とABリピートの戻り()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        _f.Engine.Position = TimeSpan.FromSeconds(10);
        vm.PressABRepeat();
        _f.Engine.Position = TimeSpan.FromSeconds(20);
        vm.PressABRepeat();
        Assert.Equal(ABRepeatState.Active, vm.ABRepeatState);

        _f.Engine.Position = TimeSpan.FromSeconds(15);
        vm.Tick();
        Assert.Equal(15, vm.PositionSeconds);
        _f.Engine.Position = TimeSpan.FromSeconds(21);
        vm.Tick();
        Assert.Equal(10, vm.PositionSeconds);
    }

    /// <summary>スペクトラム。サンプルなしの場合の条件 A=再生中でない、B=棒が残っている の複数条件網羅。</summary>
    [Fact]
    public void 定期処理_スペクトラム()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();

        // サンプルあり → 計算する
        float[] sine = Enumerable.Range(0, 2048).Select(i => (float)Math.Sin(2 * Math.PI * 1000 * i / 48000)).ToArray();
        _f.Engine.RaiseSamples(sine);
        vm.Tick();
        Assert.Equal(PlayerViewModel.SpectrumBarCount, vm.SpectrumBars.Length);
        float max = vm.SpectrumBars.Max();
        Assert.True(max > 0.5f);

        // サンプルなし・再生中（A 偽）→ そのまま
        vm.Tick();
        Assert.Equal(max, vm.SpectrumBars.Max());

        // サンプルなし・一時停止・棒あり（A 真・B 真）→ 下げる
        vm.PlayPause();
        vm.Tick();
        Assert.Equal(max * 0.8f, vm.SpectrumBars.Max(), 4);

        // サンプルなし・一時停止・棒なし（A 真・B 偽）→ そのまま（通知もしない）
        for (int i = 0; i < 100; i++)
        {
            vm.Tick();
        }

        float[] settled = vm.SpectrumBars;
        vm.Tick();
        Assert.Same(settled, vm.SpectrumBars);
    }

    // ───────────── 波形 ─────────────

    [Fact]
    public void 波形_再生すると作る()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        Assert.Equal(_f.Waveform.Result, vm.WaveformPeaks);
    }

    [Fact]
    public void 波形_中断と失敗は空のまま()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        _f.Waveform.Throw = new OperationCanceledException();
        vm.PlayPause();
        Assert.Empty(vm.WaveformPeaks);

        _f.Waveform.Throw = new InvalidDataException("壊れている");
        vm.Stop();
        vm.PlayPause();
        Assert.Empty(vm.WaveformPeaks);
        Assert.Contains(_f.Logger.Messages, m => m.StartsWith("WARN 波形を作れませんでした", StringComparison.Ordinal));
    }

    [Fact]
    public void 波形_別の曲に変わった後に届いた古い波形は使わない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        _f.Dispatcher.Immediate = false;
        _f.Waveform.Result = [0.1f];
        vm.PlayTrack(vm.Tracks[0]);
        _f.Waveform.Result = [0.9f];
        vm.PlayTrack(vm.Tracks[1]);
        _f.Dispatcher.RunPending();
        Assert.Equal([0.9f], vm.WaveformPeaks);
    }

    // ───────────── 音量・リピート・イコライザー ─────────────

    [Fact]
    public void 音量_丸めとミュート()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.Volume = 2;
        Assert.Equal(1, vm.Volume);
        vm.ChangeVolume(-0.25);
        Assert.Equal(0.75, vm.Volume);
        Assert.Equal(0.75f, _f.Engine.Volume, 4);
        vm.Volume = -1;
        Assert.Equal(0, vm.Volume);
        vm.Volume = 0.5;
        vm.IsMuted = true;
        Assert.Equal(0f, _f.Engine.Volume);
        vm.IsMuted = true;   // 同じ値
        vm.ToggleMuteCommand.Execute(null);
        Assert.False(vm.IsMuted);
        Assert.Equal(0.5f, _f.Engine.Volume, 4);
    }

    [Fact]
    public void リピート_切替と表示()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal("リピートなし", vm.RepeatText);
        vm.CycleRepeatCommand.Execute(null);
        Assert.Equal("全曲リピート", vm.RepeatText);
        vm.CycleRepeat();
        Assert.Equal("1曲リピート", vm.RepeatText);
        vm.CycleRepeat();
        Assert.Equal(RepeatMode.None, vm.Repeat);
        vm.Repeat = RepeatMode.None;   // 同じ値
    }

    [Fact]
    public void シャッフル_同じ値なら通知しない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        int count = 0;
        vm.PropertyChanged += (_, e) => count += e.PropertyName == nameof(PlayerViewModel.Shuffle) ? 1 : 0;
        vm.Shuffle = true;
        vm.Shuffle = true;
        Assert.Equal(1, count);
        Assert.True(vm.Playlist.Shuffle);
    }

    [Fact]
    public void イコライザー_プリセット_手動変更でカスタム_不明な名前()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.EqualizerPreset = "低音強調";
        Assert.Equal("低音強調", vm.EqualizerPreset);
        Assert.Equal(7f, vm.EqualizerBands[0].Gain);
        Assert.Equal(7f, _f.Engine.Gains[0]);

        vm.EqualizerBands[9].Gain = 4;
        Assert.Equal("カスタム", vm.EqualizerPreset);
        Assert.Equal(4f, _f.Engine.Gains[9]);

        vm.EqualizerPreset = "カスタム";
        Assert.Equal(4f, vm.EqualizerBands[9].Gain);   // ゲインはそのまま
        vm.EqualizerPreset = null!;
        Assert.Equal("カスタム", vm.EqualizerPreset);

        vm.EqualizerEnabled = false;
        Assert.False(_f.Engine.EqualizerEnabled);
        vm.EqualizerEnabled = false;
    }

    // ───────────── A-B リピート・スリープタイマー ─────────────

    [Fact]
    public void AB_読み込み前_メッセージ()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.ABRepeatCommand.Execute(null);
        Assert.Contains("曲を再生してから A-B リピートを設定してください", _f.Status.Messages);
        Assert.Equal("A-B リピート：なし", vm.ABRepeatText);
    }

    [Fact]
    public void AB_表示とBがAより前のメッセージ_曲を変えると解除()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();
        _f.Engine.Position = TimeSpan.FromSeconds(10);
        vm.PressABRepeat();
        Assert.Equal("A=0:10（B を待っています）", vm.ABRepeatText);
        _f.Engine.Position = TimeSpan.FromSeconds(5);
        vm.PressABRepeat();
        Assert.Contains("B は A より後ろの位置で設定してください", _f.Status.Messages);
        _f.Engine.Position = TimeSpan.FromSeconds(70);
        vm.PressABRepeat();
        Assert.Equal("A=0:10 ～ B=1:10", vm.ABRepeatText);

        vm.Next(true);
        Assert.Equal(ABRepeatState.Off, vm.ABRepeatState);
    }

    [Fact]
    public void スリープ_開始_フェード_停止()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.Volume = 1;
        vm.PlayPause();
        vm.StartSleepTimerCommand.Execute("15");
        Assert.Contains("15 分後に停止します", _f.Status.Messages);
        Assert.Equal("スリープ：残り 15:00", vm.SleepTimerText);

        _f.Time.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        vm.Tick();
        Assert.Equal(0.8f, _f.Engine.Volume, 4);
        Assert.Equal(PlaybackState.Playing, vm.State);

        _f.Time.Advance(TimeSpan.FromSeconds(5));
        vm.Tick();
        Assert.Equal(PlaybackState.Stopped, vm.State);
        Assert.Equal(1f, _f.Engine.Volume);   // 次に再生するときは元の音量
        Assert.Contains("スリープタイマーで停止しました", _f.Status.Messages);
        Assert.Equal("スリープ：なし", vm.SleepTimerText);
    }

    [Fact]
    public void スリープ_取り消すと音量を戻す()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.Volume = 1;
        vm.StartSleepTimer(30);
        _f.Time.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(2.5));
        vm.Tick();
        Assert.Equal(0.5f, _f.Engine.Volume, 4);
        vm.CancelSleepTimerCommand.Execute(null);
        Assert.Equal(1f, _f.Engine.Volume);
        Assert.Equal("スリープ：なし", vm.SleepTimerText);
    }

    // ───────────── キー操作 ─────────────

    [Fact]
    public void キー_離したときとAlt付きは処理しない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.False(vm.HandleKey(Key("Space", down: false)));
        Assert.False(vm.HandleKey(Key("Space", alt: true)));
        Assert.Throws<ArgumentNullException>(() => vm.HandleKey(null!));
    }

    [Fact]
    public void キー_Space_再生と一時停止_押しっぱなしは切り替えない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.True(vm.HandleKey(Key("Space")));
        Assert.Equal(PlaybackState.Playing, vm.State);
        Assert.True(vm.HandleKey(Key("Space", repeat: true)));
        Assert.Equal(PlaybackState.Playing, vm.State);
        Assert.False(vm.HandleKey(Key("Space", ctrl: true)));
    }

    [Fact]
    public void キー_左右_5秒移動_Ctrlで曲送り()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.PlayTrack(vm.Tracks[1]);
        _f.Engine.Position = TimeSpan.FromSeconds(20);
        Assert.True(vm.HandleKey(Key("Right")));
        Assert.Equal(TimeSpan.FromSeconds(25), _f.Engine.Position);
        Assert.True(vm.HandleKey(Key("Left", repeat: true)));
        Assert.Equal(TimeSpan.FromSeconds(20), _f.Engine.Position);
        Assert.True(vm.HandleKey(Key("Right", ctrl: true)));
        Assert.Equal(Song(2), _f.Engine.LoadedPath);
        Assert.True(vm.HandleKey(Key("Left", ctrl: true)));
        Assert.Equal(Song(1), _f.Engine.LoadedPath);
    }

    [Fact]
    public void キー_上下で音量_Mでミュート()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.True(vm.HandleKey(Key("Up")));
        Assert.Equal(0.85, vm.Volume, 6);
        Assert.True(vm.HandleKey(Key("Down")));
        Assert.True(vm.HandleKey(Key("Down")));
        Assert.Equal(0.75, vm.Volume, 6);
        Assert.True(vm.HandleKey(Key("M")));
        Assert.True(vm.IsMuted);
        Assert.False(vm.HandleKey(Key("M", ctrl: true)));
    }

    [Fact]
    public void キー_Deleteで選択中の曲を削除()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.SelectedTrack = vm.Tracks[0];
        Assert.True(vm.HandleKey(Key("Delete")));
        Assert.Single(vm.Tracks);
    }

    [Fact]
    public void キー_CtrlOとCtrlSはファイルメニュー側で扱うのでモードでは処理しない()
    {
        // 曲を追加・プレイリストを保存は、シェルのファイルメニュー（開く・保存）から PlayerModeModule を通して行う（PlayerFileCommandTests）
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.False(vm.HandleKey(Key("O", ctrl: true)));
        Assert.False(vm.HandleKey(Key("S", ctrl: true)));
        Assert.Empty(_f.Dialogs.OpenFilters);

        Assert.False(vm.HandleKey(Key("O")));
        Assert.False(vm.HandleKey(Key("S")));
        Assert.False(vm.HandleKey(Key("Q")));
    }

    // ───────────── プレイリストの操作 ─────────────

    [Theory]
    [InlineData(-1, 3, null)]   // 選択なし → 何もしない
    [InlineData(1, 2, 1)]       // 中ほど → 同じ位置の曲を選ぶ
    [InlineData(2, 2, 1)]       // 末尾 → 新しい末尾を選ぶ
    public void 選択中の曲を削除(int selected, int remaining, int? newSelection)
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.SelectedTrack = selected >= 0 ? vm.Tracks[selected] : null;
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Equal(remaining, vm.Tracks.Count);
        Assert.Equal(newSelection is null ? null : vm.Tracks[newSelection.Value], vm.SelectedTrack);
    }

    [Fact]
    public void 選択中の曲を削除_最後の1曲なら選択なし()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.SelectedTrack = vm.Tracks[0];
        vm.RemoveSelectedCommand.Execute(null);
        Assert.Null(vm.SelectedTrack);
    }

    /// <summary>全削除の条件 A=曲なし || B=確認でいいえ の複数条件網羅。</summary>
    [Theory]
    [InlineData(0, true, 0, 0)]    // 真・（評価されない）→ 確認しない
    [InlineData(2, false, 1, 2)]   // 偽・真 → 消さない
    [InlineData(2, true, 1, 0)]    // 偽・偽 → 消す
    public void 全削除_複数条件網羅(int count, bool confirm, int confirmCount, int remaining)
    {
        PlayerViewModel vm = _f.CreateWithTracks(count);
        if (count > 0)
        {
            vm.PlayPause();
        }

        _f.Dialogs.ConfirmResult = confirm;
        vm.ClearCommand.Execute(null);
        Assert.Equal(confirmCount, _f.Dialogs.ConfirmCount);
        Assert.Equal(remaining, vm.Tracks.Count);
        if (count > 0 && confirm)
        {
            Assert.Equal(PlaybackState.Stopped, vm.State);
            Assert.False(_f.Engine.IsLoaded);
        }
    }

    [Fact]
    public void 上へ下へ_選択なしは何もしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.MoveUpCommand.Execute(null);
        vm.SelectedTrack = vm.Tracks[1];
        vm.MoveUpCommand.Execute(null);
        Assert.Equal(Song(1), vm.Tracks[0].Path);
        vm.MoveDownCommand.Execute(null);
        vm.MoveDownCommand.Execute(null);
        Assert.Equal(Song(1), vm.Tracks[2].Path);
    }

    [Fact]
    public void 並べ替えコマンド()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.Tracks[0].Info = new TrackInfo("Z", "", "", TimeSpan.Zero);
        vm.Tracks[1].Info = new TrackInfo("A", "", "", TimeSpan.Zero);
        vm.SortCommand.Execute("Title");
        Assert.Equal("A", vm.Tracks[0].Title);
    }

    [Fact]
    public void ファイル追加_取り消しは何もしない()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.AddFilesCommand.Execute(null);
        Assert.Empty(vm.Tracks);
    }

    [Fact]
    public void フォルダ追加_対応形式だけを名前順に()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.AddFolderCommand.Execute(null);   // 取り消し
        Assert.Empty(vm.Tracks);

        _f.Dialogs.FolderResult = "/music";
        _f.Folders["/music"] = ["/music/b.mp3", "/music/cover.jpg", "/music/A.flac"];
        vm.AddFolderCommand.Execute(null);
        Assert.Equal(["/music/A.flac", "/music/b.mp3"], vm.Tracks.Select(t => t.Path));
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void フォルダ追加_読めない_エラー表示(Type exceptionType)
    {
        PlayerViewModel vm = _f.CreateViewModel();
        _f.Dialogs.FolderResult = "/music";
        _f.FolderError = (Exception)Activator.CreateInstance(exceptionType, "だめ")!;
        vm.AddFolderCommand.Execute(null);
        Assert.Single(_f.Dialogs.Errors);
    }

    [Fact]
    public void フォルダ追加_想定外の例外はそのまま()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        _f.Dialogs.FolderResult = "/music";
        _f.FolderError = new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => vm.AddFolderCommand.Execute(null));
    }

    [Fact]
    public void プレイリストを開く_置き換える()
    {
        string list = Path.Combine(TestPaths.Root, "l.m3u");
        _f.Files.Files[list] = "x.mp3\ny.mp3\n";
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.PlayPause();

        vm.OpenPlaylistCommand.Execute(null);   // 取り消し
        Assert.Equal(2, vm.Tracks.Count);

        _f.Dialogs.OpenResults.Enqueue([list]);
        vm.OpenPlaylistCommand.Execute(null);
        Assert.Equal(["x", "y"], vm.Tracks.Select(t => t.Title));
        Assert.Equal(PlaybackState.Stopped, vm.State);
        Assert.Null(vm.CurrentTrack);
        Assert.Contains("プレイリストを開きました（2 曲）", _f.Status.Messages);
        Assert.Equal(SupportedFormats.PlaylistFilter, _f.Dialogs.OpenFilters[^1]);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void プレイリストを開く_読めない_エラー表示で今の曲は残す(Type exceptionType)
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        _f.Files.Throw = (Exception)Activator.CreateInstance(exceptionType, "だめ")!;
        _f.Dialogs.OpenResults.Enqueue(["/l.m3u"]);
        vm.OpenPlaylistCommand.Execute(null);
        Assert.Single(_f.Dialogs.Errors);
        Assert.Equal(2, vm.Tracks.Count);
    }

    [Fact]
    public void プレイリストを保存()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.SavePlaylistCommand.Execute(null);
        Assert.Contains("保存する曲がありません", _f.Status.Messages);

        vm.AddFiles([Song(0)], false);
        vm.SavePlaylistCommand.Execute(null);   // 取り消し
        Assert.Empty(_f.Files.Files);

        string path = Path.Combine(TestPaths.Root, "s.m3u8");
        _f.Dialogs.SaveResult = path;
        vm.SavePlaylistCommand.Execute(null);
        Assert.StartsWith("#EXTM3U", _f.Files.Files[path], StringComparison.Ordinal);
        Assert.Contains("プレイリストを保存しました：s.m3u8", _f.Status.Messages);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void プレイリストを保存_書けない_エラー表示(Type exceptionType)
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        _f.Dialogs.SaveResult = "/s.m3u8";
        _f.Files.Throw = (Exception)Activator.CreateInstance(exceptionType, "だめ")!;
        vm.SavePlaylistCommand.Execute(null);
        Assert.Single(_f.Dialogs.Errors);
    }

    // ───────────── コマンドと破棄 ─────────────

    [Fact]
    public void 再生系のコマンド()
    {
        PlayerViewModel vm = _f.CreateWithTracks(3);
        vm.PlayTrackCommand.Execute(vm.Tracks[1]);
        Assert.Equal(Song(1), _f.Engine.LoadedPath);
        vm.NextCommand.Execute(null);
        Assert.Equal(Song(2), _f.Engine.LoadedPath);
        vm.PreviousCommand.Execute(null);
        Assert.Equal(Song(1), _f.Engine.LoadedPath);
        vm.PlayPauseCommand.Execute(null);
        Assert.Equal(PlaybackState.Paused, vm.State);
        vm.StopCommand.Execute(null);
        Assert.Equal(PlaybackState.Stopped, vm.State);
    }

    [Fact]
    public void 破棄_2回目は何もしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.PlayPause();
        vm.Dispose();
        vm.Dispose();
        Assert.True(_f.Engine.Disposed);
        Assert.False(_f.Engine.HasEndedSubscribers);
    }

    [Fact]
    public void 破棄_再生していなくても安全()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.Dispose();
        Assert.True(_f.Engine.Disposed);
    }

    [Theory]
    [InlineData(5, 5, "+5")]
    [InlineData(0, 0, "0")]
    [InlineData(-3, -3, "-3")]
    [InlineData(30, 12, "+12")]
    [InlineData(-30, -12, "-12")]
    public void キー_丸めと表示とエンジンへの反映(int input, int expected, string text)
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.PitchSemitones = input;
        Assert.Equal(expected, vm.PitchSemitones);
        Assert.Equal(expected, _f.Engine.PitchSemitones);
        Assert.Equal(text, vm.PitchText);
    }

    [Theory]
    [InlineData(1.234, 1.25, "1.25倍")]
    [InlineData(0.1, 0.5, "0.50倍")]
    [InlineData(3, 2.0, "2.00倍")]
    [InlineData(0.76, 0.75, "0.75倍")]
    public void 速度_丸めと表示とエンジンへの反映(double input, double expected, string text)
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.Speed = input;
        Assert.Equal(expected, vm.Speed);
        Assert.Equal(expected, _f.Engine.Speed);
        Assert.Equal(text, vm.SpeedText);
    }

    [Fact]
    public void キーと速度_同じ値なら通知しない_元に戻す()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        vm.PitchSemitones = 0;
        vm.Speed = 1.01;   // 丸めると 1.00 で変化なし
        Assert.Empty(names);

        vm.PitchSemitones = 4;
        vm.Speed = 1.5;
        vm.ResetPitchCommand.Execute(null);
        vm.ResetSpeedCommand.Execute(null);
        Assert.Equal(0, vm.PitchSemitones);
        Assert.Equal(1.0, vm.Speed);
        Assert.Equal(0, _f.Engine.PitchSemitones);
        Assert.Equal(1.0, _f.Engine.Speed);
    }

    [Fact]
    public void キーと速度_保存と復元()
    {
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings { PitchSemitones = -2, Speed = 0.8 };
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal(-2, vm.PitchSemitones);
        Assert.Equal(0.8, vm.Speed);
        Assert.Equal(-2, _f.Engine.PitchSemitones);
        Assert.Equal(0.8, _f.Engine.Speed);

        vm.PitchSemitones = 7;
        vm.Speed = 1.75;
        vm.SaveState();
        var saved = (PlayerSettings)_f.Settings.Sections[ModeIds.Player];
        Assert.Equal(7, saved.PitchSemitones);
        Assert.Equal(1.75, saved.Speed);
    }

    [Fact]
    public void キーと速度_設定が範囲外_丸めて復元()
    {
        _f.Settings.Sections[ModeIds.Player] = new PlayerSettings { PitchSemitones = 99, Speed = 0 };
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal(12, vm.PitchSemitones);
        Assert.Equal(0.5, vm.Speed);
        Assert.Equal(0.5, _f.Engine.Speed);
    }

    [Fact]
    public void 現在の曲の変更を通知()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        vm.PlayPause();
        Assert.Contains(nameof(PlayerViewModel.CurrentTrack), names);
        Assert.Contains(nameof(PlayerViewModel.IsPlaying), names);
        Assert.Contains(nameof(PlayerViewModel.NowPlayingTitle), names);
    }
}
