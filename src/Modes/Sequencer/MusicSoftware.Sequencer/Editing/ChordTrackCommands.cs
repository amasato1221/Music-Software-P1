using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Editing;

/// <summary>コードトラックを丸ごと置き換える操作。</summary>
public sealed class SetChordTrackCommand : IEditCommand
{
    private readonly SequencerProject _project;
    private readonly List<ChordRegion> _before;
    private readonly List<ChordRegion> _after;

    /// <summary>作成する。after は複製して持つ。</summary>
    public SetChordTrackCommand(SequencerProject project, IEnumerable<ChordRegion> after, string name)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
        ArgumentNullException.ThrowIfNull(after);
        _before = project.ChordTrack.Select(r => r.Clone()).ToList();
        _after = after.Select(r => r.Clone()).ToList();
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public void Execute() => _project.ChordTrack = _after.Select(r => r.Clone()).ToList();

    /// <inheritdoc />
    public void Undo() => _project.ChordTrack = _before.Select(r => r.Clone()).ToList();
}

/// <summary>トラックの自動伴奏の設定を変える操作。</summary>
public sealed class SetAccompanimentCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly AccompanimentSettings? _before;
    private readonly AccompanimentSettings? _after;

    /// <summary>作成する。after は複製して持つ。</summary>
    public SetAccompanimentCommand(SequencerTrack track, AccompanimentSettings? after)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _before = track.Accompaniment?.Clone();
        _after = after?.Clone();
    }

    /// <inheritdoc />
    public string Name => "伴奏の設定";

    /// <inheritdoc />
    public void Execute() => _track.Accompaniment = _after?.Clone();

    /// <inheritdoc />
    public void Undo() => _track.Accompaniment = _before?.Clone();
}

/// <summary>いくつかの操作を1つにまとめる（元に戻すときは逆の順で戻す）。</summary>
public sealed class CompositeCommand : IEditCommand
{
    private readonly IEditCommand[] _commands;

    /// <summary>作成する。</summary>
    public CompositeCommand(string name, IEnumerable<IEditCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        Name = name;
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
