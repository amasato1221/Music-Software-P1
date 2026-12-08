using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Editing;

/// <summary>ノートを追加する操作。</summary>
public sealed class AddNotesCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly NoteEvent[] _notes;

    /// <summary>作成する。</summary>
    public AddNotesCommand(SequencerTrack track, IEnumerable<NoteEvent> notes, string name = "ノートの追加")
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _notes = notes.ToArray();
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <summary>追加するノート</summary>
    public IReadOnlyList<NoteEvent> Notes => _notes;

    /// <inheritdoc />
    public void Execute() => _track.Notes.AddRange(_notes);

    /// <inheritdoc />
    public void Undo()
    {
        foreach (NoteEvent note in _notes)
        {
            _track.Notes.Remove(note);
        }
    }
}

/// <summary>ノートを削除する操作。</summary>
public sealed class RemoveNotesCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly NoteEvent[] _notes;

    /// <summary>作成する。</summary>
    public RemoveNotesCommand(SequencerTrack track, IEnumerable<NoteEvent> notes, string name = "ノートの削除")
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _notes = notes.ToArray();
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public void Execute()
    {
        foreach (NoteEvent note in _notes)
        {
            _track.Notes.Remove(note);
        }
    }

    /// <inheritdoc />
    public void Undo() => _track.Notes.AddRange(_notes);
}

/// <summary>ノートの値（位置・長さ・高さ・強さ）を変える操作。</summary>
public sealed class ChangeNotesCommand : IEditCommand
{
    private readonly (NoteEvent Target, NoteEvent Before, NoteEvent After)[] _changes;

    /// <summary>作成する。Before と After は値の写し（Target とは別のインスタンス）を渡す。</summary>
    public ChangeNotesCommand(IEnumerable<(NoteEvent Target, NoteEvent Before, NoteEvent After)> changes, string name)
    {
        _changes = changes.ToArray();
        Name = name;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <summary>変更の件数</summary>
    public int Count => _changes.Length;

    /// <inheritdoc />
    public void Execute()
    {
        foreach (var c in _changes)
        {
            c.Target.CopyFrom(c.After);
        }
    }

    /// <inheritdoc />
    public void Undo()
    {
        foreach (var c in _changes)
        {
            c.Target.CopyFrom(c.Before);
        }
    }
}

/// <summary>トラックを追加する操作。</summary>
public sealed class AddTrackCommand : IEditCommand
{
    private readonly SequencerProject _project;
    private readonly SequencerTrack _track;
    private readonly int _index;

    /// <summary>作成する。</summary>
    public AddTrackCommand(SequencerProject project, SequencerTrack track, int index)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _index = Math.Clamp(index, 0, project.Tracks.Count);
    }

    /// <inheritdoc />
    public string Name => "トラックの追加";

    /// <inheritdoc />
    public void Execute() => _project.Tracks.Insert(_index, _track);

    /// <inheritdoc />
    public void Undo() => _project.Tracks.Remove(_track);
}

/// <summary>トラックを削除する操作。</summary>
public sealed class RemoveTrackCommand : IEditCommand
{
    private readonly SequencerProject _project;
    private readonly SequencerTrack _track;
    private int _index;

    /// <summary>作成する。</summary>
    public RemoveTrackCommand(SequencerProject project, SequencerTrack track)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
        _track = track ?? throw new ArgumentNullException(nameof(track));
    }

    /// <inheritdoc />
    public string Name => "トラックの削除";

    /// <inheritdoc />
    public void Execute()
    {
        _index = _project.Tracks.IndexOf(_track);
        _project.Tracks.Remove(_track);
    }

    /// <inheritdoc />
    public void Undo() => _project.Tracks.Insert(Math.Max(0, _index), _track);
}
