using MusicSoftware.Core.Logging;

namespace MusicSoftware.Player.Download;

/// <summary>yt-dlp の更新の結果</summary>
/// <param name="Success">更新できた（または最新だった）</param>
/// <param name="Message">yt-dlp が最後に出した文</param>
public sealed record YtDlpUpdateResult(bool Success, string Message);

/// <summary>ダウンロードの結果</summary>
/// <param name="Success">yt-dlp が正常に終わった</param>
/// <param name="SavedPath">保存したファイル（分からなかったときは null）</param>
/// <param name="Error">yt-dlp が出した最後のエラー</param>
/// <param name="OutputTail">yt-dlp の出力の最後の部分（進み具合の行を除く。失敗の報告に添える）</param>
public sealed record YtDlpDownloadResult(bool Success, string? SavedPath, string? Error, IReadOnlyList<string>? OutputTail = null);

/// <summary>
/// yt-dlp を動かす。同梱ツールの確認、更新できる場所への写し、更新、ダウンロード、中止後の後片付けを受け持つ。
/// </summary>
public sealed class YtDlpService
{
    /// <summary>失敗の報告に添える yt-dlp の出力の行数</summary>
    public const int OutputTailLines = 50;

    private readonly YouTubeImportDependencies _deps;
    private readonly IAppLogger _logger;
    private bool _prepared;

    /// <summary>作成する。</summary>
    public YtDlpService(YouTubeImportDependencies deps, IAppLogger logger)
    {
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>実際に動かす yt-dlp.exe（更新できる場所の写しがあればそちら）</summary>
    public string ExecutablePath => _deps.FileExists(_deps.Tools.UpdatableYtDlp) ? _deps.Tools.UpdatableYtDlp : _deps.Tools.BundledYtDlp;

    /// <summary>今の yt-dlp の版数（まだ調べていなければ null）</summary>
    public string? CurrentVersion { get; private set; }

    /// <summary>
    /// 使える状態にする。足りないツールがあればその説明を返し、そろっていれば null を返す。
    /// 初回は同梱の yt-dlp を更新できる場所へ写す。アプリの更新で同梱版のほうが新しくなったときも写し直す。
    /// </summary>
    public async Task<string?> PrepareAsync(CancellationToken cancellationToken)
    {
        YouTubeToolPaths tools = _deps.Tools;
        bool hasBundled = _deps.FileExists(tools.BundledYtDlp);
        var missing = new List<string>();
        if (!hasBundled && !_deps.FileExists(tools.UpdatableYtDlp))
        {
            missing.Add("yt-dlp");
        }

        if (!_deps.FileExists(tools.FfmpegExe))
        {
            missing.Add("ffmpeg");
        }

        if (!_deps.FileExists(tools.DenoPath))
        {
            missing.Add("Deno");
        }

        if (missing.Count > 0)
        {
            return $"取り込みに必要なツール（{string.Join("・", missing)}）が見つかりません。アプリを入れ直してください。ウイルス対策ソフトに消された場合は、先に許可してから入れ直してください。";
        }

        if (!_prepared)
        {
            if (hasBundled)
            {
                await CopyBundledIfNewerAsync(cancellationToken).ConfigureAwait(true);
            }

            CurrentVersion = await GetVersionAsync(ExecutablePath, cancellationToken).ConfigureAwait(true);
            _prepared = true;
        }

        return null;
    }

    /// <summary>yt-dlp を最新版に更新する（PrepareAsync の後に呼ぶ）。</summary>
    public async Task<YtDlpUpdateResult> UpdateAsync(CancellationToken cancellationToken)
    {
        string last = string.Empty;
        int exitCode = await _deps.Runner.RunAsync(
            new ProcessRequest(ExecutablePath, YtDlpCommand.Update()),
            line =>
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    last = line.Trim();
                }
            },
            cancellationToken).ConfigureAwait(true);

