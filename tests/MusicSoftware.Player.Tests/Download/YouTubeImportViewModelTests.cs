using MusicSoftware.Core.Platform;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Tests.Fakes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Player.Tests.Download;

/// <summary>YouTubeImportViewModel のテスト（詳細設計書 4.6、テスト仕様書 3.9）。</summary>
public class YouTubeImportViewModelTests
{
    private readonly YouTubeFixture _f = new();

    private FakeDialogs Dialogs => _f.Player.Dialogs;

    // ───────────── 作成と設定 ─────────────

    [Fact]
    public void 作成_引数null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new YouTubeImportViewModel(null!, _f.Deps, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new YouTubeImportViewModel(_f.Context, null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new YouTubeImportViewModel(_f.Context, _f.Deps, null!));
    }

    [Fact]
    public void 作成_設定なし_既定値()
    {
        YouTubeImportViewModel vm = _f.CreateViewModel();

        Assert.Equal(string.Empty, vm.Url);
        Assert.Equal(string.Empty, vm.UrlError);
        Assert.Equal(DownloadFormat.AudioM4a, vm.Format);
        Assert.Equal(DownloadFormats.ChoicesFor(OsInfo.Current), vm.FormatChoices);   // 動いている OS の選択肢（Mac の CI では MP3 なし）
        Assert.Equal(YouTubeFixture.DefaultFolder, vm.SaveFolder);
        Assert.False(vm.IsBusy);
        Assert.False(vm.CanDownload);
        Assert.False(vm.ConsentAccepted);
        Assert.Equal("yt-dlp（版数は取り込み時に確認します）", vm.VersionText);
        Assert.Null(vm.LastSavedPath);
        Assert.False(vm.DownloadCommand.CanExecute(null));
        Assert.False(vm.CancelCommand.CanExecute(null));
        Assert.True(vm.UpdateNowCommand.CanExecute(null));
        Assert.True(vm.ChangeFolderCommand.CanExecute(null));
    }

    /// <summary>
    /// OS ごとの選択肢と、保存された形式の扱い。
    /// 判定「定義にある値 &amp;&amp; この OS の選択肢にある」の複数条件網羅（真・真／真・偽／偽・—（短絡））。
    /// </summary>
    [Theory]
    [InlineData(OsKind.Windows, DownloadFormat.AudioMp3, DownloadFormat.AudioMp3)]   // 真・真（Windows は MP3 を使える）
    [InlineData(OsKind.MacOS, DownloadFormat.VideoMp4, DownloadFormat.VideoMp4)]     // 真・真（Mac でも MP4 は使える）
    [InlineData(OsKind.MacOS, DownloadFormat.AudioMp3, DownloadFormat.AudioM4a)]     // 真・偽（Mac の MP3 は M4A に戻す）
    [InlineData(OsKind.MacOS, (DownloadFormat)99, DownloadFormat.AudioM4a)]          // 偽（知らない形式は M4A）
    public void 作成_OSで使えない形式は既定に戻す(OsKind os, DownloadFormat saved, DownloadFormat expected)
    {
        _f.Player.Settings.Sections[YouTubeImportViewModel.SettingsSection] = new YouTubeImportSettings { Format = saved };

        var vm = new YouTubeImportViewModel(_f.Context, _f.Deps, _ => { }, os);

        Assert.Equal(expected, vm.Format);
        Assert.Equal(DownloadFormats.ChoicesFor(os), vm.FormatChoices);
    }

    [Theory]
    [InlineData("X:/保存", DownloadFormat.VideoMp4, "X:/保存", DownloadFormat.VideoMp4)]
    [InlineData(" ", (DownloadFormat)99, null, DownloadFormat.AudioM4a)]   // 空の保存先・知らない形式は既定に戻す
    public void 作成_前回の設定を復元(string folder, DownloadFormat format, string? expectedFolder, DownloadFormat expectedFormat)
    {
        _f.Player.Settings.Sections[YouTubeImportViewModel.SettingsSection] = new YouTubeImportSettings
        {
            SaveFolder = folder,
            Format = format,
            ConsentAccepted = true,
        };

        YouTubeImportViewModel vm = _f.CreateViewModel();

        Assert.Equal(expectedFolder ?? YouTubeFixture.DefaultFolder, vm.SaveFolder);
        Assert.Equal(expectedFormat, vm.Format);
        Assert.True(vm.ConsentAccepted);
    }

