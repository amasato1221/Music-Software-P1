namespace MusicSoftware.Sequencer.Editing;

/// <summary>元に戻せる操作。</summary>
public interface IEditCommand
{
    /// <summary>操作の名前（「ノートの追加」など）</summary>
    string Name { get; }

    /// <summary>実行する（やり直しでも呼ばれる）。</summary>
    void Execute();

    /// <summary>元に戻す。</summary>
    void Undo();
}

/// <summary>操作を積んで、元に戻す／やり直すを行う。保存した時点を覚えて変更の有無を判定する。</summary>
public sealed class UndoRedoStack
{
    /// <summary>覚えておく操作の数の既定値</summary>
    public const int DefaultLimit = 200;

    private readonly List<IEditCommand> _undo = new();
    private readonly List<IEditCommand> _redo = new();
    private IEditCommand? _savePoint;
    private bool _savePointLost;

    /// <summary>作成する。</summary>
    public UndoRedoStack(int limit = DefaultLimit)
    {
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        Limit = limit;
    }

    /// <summary>覚えておく操作の数</summary>
    public int Limit { get; }

    /// <summary>元に戻せるか</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>やり直せるか</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>元に戻す操作の名前</summary>
    public string? UndoName => CanUndo ? _undo[^1].Name : null;

    /// <summary>やり直す操作の名前</summary>
    public string? RedoName => CanRedo ? _redo[^1].Name : null;

    /// <summary>保存した時点から変わっているか</summary>
    public bool IsDirty => _savePointLost || !ReferenceEquals(Top, _savePoint);

    private IEditCommand? Top => CanUndo ? _undo[^1] : null;

    /// <summary>状態が変わった（データも変わっている）</summary>
    public event EventHandler? Changed;

    /// <summary>操作を実行して積む。</summary>
    public void Execute(IEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Execute();
        Record(command);
    }

    /// <summary>実行済みの操作を積む（ドラッグなどで画面上は既に変わっている場合）。</summary>
    public void Record(IEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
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

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>元に戻す。</summary>
    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        IEditCommand command = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        command.Undo();
        _redo.Add(command);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>やり直す。</summary>
    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        IEditCommand command = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        command.Execute();
        _undo.Add(command);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>今の状態を「保存した時点」にする。</summary>
    public void MarkSaved()
    {
        _savePoint = Top;
        _savePointLost = false;
    }

    /// <summary>すべて消す（新規・読み込み時）。保存した時点もリセットする。</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _savePoint = null;
        _savePointLost = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