        // yt-dlp は更新に失敗すると 100 を返す（最新だった・更新できたときは 0）
        bool success = exitCode == 0;
        if (success)
        {
            CurrentVersion = await GetVersionAsync(ExecutablePath, cancellationToken).ConfigureAwait(true);
        }

        _logger.Info($"yt-dlp の更新: 終了コード {exitCode}、{last}");
        return new YtDlpUpdateResult(success, last);
    }

    /// <summary>ダウンロードする。出力は1行ずつ読んで onLine に渡す（裏のスレッドから呼ばれる）。</summary>
    public async Task<YtDlpDownloadResult> DownloadAsync(
        string url, DownloadFormat format, string folder, Action<YtDlpLine> onLine, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onLine);
        _deps.CreateDirectory(folder);
        string? saved = null;
        string? error = null;
        var tail = new Queue<string>();
        int exitCode = await _deps.Runner.RunAsync(
            new ProcessRequest(ExecutablePath, YtDlpCommand.Download(url, format, folder, _deps.Tools)),
            raw =>
            {
                YtDlpLine line = YtDlpOutput.Parse(raw);
                if (line is not YtDlpProgressLine)
                {
                    tail.Enqueue(raw);
                    if (tail.Count > OutputTailLines)
                    {
                        tail.Dequeue();
                    }
                }

                switch (line)
                {
                    case YtDlpFileLine file:
                        saved = file.Path;
                        break;
                    case YtDlpErrorLine err:
                        error = err.Message;
                        break;
                }

                onLine(line);
            },
            cancellationToken).ConfigureAwait(true);

        if (exitCode != 0)
        {
            _logger.Warn($"yt-dlp が失敗しました（終了コード {exitCode}）: {error}");
        }

        return new YtDlpDownloadResult(exitCode == 0, saved, error, tail.ToList());
    }

    /// <summary>中止したときに残った作りかけのファイルを消す。消せないものは残す。</summary>
    /// <returns>消したファイルの数</returns>
    public int CleanLeftovers(string folder, string videoId)
    {
        int count = 0;
        try
        {
            foreach (string path in _deps.EnumerateFiles(folder).ToList())
            {
                if (!DownloadRules.IsLeftover(Path.GetFileName(path), videoId))
                {
                    continue;
                }

                try
                {
                    _deps.DeleteFile(path);
                    count++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.Warn($"作りかけのファイルを消せませんでした: {Path.GetFileName(path)}", ex);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("保存先のフォルダを読めませんでした", ex);
        }

        return count;
    }

    /// <summary>版数を調べる。失敗したら null。</summary>
    private async Task<string?> GetVersionAsync(string exe, CancellationToken cancellationToken)
    {
        string? first = null;
        int exitCode = await _deps.Runner.RunAsync(
            new ProcessRequest(exe, YtDlpCommand.Version()),
            line =>
            {
                if (first is null && !string.IsNullOrWhiteSpace(line))
                {
                    first = line.Trim();
                }
            },
            cancellationToken).ConfigureAwait(true);
        return exitCode == 0 ? first : null;
    }

    /// <summary>同梱版を更新できる場所へ写す（写しがない、または同梱版のほうが新しいとき）。</summary>
    private async Task CopyBundledIfNewerAsync(CancellationToken cancellationToken)
    {
        YouTubeToolPaths tools = _deps.Tools;
        bool copy = !_deps.FileExists(tools.UpdatableYtDlp);
        if (!copy)
        {
            string? bundled = await GetVersionAsync(tools.BundledYtDlp, cancellationToken).ConfigureAwait(true);
            string? current = await GetVersionAsync(tools.UpdatableYtDlp, cancellationToken).ConfigureAwait(true);
            copy = YtDlpVersion.Compare(bundled, current) > 0;
        }

        if (!copy)
        {
            return;
        }

        try
        {
            _deps.CopyFile(tools.BundledYtDlp, tools.UpdatableYtDlp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 写せなくても同梱版（または前の写し）で動かせるので続ける
            _logger.Warn("yt-dlp を更新できる場所へ写せませんでした", ex);
        }
    }
}