    [Theory]
    [InlineData("", "", false)]
    [InlineData("   ", "", false)]
    [InlineData("https://example.com", "YouTube の動画のリンク", false)]
    [InlineData(YouTubeFixture.VideoUrl, "", true)]
    public void リンク_入力で誤りの表示と取り込みの可否(string url, string errorStart, bool canDownload)
    {
        YouTubeImportViewModel vm = _f.CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.Url = "dummy";   // いったん変えてから
        vm.Url = url;

        Assert.StartsWith(errorStart, vm.UrlError, StringComparison.Ordinal);
        Assert.Equal(canDownload, vm.CanDownload);
        Assert.Equal(canDownload, vm.DownloadCommand.CanExecute(null));
        Assert.Contains(nameof(vm.CanDownload), changed);
    }

    [Fact]
    public void リンク_nullと同じ値()
    {
        YouTubeImportViewModel vm = _f.CreateViewModel();
        int count = 0;
        vm.PropertyChanged += (_, _) => count++;

        vm.Url = null!;   // 空として扱い、変化なし

        Assert.Equal(string.Empty, vm.Url);
        Assert.Equal(0, count);
    }

    [Fact]
    public void 保存_既定の保存先はnull_変えた保存先は記録()
    {
        YouTubeImportViewModel vm = _f.CreateViewModel();
        vm.Format = DownloadFormat.AudioMp3;
        vm.SaveState();
        Assert.Null(_f.SavedSettings.SaveFolder);
        Assert.Equal(DownloadFormat.AudioMp3, _f.SavedSettings.Format);

        Dialogs.FolderResult = "Y:/別";
        vm.ChangeFolderCommand.Execute(null);

        Assert.Equal("Y:/別", vm.SaveFolder);
        Assert.Equal("Y:/別", _f.SavedSettings.SaveFolder);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void 保存先の変更_選ばなかった_そのまま(string? picked)
    {
        YouTubeImportViewModel vm = _f.CreateViewModel();
        Dialogs.FolderResult = picked;

        vm.ChangeFolderCommand.Execute(null);

        Assert.Equal(YouTubeFixture.DefaultFolder, vm.SaveFolder);
        Assert.False(_f.Player.Settings.Sections.ContainsKey(YouTubeImportViewModel.SettingsSection));
    }

    // ───────────── 同意 ─────────────

    [Fact]
    public void 同意_同意済みなら確認しない()
    {
        YouTubeImportViewModel vm = _f.CreateReady();

        Assert.True(vm.EnsureConsent());
        Assert.Equal(0, Dialogs.ConfirmCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 同意_未同意なら確認して結果を覚える(bool answer)
    {
        YouTubeImportViewModel vm = _f.CreateViewModel();
        Dialogs.ConfirmResult = answer;

        Assert.Equal(answer, vm.EnsureConsent());

        Assert.Equal(1, Dialogs.ConfirmCount);
        Assert.Equal(answer, vm.ConsentAccepted);
        Assert.Equal(answer, _f.Player.Settings.Sections.ContainsKey(YouTubeImportViewModel.SettingsSection) && _f.SavedSettings.ConsentAccepted);
    }

    // ───────────── 取り込み ─────────────

    [Fact]
    public async Task 取り込み_リンクが正しくない_何もしない()
    {
        YouTubeImportViewModel vm = _f.CreateReady("https://example.com");

        await vm.DownloadAsync();

        Assert.Empty(_f.Runner.Calls);
    }

    [Fact]
    public async Task 取り込み_同意しない_何もしない()
    {
        YouTubeImportViewModel vm = _f.CreateViewModel();
        vm.Url = YouTubeFixture.VideoUrl;
        Dialogs.ConfirmResult = false;

        await vm.DownloadAsync();

        Assert.Empty(_f.Runner.Calls);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task 取り込み_ツールが足りない_知らせる()
    {
        _f.Files.Remove(_f.Tools.DenoPath);
        YouTubeImportViewModel vm = _f.CreateReady();

        await vm.DownloadAsync();

        Assert.Single(Dialogs.Errors);
        Assert.Contains("Deno", vm.StatusText, StringComparison.Ordinal);
        Assert.Empty(_f.Runner.DownloadCalls);
        Assert.False(vm.IsBusy);
        MusicSoftware.Core.Diagnostics.ProblemReport report = Assert.Single(_f.Player.Problems.Reports);
        Assert.Equal(vm.StatusText, report.Details["error"]);
        Assert.Null(report.Details["ytdlp_output"]);
        Assert.Equal(string.Empty, vm.Url);
    }

    [Fact]
    public async Task 取り込み_音声_プレイリストに追加()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        var log = new TaskLog(_f.Player.Tasks);
        string saved = Path.Combine(YouTubeFixture.DefaultFolder, "曲 [dQw4w9WgXcQ].m4a");
        _f.Runner.DownloadLines = ["MSP-PROGRESS 1 4 NA", "MSP-FILE " + saved];
        var busy = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsBusy))
            {
                busy.Add(vm.IsBusy);
            }
        };

        await vm.DownloadAsync();

        Assert.Equal([true, false], busy);
        Assert.Equal([[saved]], _f.AddedToPlaylist);
        Assert.Equal(saved, vm.LastSavedPath);
        Assert.Equal(100, vm.ProgressPercent);
        Assert.False(vm.IsIndeterminate);
        Assert.Equal("保存してプレイリストに追加しました: 曲 [dQw4w9WgXcQ].m4a", vm.StatusText);
        Assert.Equal(["取り込みました: 曲 [dQw4w9WgXcQ].m4a"], _f.Player.Status.Messages);
        Assert.Empty(_f.Opened);
        Assert.Empty(_f.Runner.UpdateCalls);   // 今日は確かめ済み
        Assert.Equal("yt-dlp 2025.11.12", vm.VersionText);
        Assert.Contains("--audio-format", _f.Runner.DownloadCalls.Single().Arguments);
        Assert.Equal(string.Empty, vm.Url);          // 成功したら入力欄を空にする
        Assert.False(vm.CanDownload);
        Assert.Empty(_f.Player.Problems.Reports);    // 成功は報告しない
        Assert.Equal(new[] { "URL 取り込み" }, log.Completed);   // ステータスバー・タスクバーに出して終わりを知らせる（Issue #181）
        Assert.Empty(_f.Player.Tasks.Running);
    }

