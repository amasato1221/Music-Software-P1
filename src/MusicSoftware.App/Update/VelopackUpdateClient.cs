using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Update;
using Velopack;
using Velopack.Sources;

namespace MusicSoftware.App.Update;

/// <summary>
/// Velopack と GitHub Releases を使った IUpdateClient の実装。
/// リポジトリは公開（public）のため、トークンは使わない。
/// </summary>
public sealed class VelopackUpdateClient : IUpdateClient
{
    /// <summary>更新を取りに行くリポジトリ</summary>
    public const string RepositoryUrl = "https://github.com/amasato1221/Music-Software-P1";

    private readonly UpdateManager _manager;
    private readonly IAppLogger _logger;
    private UpdateInfo? _info;

    /// <summary>作成する。</summary>
    public VelopackUpdateClient(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _manager = new UpdateManager(new GithubSource(RepositoryUrl, null, false));
    }

    /// <inheritdoc />
    public bool IsInstalled => _manager.IsInstalled;

    /// <inheritdoc />
    public string? CurrentVersion => _manager.CurrentVersion?.ToString();

    /// <inheritdoc />
    public async Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _info = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        if (_info is null)
        {
            _logger.Info($"更新の確認：最新版です（{CurrentVersion}）");
            return null;
        }

        VelopackAsset target = _info.TargetFullRelease;
        _logger.Info($"更新の確認：新しいバージョン {target.Version} があります");
        return new UpdateCheckResult(target.Version.ToString(), target.NotesMarkdown);
    }

    /// <inheritdoc />
    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken)
    {
        UpdateInfo info = _info ?? throw new InvalidOperationException("先に更新を確認してください。");
        return _manager.DownloadUpdatesAsync(info, progress, cancellationToken);
    }

    /// <inheritdoc />
    public void ApplyAndRestart()
    {
        UpdateInfo info = _info ?? throw new InvalidOperationException("ダウンロード済みの更新がありません。");
        _logger.Info($"更新を適用して再起動します（{info.TargetFullRelease.Version}）");
        _manager.ApplyUpdatesAndRestart(info.TargetFullRelease);
    }

    /// <inheritdoc />
    public void ApplyOnExit()
    {
        UpdateInfo info = _info ?? throw new InvalidOperationException("ダウンロード済みの更新がありません。");
        _logger.Info($"終了後に更新を適用します（{info.TargetFullRelease.Version}）");
        _manager.WaitExitThenApplyUpdates(info.TargetFullRelease, silent: true, restart: false);
    }
}
