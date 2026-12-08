namespace MusicSoftware.Core.Editing;

/// <summary>
/// 元に戻す／やり直すの履歴（全モード共通）。操作を積み、保存した時点を覚えて変更の有無を判定する。
/// <list type="bullet">
/// <item>覚えておく数は既定で 200（いちばん古いものから捨てる）。</item>
/// <item>つまみのドラッグなど、同じ値への変更が <see cref="MergeWindow"/> 以内に続いたら1つにまとめる（<see cref="IMergeableEditCommand"/>）。</item>
/// <item><see cref="BeginGroup"/> から Dispose までに積んだ操作は1つの操作になる。</item>
/// <item>元に戻す・やり直しの最中（<see cref="IsApplying"/>）に積まれた操作は無視する（値の反映で setter から再び積まれるのを防ぐ）。</item>
/// </list>
/// </summary>
public sealed class UndoHistory
{
    /// <summary>覚えておく操作の数の既定値</summary>
    public const int DefaultLimit = 200;

    /// <summary>まとめる間隔の既定値</summary>
    public static readonly TimeSpan DefaultMergeWindow = TimeSpan.FromSeconds(1);

    private readonly List<IEditCommand> _undo = new();
    private readonly List<IEditCommand> _redo = new();
    private readonly TimeProvider _time;
    private IEditCommand? _savePoint;
    private bool _savePointLost;
    private DateTimeOffset? _lastRecordTime;
    private List<IEditCommand>? _group;
    private string _groupName = string.Empty;
    private int _groupDepth;

