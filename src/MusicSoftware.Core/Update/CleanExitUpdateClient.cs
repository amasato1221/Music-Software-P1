namespace MusicSoftware.Core.Update;

/// <summary>
/// 更新して再起動するときに「実行中の印」を先に消す包み（Issue #105）。
/// 更新の再起動はアプリの終了処理を通らずにプロセスを終えるため、消さないと次の起動で異常終了と取り違える。
/// 再起動に失敗したら（例外）、印を書き直してから例外をそのまま伝える。それ以外の操作はそのまま中へ渡す。
/// </summary>
public sealed class CleanExitUpdateClient : IUpdateClient
{
    private readonly IUpdateClient _inner;
    private readonly Action _beforeRestart;
    private readonly Action _restartFailed;

    /// <summary>作成する。</summary>
    /// <param name="inner">本物の更新の仕組み</param>
    /// <param name="beforeRestart">再起動の直前にすること（印を消す）</param>
    /// <param name="restartFailed">再起動に失敗したときにすること（印を書き直す）</param>
    public CleanExitUpdateClient(IUpdateClient inner, Action beforeRestart, Action restartFailed)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(beforeRestart);
        ArgumentNullException.ThrowIfNull(restartFailed);
        _inner = inner;
        _beforeRestart = beforeRestart;
        _restartFailed = restartFailed;
    }

    /// <inheritdoc />
    public bool IsInstalled => _inner.IsInstalled;

    /// <inheritdoc />
    public string? CurrentVersion => _inner.CurrentVersion;

    /// <inheritdoc />
    public Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken) => _inner.CheckForUpdateAsync(cancellationToken);

    /// <inheritdoc />
    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) => _inner.DownloadAsync(progress, cancellationToken);

    /// <inheritdoc />
    public void ApplyAndRestart()
    {
        _beforeRestart();
        try
        {
            _inner.ApplyAndRestart();
        }
        catch
        {
            _restartFailed();
            throw;
        }
    }

    /// <inheritdoc />
    public void ApplyOnExit(bool restart) => _inner.ApplyOnExit(restart);
}
