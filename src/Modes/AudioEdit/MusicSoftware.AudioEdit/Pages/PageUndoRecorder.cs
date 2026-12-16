using MusicSoftware.Core.Editing;

namespace MusicSoftware.AudioEdit.Pages;

/// <summary>
/// ページの操作を履歴に積む手伝い。操作の前後の状態の写しを比べ、変わっていれば「前の写しに戻す」操作として積む。
/// <list type="bullet">
/// <item>ドラッグの間（<see cref="BeginGesture"/>～<see cref="EndGesture"/>）は積まず、離したときに1手として積む。</item>
/// <item>まとめて変える処理（全部補正など）は <see cref="Suspend"/> の間は積まず、終わってから1手として積む。</item>
/// </list>
/// </summary>
/// <typeparam name="TState">状態の写し（同じ内容なら Equals が true になること）</typeparam>
internal sealed class PageUndoRecorder<TState>
{
    private readonly Func<TState> _capture;
    private readonly Action<TState> _restore;
    private TState _committed;
    private int _gestureDepth;
    private int _suspendDepth;

    /// <summary>作成する。</summary>
    /// <param name="capture">今の状態の写しを取る</param>
    /// <param name="restore">写しの状態に戻す</param>
    public PageUndoRecorder(Func<TState> capture, Action<TState> restore)
    {
        _capture = capture ?? throw new ArgumentNullException(nameof(capture));
        _restore = restore ?? throw new ArgumentNullException(nameof(restore));
        _committed = capture();
    }

    /// <summary>積む先の履歴（null なら積まない）</summary>
    public UndoHistory? History { get; set; }

    /// <summary>最後に積んだ（または基準にした）状態</summary>
    public TState Committed => _committed;

    /// <summary>今の状態を基準にする（積まない。音を読み込んだ・解析が終わったときに呼ぶ）。</summary>
    public void Reset() => _committed = _capture();

    /// <summary>
    /// 基準の状態から変わっていれば1手として積む。ドラッグ中・まとめ中・元に戻す最中は積まない。
    /// </summary>
    /// <param name="name">操作の名前（編集メニューと履歴一覧に出る）</param>
    /// <param name="mergeKey">続けて同じ値を変えたときに1手にまとめる単位（null ならまとめない）</param>
    /// <returns>積んだ（またはまとめた）なら true</returns>
    public bool Record(string name, object? mergeKey = null)
    {
        if (_gestureDepth > 0 || _suspendDepth > 0 || History is { IsApplying: true })
        {
            return false;
        }

        TState after = _capture();
        bool recorded = History?.RecordChange(name, _committed, after, Apply, mergeKey) ?? false;
        _committed = after;
        return recorded;
    }

    /// <summary>ドラッグを始める（離すまで積まない）。</summary>
    public void BeginGesture() => _gestureDepth++;

    /// <summary>ドラッグを終え、変わっていれば1手として積む（次の操作とはまとめない）。</summary>
    /// <returns>積んだなら true</returns>
    public bool EndGesture(string name)
    {
        if (_gestureDepth == 0)
        {
            return false;
        }

        _gestureDepth--;
        if (_gestureDepth > 0)
        {
            return false;
        }

        History?.BreakMerge();
        bool recorded = Record(name);
        History?.BreakMerge();
        return recorded;
    }

    /// <summary>戻り値を Dispose するまで積まない（そのあと呼ぶ側で <see cref="Record"/> する）。</summary>
    public IDisposable Suspend()
    {
        _suspendDepth++;
        return new SuspendScope(this);
    }

    private void Apply(TState state)
    {
        _restore(state);
        _committed = state;
    }

    private sealed class SuspendScope(PageUndoRecorder<TState> owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                owner._suspendDepth--;
            }
        }
    }
}
