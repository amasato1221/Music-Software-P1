namespace MusicSoftware.Core.ViewModels;

/// <summary>閉じる要求を受けたときにメイン画面がすること。</summary>
public enum CloseRequestAction
{
    /// <summary>確認済みなので、そのまま閉じる。</summary>
    Allow,

    /// <summary>閉じるのを止め、各モードに確認を始める。</summary>
    CancelAndCheck,

    /// <summary>確認中に重ねて要求されたので、閉じるのを止めるだけにする（確認は始めない）。</summary>
    CancelOnly,
}

/// <summary>
/// メイン画面を閉じるときの状態を管理する（Sentry MUSIC-SOFTWARE-P1-1 の対策）。
/// <para>
/// WPF では Closing の処理中に Close() を呼ぶと InvalidOperationException になる。
/// 各モードの確認がすぐ終わる（同期的に完了する）と、確認後の Close() が Closing の中で呼ばれてしまうため、
/// 確認後の Close() は Closing が終わってから呼び直す。その時点でウィンドウがすでに閉じていれば呼ばない。
/// </para>
/// </summary>
public sealed class WindowCloseGuard
{
    private bool _checking;
    private bool _confirmed;
    private bool _closed;

    /// <summary>各モードの確認が済み、閉じてよいことが決まったか。</summary>
    public bool IsConfirmed => _confirmed;

    /// <summary>確認後に Close() を呼び直すべきか。確認済み かつ まだ閉じていないときだけ真。</summary>
    public bool ShouldInvokeClose => _confirmed && !_closed;

    /// <summary>閉じる要求（Closing）を受けたときに、どうするかを決める。</summary>
    public CloseRequestAction OnCloseRequested()
    {
        if (_confirmed)
        {
            return CloseRequestAction.Allow;
        }

        if (_checking)
        {
            return CloseRequestAction.CancelOnly;
        }

        _checking = true;
        return CloseRequestAction.CancelAndCheck;
    }

    /// <summary>各モードの確認が終わったときに呼ぶ。閉じてよければ真を返す。</summary>
    /// <param name="canClose">すべてのモードが閉じてよいと答えたか</param>
    public bool CompleteCheck(bool canClose)
    {
        _checking = false;
        if (canClose)
        {
            _confirmed = true;
        }

        return canClose;
    }

    /// <summary>ウィンドウが実際に閉じた（Closed）ときに呼ぶ。</summary>
    public void MarkClosed() => _closed = true;
}
