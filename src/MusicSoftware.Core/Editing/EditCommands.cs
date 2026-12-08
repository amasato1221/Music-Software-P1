namespace MusicSoftware.Core.Editing;

/// <summary>
/// 1つの値の変更（テンポ、音量、つまみなど）。<see cref="MergeKey"/> が同じ変更は続けて行うと1つにまとまる。
/// </summary>
/// <typeparam name="T">値の型</typeparam>
public sealed class ValueChangeCommand<T> : IMergeableEditCommand
{
    private readonly Action<T> _apply;

    /// <summary>作成する。</summary>
    /// <param name="name">操作の名前</param>
    /// <param name="apply">値を反映する処理（元に戻す・やり直しで呼ばれる）</param>
    /// <param name="before">変更前の値</param>
    /// <param name="after">変更後の値</param>
    /// <param name="mergeKey">まとめる単位（null ならまとめない）。「どの対象のどの値か」が分かるものを渡す。</param>
    public ValueChangeCommand(string name, Action<T> apply, T before, T after, object? mergeKey = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        Before = before;
        After = after;
        MergeKey = mergeKey;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <summary>変更前の値</summary>
    public T Before { get; }

    /// <summary>変更後の値（まとめると後の操作の値になる）</summary>
    public T After { get; private set; }

    /// <summary>まとめる単位</summary>
    public object? MergeKey { get; }

    /// <inheritdoc />
    public void Execute() => _apply(After);

    /// <inheritdoc />
    public void Undo() => _apply(Before);

    /// <inheritdoc />
    public bool TryMerge(IEditCommand next)
    {
        if (MergeKey is not null && next is ValueChangeCommand<T> other && Equals(MergeKey, other.MergeKey))
        {
            After = other.After;
            return true;
        }

        return false;
    }
}

/// <summary>実行と元に戻す処理を関数で渡す操作。</summary>
public sealed class DelegateEditCommand : IEditCommand
{
    private readonly Action _execute;
    private readonly Action _undo;

    /// <summary>作成する。</summary>
    public DelegateEditCommand(string name, Action execute, Action undo)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _undo = undo ?? throw new ArgumentNullException(nameof(undo));
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public void Execute() => _execute();

    /// <inheritdoc />
    public void Undo() => _undo();
}

/// <summary>複数の操作を1つにまとめたもの。実行は順に、元に戻すは逆順に行う。</summary>
public sealed class CompositeEditCommand : IEditCommand
{
    private readonly IEditCommand[] _commands;

    /// <summary>作成する。</summary>
    public CompositeEditCommand(string name, IEnumerable<IEditCommand> commands)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        ArgumentNullException.ThrowIfNull(commands);
        _commands = commands.ToArray();
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <summary>まとめた操作</summary>
    public IReadOnlyList<IEditCommand> Commands => _commands;

    /// <inheritdoc />
    public void Execute()
    {
        foreach (IEditCommand command in _commands)
        {
            command.Execute();
        }
    }

    /// <inheritdoc />
    public void Undo()
    {
        for (int i = _commands.Length - 1; i >= 0; i--)
        {
            _commands[i].Undo();
        }
    }
}