    [Fact]
    public async Task 取り込み_動画_保存先を開く()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        vm.Format = DownloadFormat.VideoMp4;
        _f.Runner.DownloadLines = ["MSP-FILE X:/v.mp4"];

        await vm.DownloadAsync();

        Assert.Empty(_f.AddedToPlaylist);
        Assert.Equal(["X:/v.mp4"], _f.Opened);
        Assert.Equal("保存しました: v.mp4", vm.StatusText);
        Assert.Equal(string.Empty, vm.Url);
    }

    [Fact]
    public async Task 取り込み_成功したが保存先が分からない()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        var log = new TaskLog(_f.Player.Tasks);

        await vm.DownloadAsync();

        Assert.Empty(_f.AddedToPlaylist);
        Assert.Null(vm.LastSavedPath);
        Assert.StartsWith("終わりましたが", vm.StatusText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, vm.Url);          // ダウンロード自体は成功なので空にする
        Assert.Empty(_f.Player.Problems.Reports);
        Assert.Equal(new[] { "URL 取り込み" }, log.Completed);
    }

    [Theory]
    [InlineData(new[] { "ERROR: Video unavailable" }, "Video unavailable")]
    [InlineData(new string[0], "原因は分かりませんでした。")]
    public async Task 取り込み_失敗_原因と助言を知らせる(string[] lines, string reason)
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        var log = new TaskLog(_f.Player.Tasks);
        _f.Runner.DownloadLines = lines;
        _f.Runner.DownloadExit = 1;

        await vm.DownloadAsync();

        Assert.Equal($"ダウンロードできませんでした。{reason}\n{YouTubeImportViewModel.FailureHint}", vm.StatusText);
        Assert.Equal([vm.StatusText], Dialogs.Errors);
        Assert.Empty(_f.AddedToPlaylist);
        Assert.Equal(string.Empty, vm.Url);          // 失敗したら報告して空にする
        Assert.Single(_f.Player.Problems.Reports);
        Assert.True(log.Showed("URL 取り込み…"));
        Assert.Empty(log.Completed);   // 失敗では終わりを知らせない
        Assert.Empty(_f.Player.Tasks.Running);
    }

    [Fact]
    public async Task 取り込み_失敗_ffmpegを起動できないときはウイルス対策の案内を出す()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Runner.DownloadLines = ["MSP-PP ExtractAudio", "ERROR: Postprocessing: ffmpeg not found. Please install or provide the path using --ffmpeg-location"];
        _f.Runner.DownloadExit = 1;

        await vm.DownloadAsync();

        Assert.Equal(
            "ダウンロードできませんでした。Postprocessing: ffmpeg not found. Please install or provide the path using --ffmpeg-location\n"
            + DownloadRules.ToolBlockedHint,
            vm.StatusText);
        Assert.Equal([vm.StatusText], Dialogs.Errors);
        Assert.Single(_f.Player.Problems.Reports);   // 報告はこれまでどおり送る
    }

    [Theory]
    [InlineData("ERROR: [youtube] dQw4w9WgXcQ: Sign in to confirm your age. This video may be inappropriate for some users. Use --cookies-from-browser or --cookies for the authentication.")]
    [InlineData("ERROR: [youtube] dQw4w9WgXcQ: This video is age-restricted")]
    public async Task 取り込み_年齢制限_はっきり知らせて報告しない(string line)
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Runner.DownloadLines = [line];
        _f.Runner.DownloadExit = 1;

        await vm.DownloadAsync();

        Assert.Equal(YouTubeImportViewModel.AgeRestrictedMessage, vm.StatusText);   // 更新の助言は付けない
        Assert.Equal([vm.StatusText], Dialogs.Errors);
        Assert.Empty(_f.AddedToPlaylist);
        Assert.Equal(string.Empty, vm.Url);                 // ほかの失敗と同じく入力欄は空にする
        Assert.Empty(_f.Player.Problems.Reports);          // 不具合ではないので報告しない
        Assert.False(vm.IsBusy);
    }

    [Theory]
    [InlineData(new[] { "MSP-PROGRESS 1 4 NA", "[youtube] dQw4w9WgXcQ: x", "ERROR: [youtube] dQw4w9WgXcQ: Sign in" },
        "YouTube取り込みの失敗: [youtube] （動画ID）: Sign in", "[youtube] dQw4w9WgXcQ: Sign in", "[youtube] dQw4w9WgXcQ: x\nERROR: [youtube] dQw4w9WgXcQ: Sign in")]
    [InlineData(new string[0], "YouTube取り込みの失敗: 原因不明", null, "")]
    public async Task 取り込み_失敗_報告の中身(string[] lines, string summary, string? error, string output)
    {
        YouTubeImportViewModel vm = _f.CreateReady("https://youtu.be/dQw4w9WgXcQ?si=abc");
        vm.Format = DownloadFormat.AudioMp3;
        _f.Runner.DownloadLines = lines;
        _f.Runner.DownloadExit = 1;

        await vm.DownloadAsync();

        MusicSoftware.Core.Diagnostics.ProblemReport report = Assert.Single(_f.Player.Problems.Reports);
        Assert.Equal(YouTubeImportViewModel.ReportCategory, report.Category);
        Assert.Equal(summary, report.Summary);
        Assert.Equal(YouTubeFixture.VideoUrl, report.Details["url"]);   // 整えたリンク（余分な引数は付けない）
        Assert.Equal("AudioMp3", report.Details["format"]);
        Assert.Equal("2025.11.12", report.Details["ytdlp_version"]);
        Assert.Equal(error, report.Details["error"]);
        Assert.Equal(output, report.Details["ytdlp_output"]);
    }

    [Fact]
    public async Task 取り込み_起動できない_知らせる()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        var log = new TaskLog(_f.Player.Tasks);
        _f.Runner.DownloadThrows = new InvalidOperationException("start failed");

        await vm.DownloadAsync();

        Assert.Equal("yt-dlp を動かせませんでした", vm.StatusText);
        Assert.Single(Dialogs.Errors);
        Assert.Contains(_f.Player.Logger.Messages, m => m.StartsWith("ERROR", StringComparison.Ordinal));
        Assert.False(vm.IsBusy);
        MusicSoftware.Core.Diagnostics.ProblemReport report = Assert.Single(_f.Player.Problems.Reports);
        Assert.Equal("start failed", report.Details["error"]);
        Assert.Equal("YouTube取り込みの失敗: start failed", report.Summary);
        Assert.Equal(string.Empty, vm.Url);
        Assert.Empty(log.Completed);
        Assert.Empty(_f.Player.Tasks.Running);
    }

    [Theory]
    [InlineData(true, "中止しました（作りかけのファイルを 1 個消しました）。")]
    [InlineData(false, "中止しました。")]
    public async Task 取り込み_中止_作りかけを消す(bool hasLeftover, string status)
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Runner.DownloadWaitsForCancel = true;
        string part = Path.Combine(YouTubeFixture.DefaultFolder, "曲 [dQw4w9WgXcQ].m4a.part");
        _f.FolderContents[YouTubeFixture.DefaultFolder] = hasLeftover ? [part] : [];

        Task task = vm.DownloadAsync();
        await _f.Runner.DownloadStarted.Task;
        Assert.True(vm.IsBusy);
        Assert.True(vm.CancelCommand.CanExecute(null));
        Assert.False(vm.UpdateNowCommand.CanExecute(null));
        Assert.False(vm.ChangeFolderCommand.CanExecute(null));
        Assert.False(vm.DownloadCommand.CanExecute(null));
        vm.CancelCommand.Execute(null);
        await task;

        Assert.Equal(status, vm.StatusText);
        Assert.Equal(hasLeftover ? [part] : [], _f.Deleted);
        Assert.False(vm.IsBusy);
        Assert.Equal(YouTubeFixture.VideoUrl, vm.Url);   // 中止ではリンクを残す
        Assert.Empty(_f.Player.Problems.Reports);        // 中止は報告しない
    }

    [Fact]
    public async Task 取り込み_処理中にもう一度_何もしない()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Runner.DownloadWaitsForCancel = true;
        Task first = vm.DownloadAsync();
        await _f.Runner.DownloadStarted.Task;

        await vm.DownloadAsync();
        await vm.UpdateNowAsync();

        Assert.Single(_f.Runner.DownloadCalls);
        Assert.Empty(_f.Runner.UpdateCalls);
        vm.Cancel();
        await first;
    }

    // ───────────── 自動更新 ─────────────

    [Fact]
    public async Task 自動更新_1日たっていたら取り込み前に更新する()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Player.Time.Advance(TimeSpan.FromDays(1));

        await vm.DownloadAsync();

        Assert.Single(_f.Runner.UpdateCalls);
        Assert.Equal(_f.Player.Time.Now, _f.SavedSettings.LastUpdateCheck);
        Assert.Equal("yt-dlp 2025.12.01", vm.VersionText);
        Assert.Single(_f.Runner.DownloadCalls);
        Assert.StartsWith("終わりましたが", vm.StatusText, StringComparison.Ordinal);   // 更新の文で上書きしない
    }

    [Theory]
    [InlineData(1)]       // 更新が失敗しても
    [InlineData(-1)]      // 起動できなくても
    public async Task 自動更新_失敗しても取り込みは続ける(int mode)
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Player.Time.Advance(TimeSpan.FromDays(2));
        if (mode > 0)
        {
            _f.Runner.UpdateExit = 1;
        }
        else
        {
            _f.Runner.UpdateThrows = new InvalidOperationException("壊れている");
        }

        await vm.DownloadAsync();

        Assert.Single(_f.Runner.DownloadCalls);
        Assert.Equal(_f.Player.Time.Now, _f.SavedSettings.LastUpdateCheck);
        Assert.Empty(Dialogs.Errors);
    }

    [Fact]
    public async Task 自動更新_中止は取り込みの中止として扱う()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Player.Time.Advance(TimeSpan.FromDays(2));
        _f.Runner.UpdateThrows = new OperationCanceledException();

        await vm.DownloadAsync();

        Assert.Equal("中止しました。", vm.StatusText);
        Assert.Empty(_f.Runner.DownloadCalls);
    }

    // ───────────── 今すぐ更新 ─────────────

    [Theory]
    [InlineData(0, "更新を確かめました（yt-dlp 2025.12.01）。yt-dlp is up to date (stable@2025.12.01)")]
    [InlineData(1, "yt-dlp を更新できませんでした。yt-dlp is up to date (stable@2025.12.01)")]
    public async Task 今すぐ更新_結果を表示(int exitCode, string status)
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Runner.UpdateExit = exitCode;

        vm.UpdateNowCommand.Execute(null);
        await Task.Yield();
        await vm.UpdateNowAsync();

        Assert.Equal(status, vm.StatusText);
        Assert.Equal(2, _f.Runner.UpdateCalls.Count());
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task 今すぐ更新_ツールが足りない_更新しない()
    {
        _f.Files.Remove(_f.Tools.FfmpegExe);
        YouTubeImportViewModel vm = _f.CreateReady();

        await vm.UpdateNowAsync();

        Assert.Empty(_f.Runner.UpdateCalls);
        Assert.Contains("ffmpeg", vm.StatusText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "中止しました。")]
    [InlineData(false, "yt-dlp を更新できませんでした")]
    public async Task 今すぐ更新_例外(bool canceled, string status)
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        var log = new TaskLog(_f.Player.Tasks);
        _f.Runner.UpdateThrows = canceled ? new OperationCanceledException() : new InvalidOperationException("broken");

        await vm.UpdateNowAsync();

        Assert.Equal(status, vm.StatusText);
        Assert.False(vm.IsBusy);
        Assert.True(log.Showed("yt-dlp の更新…"));
        Assert.Empty(log.Completed);
        Assert.Empty(_f.Player.Tasks.Running);
    }

    // ───────────── 進み具合の表示 ─────────────

    [Fact]
    public async Task 進み具合_出力に合わせて変わる_終わった後は無視()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        _f.Player.Dispatcher.Immediate = false;   // 出力は UI スレッドに送られてから処理される
        _f.Runner.DownloadWaitsForCancel = true;
        _f.Runner.DownloadLines = ["MSP-PROGRESS 1 4 NA", "MSP-PROGRESS NA NA NA", "MSP-PP FFmpegExtractAudio", "[download] other"];
        Task task = vm.DownloadAsync();
        await _f.Runner.DownloadStarted.Task;
        List<Action> pending = _f.Player.Dispatcher.Pending.ToList();
        Assert.Equal(4, pending.Count);

        Assert.Equal("URL 取り込み…", _f.Player.Tasks.Summary.Text);   // ステータスバーの共通の場所（Issue #181）
        pending[0]();
        Assert.Equal(25, vm.ProgressPercent);
        Assert.False(vm.IsIndeterminate);
        Assert.Equal("ダウンロードしています… 25%", vm.StatusText);
        Assert.Equal("URL 取り込み 25%", _f.Player.Tasks.Summary.Text);

        pending[1]();
        Assert.True(vm.IsIndeterminate);
        Assert.Equal("ダウンロードしています…", vm.StatusText);
        Assert.Equal("URL 取り込み…", _f.Player.Tasks.Summary.Text);

        pending[2]();
        Assert.Equal("変換しています…", vm.StatusText);
        Assert.Equal("URL 取り込み…", _f.Player.Tasks.Summary.Text);

        pending[3]();
        Assert.Equal("変換しています…", vm.StatusText);   // そのほかの行は無視

        vm.Cancel();
        await task;
        pending[0]();   // 終わった後に届いた出力は無視
        Assert.Equal("中止しました。", vm.StatusText);
        Assert.Empty(_f.Player.Tasks.Running);   // 中止したら進み具合を消す
    }

    // ───────────── 保存先を開く・後始末 ─────────────

    [Fact]
    public async Task 保存先を開く_保存したファイルがあればそれを選ぶ()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        vm.OpenFolderCommand.Execute(null);
        Assert.Equal([YouTubeFixture.DefaultFolder], _f.Opened);          // まだ保存していない
        Assert.Equal([YouTubeFixture.DefaultFolder], _f.CreatedFolders);   // なければ作る

        _f.Runner.DownloadLines = ["MSP-FILE X:/a.m4a"];
        await vm.DownloadAsync();
        vm.OpenFolderCommand.Execute(null);
        Assert.Equal(YouTubeFixture.DefaultFolder, _f.Opened[^1]);       // ファイルが消されていればフォルダ

        _f.Files.Add("X:/a.m4a");
        vm.OpenFolderCommand.Execute(null);
        Assert.Equal("X:/a.m4a", _f.Opened[^1]);
    }

    [Fact]
    public void 保存先を開く_作れない_知らせる()
    {
        YouTubeImportViewModel vm = _f.CreateViewModel();
        _f.CreateFolderThrows = new UnauthorizedAccessException("拒否");

        vm.OpenFolderCommand.Execute(null);

        Assert.Equal([FailureExplainer.Compose("保存先を開けませんでした。", _f.CreateFolderThrows)], Dialogs.Errors);
        Assert.Empty(_f.Opened);
    }

    [Fact]
    public async Task 破棄_処理中なら中止_2回目は何もしない()
    {
        YouTubeImportViewModel vm = _f.CreateReady();
        vm.Cancel();   // 処理していなければ何も起きない
        _f.Runner.DownloadWaitsForCancel = true;
        Task task = vm.DownloadAsync();
        await _f.Runner.DownloadStarted.Task;

        vm.Dispose();
        await task;
        vm.Dispose();

        Assert.Equal("中止しました。", vm.StatusText);
    }

    // ───────────── プレイヤーとのつながり ─────────────

    [Fact]
    public void プレイヤー_部品がなければ取り込みなし()
    {
        PlayerViewModel player = _f.Player.CreateViewModel();
        Assert.Null(player.YouTubeImport);
        player.SaveState();
        player.Dispose();
        Assert.False(_f.Player.Settings.Sections.ContainsKey(YouTubeImportViewModel.SettingsSection));
    }

    [Fact]
    public async Task プレイヤー_音声はプレイリストに入り_設定も保存()
    {
        PlayerDependencies deps = _f.Player.Deps;
        var player = new PlayerViewModel(_f.Context, new PlayerDependencies
        {
            Engine = deps.Engine,
            TagReader = deps.TagReader,
            WaveformLoader = deps.WaveformLoader,
            ChordAnalyzer = deps.ChordAnalyzer,
            FileStore = deps.FileStore,
            FileExists = deps.FileExists,
            RunInBackground = deps.RunInBackground,
            YouTube = _f.Deps,
        });
        YouTubeImportViewModel vm = player.YouTubeImport!;
        Dialogs.ConfirmResult = true;
        vm.Url = YouTubeFixture.VideoUrl;
        _f.Runner.DownloadLines = ["MSP-FILE " + TestPaths.Song(0)];

        await vm.DownloadAsync();
        player.SaveState();
        player.Dispose();

        Assert.Equal([TestPaths.Song(0)], player.Tracks.Select(t => t.Path));
        Assert.True(_f.SavedSettings.ConsentAccepted);
    }
}
