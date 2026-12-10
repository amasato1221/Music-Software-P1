using MusicSoftware.Player.Download;

namespace MusicSoftware.Player.Tests.Download;

/// <summary>YtDlpService のテスト（詳細設計書 4.6、テスト仕様書 3.9）。</summary>
public class YtDlpServiceTests
{
    private readonly YouTubeFixture _f = new();

    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public void 作成_引数null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new YtDlpService(null!, _f.Player.Logger));
        Assert.Throws<ArgumentNullException>(() => new YtDlpService(_f.Deps, null!));
    }

    // 足りないツールの組み合わせ（複数条件網羅：同梱 yt-dlp × 写し × ffmpeg × Deno）
    [Theory]
    [InlineData(true, false, true, true, null)]
    [InlineData(false, true, true, true, null)]
    [InlineData(true, true, true, true, null)]
    [InlineData(false, false, true, true, "yt-dlp")]
    [InlineData(true, false, false, true, "ffmpeg")]
    [InlineData(true, false, true, false, "Deno")]
    [InlineData(false, false, false, false, "yt-dlp・ffmpeg・Deno")]
    [InlineData(false, true, false, true, "ffmpeg")]
    public async Task 準備_足りないツール(bool bundled, bool updatable, bool ffmpeg, bool deno, string? missing)
    {
        _f.Files.Clear();
        Set(_f.Tools.BundledYtDlp, bundled);
        Set(_f.Tools.UpdatableYtDlp, updatable);
        Set(_f.Tools.FfmpegExe, ffmpeg);
        Set(_f.Tools.DenoPath, deno);
        YtDlpService service = _f.CreateService();

        string? problem = await service.PrepareAsync(None);

        if (missing is null)
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.Equal($"取り込みに必要なツール（{missing}）が見つかりません。アプリを入れ直してください。ウイルス対策ソフトに消された場合は、先に許可してから入れ直してください。", problem);
            Assert.Empty(_f.Runner.Calls);
        }
    }

    [Fact]
    public async Task 準備_写しがない_同梱版を写して使う()
    {
        YtDlpService service = _f.CreateService();
        Assert.Equal(_f.Tools.BundledYtDlp, service.ExecutablePath);

        Assert.Null(await service.PrepareAsync(None));

        Assert.Equal([(_f.Tools.BundledYtDlp, _f.Tools.UpdatableYtDlp)], _f.Copies);
        Assert.Equal(_f.Tools.UpdatableYtDlp, service.ExecutablePath);
        Assert.Equal("2025.11.12", service.CurrentVersion);
        Assert.Single(_f.Runner.VersionCalls);   // 写した後の版数だけ調べる
    }

    [Theory]
    [InlineData("2025.12.01", "2025.11.12", true)]    // 同梱版のほうが新しい（アプリを更新した）
    [InlineData("2025.11.12", "2025.11.12", false)]   // 同じ
    [InlineData("2025.11.12", "2025.12.01", false)]   // 写しのほうが新しい（自動更新した）
    [InlineData("2025.11.12", null, true)]            // 写しが壊れていて版数が分からない
    [InlineData(null, "2025.11.12", false)]           // 同梱版の版数が分からない
    public async Task 準備_写しがある_新しいときだけ写し直す(string? bundled, string? current, bool copied)
    {
        _f.Files.Add(_f.Tools.UpdatableYtDlp);
        _f.Runner.Versions[_f.Tools.BundledYtDlp] = bundled;
        _f.Runner.Versions[_f.Tools.UpdatableYtDlp] = current;
        YtDlpService service = _f.CreateService();

        Assert.Null(await service.PrepareAsync(None));

        Assert.Equal(copied, _f.Copies.Count == 1);
        Assert.Equal(3, _f.Runner.VersionCalls.Count());
    }

    [Fact]
    public async Task 準備_同梱版がない_写しをそのまま使う()
    {
        _f.Files.Remove(_f.Tools.BundledYtDlp);
        _f.Files.Add(_f.Tools.UpdatableYtDlp);
        YtDlpService service = _f.CreateService();

        Assert.Null(await service.PrepareAsync(None));

        Assert.Empty(_f.Copies);
        Assert.Equal([_f.Tools.UpdatableYtDlp], _f.Runner.VersionCalls.Select(c => c.FileName));
    }

    [Fact]
    public async Task 準備_写せない_記録して同梱版で続ける()
    {
        _f.CopyThrows = new UnauthorizedAccessException("拒否");
        YtDlpService service = _f.CreateService();

        Assert.Null(await service.PrepareAsync(None));

        Assert.Equal(_f.Tools.BundledYtDlp, service.ExecutablePath);
        Assert.Contains(_f.Player.Logger.Messages, m => m.Contains("写せませんでした", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 準備_2回目は何もしない()
    {
        YtDlpService service = _f.CreateService();
        await service.PrepareAsync(None);
        int calls = _f.Runner.Calls.Count;

        Assert.Null(await service.PrepareAsync(None));

        Assert.Equal(calls, _f.Runner.Calls.Count);
        Assert.Single(_f.Copies);
    }

    [Fact]
    public async Task 準備_版数を調べられない_null()
    {
        _f.Runner.Versions[_f.Tools.UpdatableYtDlp] = null;
        YtDlpService service = _f.CreateService();

        Assert.Null(await service.PrepareAsync(None));
        Assert.Null(service.CurrentVersion);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(100, false)]   // 更新の失敗（通信できないなど）
    [InlineData(1, false)]
    public async Task 更新_終了コードで成否(int exitCode, bool success)
    {
        YtDlpService service = _f.CreateService();
        await service.PrepareAsync(None);
        _f.Runner.UpdateExit = exitCode;
        _f.Runner.UpdateLines = ["Updating to stable@2025.12.01", "   ", "Updated yt-dlp to stable@2025.12.01", ""];

        YtDlpUpdateResult result = await service.UpdateAsync(None);

        Assert.Equal(success, result.Success);
        Assert.Equal("Updated yt-dlp to stable@2025.12.01", result.Message);   // 空行は飛ばして最後の文
        Assert.Equal(success ? "2025.12.01" : "2025.11.12", service.CurrentVersion);
        Assert.Equal(_f.Tools.UpdatableYtDlp, _f.Runner.UpdateCalls.Single().FileName);
    }

    [Fact]
    public async Task 取り込み_成功_保存先と進み具合()
    {
        YtDlpService service = _f.CreateService();
        await service.PrepareAsync(None);
        _f.Runner.DownloadLines = ["MSP-PROGRESS 1 2 NA", "MSP-FILE C:/x/a.m4a", "MSP-FILE C:/x/b.m4a"];
        var lines = new List<YtDlpLine>();

        YtDlpDownloadResult result = await service.DownloadAsync(YouTubeFixture.VideoUrl, DownloadFormat.AudioM4a, "OUT", lines.Add, None);

        Assert.Equal((true, "C:/x/b.m4a", (string?)null), (result.Success, result.SavedPath, result.Error));   // 最後に出たパス
        Assert.Equal(["MSP-FILE C:/x/a.m4a", "MSP-FILE C:/x/b.m4a"], result.OutputTail);   // 進み具合の行は残さない
        Assert.Equal(3, lines.Count);
        Assert.Equal(["OUT"], _f.CreatedFolders);
        Assert.Equal(_f.Tools.UpdatableYtDlp, _f.Runner.DownloadCalls.Single().FileName);
    }

    [Theory]
    [InlineData(YtDlpService.OutputTailLines, 0)]        // ちょうど上限：捨てない
    [InlineData(YtDlpService.OutputTailLines + 3, 3)]    // 上限を超えた：古い行から捨てる
    public async Task 取り込み_出力の最後だけ残す(int count, int dropped)
    {
        YtDlpService service = _f.CreateService();
        _f.Runner.DownloadLines = Enumerable.Range(0, count).Select(i => $"line {i}").ToArray();

        YtDlpDownloadResult result = await service.DownloadAsync(YouTubeFixture.VideoUrl, DownloadFormat.AudioM4a, "OUT", _ => { }, None);

        Assert.Equal(YtDlpService.OutputTailLines, result.OutputTail!.Count);
        Assert.Equal($"line {dropped}", result.OutputTail[0]);
        Assert.Equal($"line {count - 1}", result.OutputTail[^1]);
    }

    [Fact]
    public async Task 取り込み_失敗_最後のエラーを返して記録()
    {
        YtDlpService service = _f.CreateService();
        _f.Runner.DownloadLines = ["ERROR: one", "WARNING: w", "ERROR: two"];
        _f.Runner.DownloadExit = 1;

        YtDlpDownloadResult result = await service.DownloadAsync(YouTubeFixture.VideoUrl, DownloadFormat.VideoMp4, "OUT", _ => { }, None);

        Assert.Equal((false, (string?)null, "two"), (result.Success, result.SavedPath, result.Error));
        Assert.Equal(["ERROR: one", "WARNING: w", "ERROR: two"], result.OutputTail);
        Assert.Contains(_f.Player.Logger.Messages, m => m.Contains("終了コード 1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 取り込み_通知先null_例外()
    {
        YtDlpService service = _f.CreateService();
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.DownloadAsync("u", DownloadFormat.AudioM4a, "OUT", null!, None));
    }

    [Fact]
    public void 後片付け_作りかけだけ消す_消せないものは残す()
    {
        string a = Path.Combine("OUT", $"曲 [{YouTubeFixture.VideoId}].m4a.part");
        string b = Path.Combine("OUT", $"曲 [{YouTubeFixture.VideoId}].f137.mp4");
        string c = Path.Combine("OUT", $"曲 [{YouTubeFixture.VideoId}].m4a");
        string d = Path.Combine("OUT", $"曲 [{YouTubeFixture.VideoId}].ytdl");
        _f.FolderContents["OUT"] = [a, b, c, d];
        _f.UndeletableFiles.Add(d);

        int count = _f.CreateService().CleanLeftovers("OUT", YouTubeFixture.VideoId);

        Assert.Equal(2, count);
        Assert.Equal([a, b], _f.Deleted);
        Assert.Contains(_f.Player.Logger.Messages, m => m.Contains("消せませんでした", StringComparison.Ordinal));
    }

    [Fact]
    public void 後片付け_フォルダを読めない_0()
    {
        _f.EnumerateThrows = new DirectoryNotFoundException("ない");

        Assert.Equal(0, _f.CreateService().CleanLeftovers("OUT", YouTubeFixture.VideoId));
        Assert.Contains(_f.Player.Logger.Messages, m => m.Contains("読めませんでした", StringComparison.Ordinal));
    }

    [Fact]
    public void 既定の部品_本物のファイル操作()
    {
        string root = Path.Combine(Path.GetTempPath(), "yt-deps-" + Guid.NewGuid().ToString("N"));
        try
        {
            var deps = new YouTubeImportDependencies
            {
                Runner = _f.Runner,
                Tools = _f.Tools,
                DefaultSaveFolder = root,
            };
            string source = Path.Combine(root, "a.txt");
            string dest = Path.Combine(root, "sub", "b.txt");

            deps.CreateDirectory(root);
            File.WriteAllText(source, "x");
            deps.CopyFile(source, dest);   // 写し先のフォルダも作る
            deps.CopyFile(source, dest);   // 上書きできる
            deps.OpenInExplorer(root);     // 既定では何もしない

            Assert.True(deps.FileExists(dest));
            Assert.Equal([source], deps.EnumerateFiles(root));
            deps.DeleteFile(dest);
            Assert.False(deps.FileExists(dest));
            Assert.Same(TimeProvider.System, deps.Time);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private void Set(string path, bool exists)
    {
        if (exists)
        {
            _f.Files.Add(path);
        }
    }
}
