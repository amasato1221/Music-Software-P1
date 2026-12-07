namespace MusicSoftware.Core.Update;

/// <summary>
/// 自動更新の流れを管理する。
/// 1. 新しいバージョンを確認 → 2. 裏で自動ダウンロード → 3. 「再起動して更新」で今すぐ適用、または終了時に自動で適用。
/// </summary>
public sealed class UpdateCoordinator
{
    private readonly IUpdateClient _client;
    private readonly SemaphoreSlim _running = new(1, 1);

    /// <summary>作成する。</summary>
    public UpdateCoordinator(IUpdateClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>状態や進み具合が変わったときに発生する（呼び出し元のスレッドとは限らない）。</summary>
    public event EventHandler? StateChanged;

    /// <summary>現在の状態</summary>
    public UpdateState State { get; private set; } = UpdateState.Idle;

    /// <summary>見つかった新しいバージョン</summary>
    public UpdateCheckResult? Available { get; private set; }

    /// <summary>ダウンロードの進み具合（0～100）</summary>
    public int Progress { get; private set; }

    /// <summary>失敗時のエラーメッセージ</summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>現在のバージョン</summary>
    public string? CurrentVersion => _client.CurrentVersion;

    /// <summary>画面に表示する状態の説明</summary>
    public string StatusText => State switch
    {
        UpdateState.Idle => string.Empty,
        UpdateState.Disabled => string.Empty,
        UpdateState.NotInstalled => "開発版のため自動更新は無効です",
        UpdateState.Checking => "更新を確認しています…",
        UpdateState.UpToDate => "最新版を使用しています",
        UpdateState.Downloading => $"バージョン {Available?.Version} をダウンロード中… {Progress}%",
        UpdateState.ReadyToApply => $"バージョン {Available?.Version} の準備ができました（終了時にも自動で更新されます）",
        UpdateState.Applying => "更新を適用して再起動しています…",
        UpdateState.Cancelled => "更新の確認を中断しました",
        _ => $"更新の確認に失敗しました: {ErrorMessage}",
    };

    /// <summary>
    /// 更新を確認し、新しい版があればダウンロードする。
    /// </summary>
    /// <param name="manual">ユーザーが手動で確認した場合 true（自動確認OFFでも確認する）</param>
    /// <param name="autoUpdateEnabled">設定の「自動で更新を確認する」</param>
    /// <param name="cancellationToken">中断用</param>
    /// <returns>処理後の状態</returns>
    public async Task<UpdateState> CheckAndDownloadAsync(bool manual, bool autoUpdateEnabled, CancellationToken cancellationToken = default)
    {
        if (!manual && !autoUpdateEnabled)
        {
            SetState(UpdateState.Disabled);
            return State;
        }

        if (!_client.IsInstalled)
        {
            SetState(UpdateState.NotInstalled);
            return State;
        }

        // ダウンロード済み・適用中なら確認し直さない。確認が重なった場合も後から来た方は何もしない
        if (State is UpdateState.ReadyToApply or UpdateState.Applying || !await _running.WaitAsync(0, CancellationToken.None).ConfigureAwait(false))
        {
            return State;
        }

        try
        {
            SetState(UpdateState.Checking);
            Available = await _client.CheckForUpdateAsync(cancellationToken).ConfigureAwait(false);
            if (Available is null)
            {
                SetState(UpdateState.UpToDate);
                return State;
            }

            Progress = 0;
            SetState(UpdateState.Downloading);
            await _client.DownloadAsync(
                p =>
                {
                    Progress = Math.Clamp(p, 0, 100);
                    StateChanged?.Invoke(this, EventArgs.Empty);
                },
                cancellationToken).ConfigureAwait(false);

            SetState(UpdateState.ReadyToApply);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetState(UpdateState.Cancelled);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            SetState(UpdateState.Failed);
        }
        finally
        {
            _running.Release();
        }

        return State;
    }

    /// <summary>ダウンロード済みの更新を今すぐ適用して再起動する。</summary>
    /// <returns>適用を開始した場合 true</returns>
    public bool ApplyNow()
    {
        if (State != UpdateState.ReadyToApply)
        {
            return false;
        }

        SetState(UpdateState.Applying);
        _client.ApplyAndRestart();
        return true;
    }

    /// <summary>アプリ終了時に呼ぶ。ダウンロード済みの更新があれば終了後に適用する。</summary>
    /// <returns>適用を予約した場合 true</returns>
    public bool OnAppExit()
    {
        if (State != UpdateState.ReadyToApply)
        {
            return false;
        }

        _client.ApplyOnExit();
        return true;
    }

    private void SetState(UpdateState state)
    {
        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
