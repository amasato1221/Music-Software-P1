using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Editing;

/// <summary>トラック（チャンネルラックの行）の順番を入れ替える操作。</summary>
public sealed class MoveTrackCommand : IEditCommand
{
    private readonly SequencerProject _project;
    private readonly SequencerTrack _track;
    private readonly int _to;
    private int _from;

    /// <summary>作成する。</summary>
    /// <param name="project">プロジェクト</param>
    /// <param name="track">動かすトラック</param>
    /// <param name="to">移動先の位置（範囲外は端に丸める）</param>
    public MoveTrackCommand(SequencerProject project, SequencerTrack track, int to)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _to = Math.Clamp(to, 0, Math.Max(0, project.Tracks.Count - 1));
    }

    /// <inheritdoc />
    public string Name => "トラックの並べ替え";

    /// <inheritdoc />
    public void Execute()
    {
        _from = _project.Tracks.IndexOf(_track);
        Move(_from, _to);
    }

    /// <inheritdoc />
    public void Undo() => Move(_project.Tracks.IndexOf(_track), _from);

    private void Move(int from, int to)
    {
        if (from < 0 || from == to)
        {
            return;
        }

        _project.Tracks.RemoveAt(from);
        _project.Tracks.Insert(to, _track);
    }
}
