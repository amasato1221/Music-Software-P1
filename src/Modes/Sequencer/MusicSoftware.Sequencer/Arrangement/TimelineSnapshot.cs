using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Arrangement;

/// <summary>
/// 曲の時間に沿った中身の控え（小節の編集を元に戻すため。Issue #163）。
/// ノート・音声クリップ・マーカーは、ほかの操作の履歴が同じものを指しているので、もの自体を残して値だけを戻す。
/// </summary>
public sealed class TimelineSnapshot
{
    private readonly (double Tempo, int Numerator, int Denominator, TempoChange[] Tempos, MeterChange[] Meters) _time;
    private readonly (long Start, long End, bool Enabled) _loop;
    private readonly ChordRegion[] _chords;
    private readonly (SongMarker Marker, long Tick, string Name)[] _markers;
    private readonly TrackState[] _tracks;

    private TimelineSnapshot(SequencerProject project)
    {
        _time = (project.Tempo, project.Numerator, project.Denominator, project.TempoChanges.Select(t => t.Clone()).ToArray(), project.MeterChanges.Select(m => m.Clone()).ToArray());
        _loop = (project.Loop.StartTick, project.Loop.EndTick, project.Loop.Enabled);
        _chords = project.ChordTrack.Select(c => c.Clone()).ToArray();
        _markers = project.Markers.Select(m => (m, m.Tick, m.Name)).ToArray();
        _tracks = project.Tracks.Select(t => new TrackState(
            t,
            t.Notes.Select(n => (n, n.Clone())).ToArray(),
            t.Clips.Select(c => (c, c.State)).ToArray(),
            t.Automation.Select(l => (l, l.Points.ToArray())).ToArray())).ToArray();
    }

    /// <summary>今の曲の控えを取る。</summary>
    public static TimelineSnapshot Capture(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new TimelineSnapshot(project);
    }

    /// <summary>控えを取ったときの中身に戻す（トラックの並び・数は変えない。控えにないトラックはそのまま）。</summary>
    public void Restore(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        (project.Tempo, project.Numerator, project.Denominator, TempoChange[] tempos, MeterChange[] meters) = _time;
        project.TempoChanges = tempos.Select(t => t.Clone()).ToList();
        project.MeterChanges = meters.Select(m => m.Clone()).ToList();
        (project.Loop.StartTick, project.Loop.EndTick, project.Loop.Enabled) = _loop;
        project.ChordTrack = _chords.Select(c => c.Clone()).ToList();
        project.Markers = _markers.Select(m =>
        {
            (m.Marker.Tick, m.Marker.Name) = (m.Tick, m.Name);
            return m.Marker;
        }).ToList();
        foreach (TrackState state in _tracks)
        {
            state.Track.Notes = state.Notes.Select(n =>
            {
                n.Note.CopyFrom(n.Values);
                return n.Note;
            }).ToList();
            state.Track.Clips = state.Clips.Select(c =>
            {
                c.Clip.State = c.State;
                return c.Clip;
            }).ToList();
            foreach ((AutomationLane lane, AutomationPoint[] points) in state.Lanes)
            {
                lane.Points = points.ToList();
            }
        }
    }

    private sealed record TrackState(
        SequencerTrack Track,
        (NoteEvent Note, NoteEvent Values)[] Notes,
        (AudioClipRegion Clip, AudioClipState State)[] Clips,
        (AutomationLane Lane, AutomationPoint[] Points)[] Lanes);
}
