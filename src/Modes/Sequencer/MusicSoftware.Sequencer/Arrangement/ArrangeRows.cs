using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Arrangement;

/// <summary>アレンジ画面の 1 行（トラック 1 つ）。</summary>
/// <param name="TrackIndex">トラックの番号（0 始まり）</param>
/// <param name="Name">トラック名</param>
/// <param name="IsAudio">音声トラックか</param>
/// <param name="IsDrum">ドラムのトラックか</param>
/// <param name="IsDimmed">聞こえないトラックか（ミュート中、またはほかのトラックがソロでこのトラックはソロでない）</param>
/// <param name="Regions">時間軸に並べる帯（開始位置の順）</param>
public sealed record ArrangeRow(int TrackIndex, string Name, bool IsAudio, bool IsDrum, bool IsDimmed, IReadOnlyList<ArrangeRegion> Regions)
{
    /// <summary>色の番号（0 始まり。トラックで色を選んでいればその色、選んでいなければトラックの番号。Issue #168）</summary>
    public int ColorIndex { get; init; } = TrackIndex;
}

/// <summary>
/// アレンジ画面の帯 1 つ。MIDI は音のある範囲（小節単位）、音声はクリップ 1 つ。
/// </summary>
/// <param name="StartTick">始まり</param>
/// <param name="EndTick">終わり（始まりより後）</param>
/// <param name="Notes">帯の中に小さく描くノート（音声の帯では空）</param>
/// <param name="Clip">音声のクリップ（MIDI の帯では null）</param>
public sealed record ArrangeRegion(long StartTick, long EndTick, IReadOnlyList<MiniNote> Notes, AudioClipRegion? Clip)
{
    /// <summary>ティックが帯の中か（始まりを含み、終わりは含まない）。</summary>
    public bool Contains(double tick) => tick >= StartTick && tick < EndTick;
}

/// <summary>プロジェクトからアレンジ画面の行と帯を作る（画面の部品から切り離して単体テストできるようにしたもの）。</summary>
public static class ArrangeRows
{
    /// <summary>
    /// 帯を分ける空きの小節数。音のない小節がこの数以上続いたら別の帯にする（1 なら、まるまる空いた小節が 1 つあれば分ける）。
    /// </summary>
    public const int SplitGapBars = 1;

    /// <summary>すべてのトラックの行を作る（トラックの並び順）。</summary>
    public static IReadOnlyList<ArrangeRow> Build(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        BarTimeline timeline = BarTimeline.For(project);
        bool anySolo = project.Tracks.Any(t => t.Solo);
        var rows = new List<ArrangeRow>(project.Tracks.Count);
        for (int i = 0; i < project.Tracks.Count; i++)
        {
            SequencerTrack track = project.Tracks[i];
            IReadOnlyList<ArrangeRegion> regions = track.IsAudio ? AudioRegions(project, track) : MidiRegions(track.Notes, timeline);
            bool dimmed = track.Mute || (anySolo && !track.Solo);
            rows.Add(new ArrangeRow(i, track.Name, track.IsAudio, track.IsDrum, dimmed, regions) { ColorIndex = project.ColorIndexOf(i) });
        }

        return rows;
    }

    /// <summary>
    /// ノートを、音のある範囲ごとの帯にまとめる。帯は小節の頭から小節の頭まで。
    /// 前の帯の終わりから <see cref="SplitGapBars"/> 小節以上空いて始まるノートは、新しい帯にする。
    /// </summary>
    public static IReadOnlyList<ArrangeRegion> MidiRegions(IEnumerable<NoteEvent> notes, BarTimeline timeline)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(timeline);
        List<NoteEvent> sorted = notes.OrderBy(n => n.StartTick).ToList();
        var spans = new List<(long Start, long End)>();
        foreach (NoteEvent note in sorted)
        {
            long start = timeline.FloorToBar(note.StartTick);

            // 長さ 0 のノートでも 1 小節の帯にする
            long end = timeline.CeilingToBar(Math.Max(note.EndTick, note.StartTick + 1));
            if (spans.Count > 0 && start < spans[^1].End + (SplitGapBars * timeline.TicksPerBar))
            {
                spans[^1] = (spans[^1].Start, Math.Max(spans[^1].End, end));
            }
            else
            {
                spans.Add((start, end));
            }
        }

        return spans
            .Select(s => new ArrangeRegion(s.Start, s.End, MiniNote.Build(sorted, s.Start, s.End), null))
            .ToArray();
    }

    /// <summary>音声クリップをそれぞれ帯にする（開始位置の順）。</summary>
    public static IReadOnlyList<ArrangeRegion> AudioRegions(SequencerProject project, SequencerTrack track)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(track);
        return track.Clips
            .OrderBy(c => c.StartTick)
            .Select(c => new ArrangeRegion(c.StartTick, Math.Max(c.StartTick + 1, project.ClipEndTick(c)), Array.Empty<MiniNote>(), c))
            .ToArray();
    }
}