    /// <summary>作成する。</summary>
    /// <param name="limit">覚えておく操作の数（1以上）</param>
    /// <param name="time">時刻（テスト用。null なら実時間）</param>
    public UndoHistory(int limit = DefaultLimit, TimeProvider? time = null)
    {
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        Limit = limit;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>覚えておく操作の数</summary>
    public int Limit { get; }

    /// <summary>続けて行った変更を1つにまとめる間隔（0 ならまとめない）</summary>
    public TimeSpan MergeWindow { get; set; } = DefaultMergeWindow;

    /// <summary>元に戻せるか</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>やり直せるか</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>元に戻す操作の名前</summary>
    public string? UndoName => CanUndo ? _undo[^1].Name : null;

    /// <summary>やり直す操作の名前</summary>
    public string? RedoName => CanRedo ? _redo[^1].Name : null;

    /// <summary>元に戻せる操作の名前（新しい順。履歴一覧用）</summary>
    public IReadOnlyList<string> UndoNames => _undo.Select(c => c.Name).Reverse().ToArray();

    /// <summary>やり直せる操作の名前（次にやり直す順）</summary>
    public IReadOnlyList<string> RedoNames => _redo.Select(c => c.Name).Reverse().ToArray();

    /// <summary>保存した時点から変わっているか</summary>
    public bool IsDirty => _savePointLost || !ReferenceEquals(Top, _savePoint);

    /// <summary>元に戻す・やり直しの最中か（この間に積まれた操作は無視する）</summary>
    public bool IsApplying { get; private set; }

    /// <summary>操作をまとめている最中か</summary>
    public bool IsGrouping => _groupDepth > 0;

    private IEditCommand? Top => CanUndo ? _undo[^1] : null;

    /// <summary>状態が変わった（データも変わっている）</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// 元に戻す・やり直しで値が戻った（<see cref="Changed"/> の後に呼ばれる）。
    /// 画面の表示を値に合わせ直すのに使う。
    /// </summary>
    public event EventHandler? Applied;

    /// <summary>操作を実行して積む。</summary>
    public void Execute(IEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Execute();
        Record(command);
    }

    /// <summary>実行済みの操作を積む（ドラッグなどで画面上は既に変わっている場合）。</summary>
    /// <returns>積んだ（またはまとめた）なら true。元に戻す最中で無視したなら false。</returns>
    public bool Record(IEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (IsApplying)
        {
            return false;
        }

        if (_group is not null)
        {
            _group.Add(command);
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        DateTimeOffset now = _time.GetUtcNow();
        if (TryMergeIntoTop(command, now))
        {
            _lastRecordTime = now;
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        Push(command);
        _lastRecordTime = now;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// 値の変更を積む（setter から呼ぶ用）。変更前と変更後が同じなら何もしない。
    /// 値の反映（apply）は呼び出し側で済ませておく。
    /// </summary>
    /// <returns>積んだ（またはまとめた）なら true</returns>
    public bool RecordChange<T>(string name, T before, T after, Action<T> apply, object? mergeKey = null)
    {
        if (EqualityComparer<T>.Default.Equals(before, after))
        {
            return false;
        }

        return Record(new ValueChangeCommand<T>(name, apply, before, after, mergeKey));
    }

    /// <summary>次に積む操作を、前の操作とまとめないようにする（マウスを離したときなど）。</summary>
    public void BreakMerge() => _lastRecordTime = null;

    /// <summary>
    /// 操作をまとめ始める。戻り値を Dispose するまでに積んだ操作が、<paramref name="name"/> という1つの操作になる。
    /// 入れ子にした場合は、いちばん外側の名前でまとめる。何も積まなければ履歴は変わらない。
    /// </summary>
    public IDisposable BeginGroup(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_groupDepth == 0)
        {
            _group = new List<IEditCommand>();
            _groupName = name;
        }

        _groupDepth++;
        return new GroupScope(this);
    }

    /// <summary>元に戻す。</summary>
    /// <returns>戻したなら true。戻すものがない・まとめている最中なら false。</returns>
    public bool Undo()
    {
        if (!CanUndo || IsGrouping)
        {
            return false;
        }

        IEditCommand command = _undo[^1];
        Apply(command.Undo);
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(command);
        _lastRecordTime = null;
        Changed?.Invoke(this, EventArgs.Empty);
        Applied?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>やり直す。</summary>
    /// <returns>やり直したなら true。やり直すものがない・まとめている最中なら false。</returns>
    public bool Redo()
    {
        if (!CanRedo || IsGrouping)
        {
            return false;
        }

        IEditCommand command = _redo[^1];
        Apply(command.Execute);
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(command);
        _lastRecordTime = null;
        Changed?.Invoke(this, EventArgs.Empty);
        Applied?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>指定した数だけ元に戻す（履歴一覧で選んだ所まで戻る）。</summary>
    /// <returns>実際に戻した数</returns>
    public int Undo(int count)
    {
        int done = 0;
        while (done < count && Undo())
        {
            done++;
        }

        return done;
    }

    /// <summary>指定した数だけやり直す。</summary>
    /// <returns>実際にやり直した数</returns>
    public int Redo(int count)
    {
        int done = 0;
        while (done < count && Redo())
        {
            done++;
        }

        return done;
    }

    /// <summary>今の状態を「保存した時点」にする。</summary>
    public void MarkSaved()
    {
        _savePoint = Top;
        _savePointLost = false;
        _lastRecordTime = null;
    }

    /// <summary>すべて消す（新規・読み込み時）。保存した時点もリセットする。</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _savePoint = null;
        _savePointLost = false;
        _lastRecordTime = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private bool TryMergeIntoTop(IEditCommand command, DateTimeOffset now)
    {
        // 保存・元に戻す・やり直し・グループの終わりでは _lastRecordTime を消して区切る。
        // これにより、保存した時点の操作にまとめて保存後の変更が「変更なし」に見えることもない
        return _lastRecordTime is { } last
            && now - last <= MergeWindow
            && Top is IMergeableEditCommand top
            && top.TryMerge(command);
    }

    private void Push(IEditCommand command)
    {
        _undo.Add(command);
        _redo.Clear();
        if (_undo.Count > Limit)
        {
            // いちばん古い操作を捨てる。捨てた後の「いちばん下」の状態は、捨てた操作の直後の状態になる
            if (_savePoint is null)
            {
                // 保存した時点（何も積んでいない状態）には戻れなくなる
                _savePointLost = true;
            }
            else if (ReferenceEquals(_undo[0], _savePoint))
            {
                _savePoint = null;
            }

            _undo.RemoveAt(0);
        }
    }

    private void Apply(Action action)
    {
        IsApplying = true;
        try
        {
            action();
        }
        finally
        {
            IsApplying = false;
        }
    }

    private void EndGroup()
    {
        _groupDepth--;
        if (_groupDepth > 0)
        {
            return;
        }

        List<IEditCommand> commands = _group!;
        _group = null;
        if (commands.Count > 0)
        {
            Push(new CompositeEditCommand(_groupName, commands));
            _lastRecordTime = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class GroupScope(UndoHistory owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner.EndGroup();
        }
    }
}
