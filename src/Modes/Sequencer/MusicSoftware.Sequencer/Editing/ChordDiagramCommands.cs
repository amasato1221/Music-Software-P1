using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Editing;

/// <summary>コードダイアグラムを挿入する操作。</summary>
public sealed class AddChordDiagramCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly ChordDiagramMark _mark;

    /// <summary>作成する。</summary>
    public AddChordDiagramCommand(SequencerTrack track, ChordDiagramMark mark)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _mark = mark ?? throw new ArgumentNullException(nameof(mark));
    }

    /// <inheritdoc />
    public string Name => "コードダイアグラムの挿入";

    /// <inheritdoc />
    public void Execute() => _track.Notation.ChordDiagrams.Add(_mark);

    /// <inheritdoc />
    public void Undo() => _track.Notation.ChordDiagrams.Remove(_mark);
}

/// <summary>コードダイアグラムを削除する操作。</summary>
public sealed class RemoveChordDiagramCommand : IEditCommand
{
    private readonly SequencerTrack _track;
    private readonly ChordDiagramMark _mark;

    /// <summary>作成する。</summary>
    public RemoveChordDiagramCommand(SequencerTrack track, ChordDiagramMark mark)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _mark = mark ?? throw new ArgumentNullException(nameof(mark));
    }

    /// <inheritdoc />
    public string Name => "コードダイアグラムの削除";

    /// <inheritdoc />
    public void Execute() => _track.Notation.ChordDiagrams.Remove(_mark);

    /// <inheritdoc />
    public void Undo() => _track.Notation.ChordDiagrams.Add(_mark);
}
