using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Notation;

/// <summary>
/// トラックのノートから譜面（小節・音符・休符・タイ・臨時記号・TABの数字）を作る。
/// 表示のために開始と終わりをグリッドに揃えるが、元のノートは変えない。
/// 同じ五線で重なった音は、次の音の開始で区切って表示する（1声部として書く）。
/// </summary>
public static class ScoreBuilder
{
    /// <summary>表示に使えるグリッド（ティック。3連符は使えない）</summary>
    public static IReadOnlyList<GridValue> Grids { get; } = new[]
    {
        new GridValue("1/4", 480),
        new GridValue("1/8", 240),
        new GridValue("1/16", 120),
        new GridValue("1/32", 60),
    };

    /// <summary>既定のグリッド（1/16）</summary>
    public const int DefaultGridTicks = 120;

    /// <summary>少なくとも表示する小節の数</summary>
    public const int MinMeasures = 4;

    /// <summary>ト音記号の第1線（E4）の白鍵の段</summary>
    public const int TrebleBottomLine = (4 * 7) + 2;

    /// <summary>ヘ音記号の第1線（G2）の白鍵の段</summary>
    public const int BassBottomLine = (2 * 7) + 4;

    /// <summary>大譜表でト音記号に書く音の下限（C4）</summary>
    public const int GrandSplitNote = 60;

    /// <summary>譜面を作る。</summary>
    /// <param name="project">プロジェクト（拍子・キー）</param>
    /// <param name="track">トラック</param>
    /// <param name="gridTicks">表示のグリッド（<see cref="Grids"/> の値。それ以外は 1/16）</param>
    public static ScoreDocument Build(SequencerProject project, SequencerTrack track, int gridTicks = DefaultGridTicks)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(track);
        int grid = Grids.Any(g => g.Ticks == gridTicks) ? gridTicks : DefaultGridTicks;
        TrackNotation notation = track.Notation ?? new TrackNotation();
        int fifths = KeySignature.FifthsFor(project.KeyRoot, Scales.Find(project.ScaleName) ?? Scales.Major);
        Arrangement.BarTimeline timeline = project.BuildTimeline();

        var items = track.Notes.Select(n =>
        {
            long start = Math.Max(0, Quantizer.Round(n.StartTick, grid));
            long end = Math.Max(start + grid, Quantizer.Round(n.EndTick, grid));
            return new Item(n, start, end);
        }).ToList();

        long lastTick = items.Select(i => i.End).Concat(notation.ChordDiagrams.Select(d => d.Tick + 1)).DefaultIfEmpty(0).Max();
        long usedBars = lastTick <= 0 ? 0 : timeline.BarIndexAt(timeline.CeilingToBar(lastTick) - 1) + 1;
        int measureCount = (int)Math.Max(MinMeasures, usedBars + 1);

        IReadOnlyList<StaffKind> staves = DecideStaves(notation.Clef, items);
        var perStaff = new List<ScoreElement>[staves.Count][];
        for (int s = 0; s < staves.Count; s++)
        {
            int staffIndex = s;
            var staffItems = items.Where(i => StaffOf(notation.Clef, i.Note.Note) == staffIndex).ToList();
            perStaff[s] = BuildStaff(staves[s], staffItems, fifths, timeline, measureCount);
        }

        IReadOnlyList<int> tuning = TabTunings.IsValid(notation.TuningNotes) ? notation.TuningNotes : TabTunings.GuitarStandard.OpenNotes;
        var startOf = items.ToDictionary(i => i.Note, i => i.Start);
        Dictionary<NoteEvent, FretPosition> frets = FretAssigner.Assign(track.Notes, tuning, n => startOf[n]);
        var tabNotes = items
            .Select(i => new TabNote(i.Note, i.Start, frets.TryGetValue(i.Note, out FretPosition p) ? p : null))
            .ToList();

        var measures = new List<ScoreMeasure>(measureCount);
        for (int m = 0; m < measureCount; m++)
        {
            long mStart = timeline.BarStart(m);
            long mEnd = timeline.BarStart(m + 1);
            (int num, int den) = timeline.MeterOfBar(m);
            var staffElements = perStaff.Select(p => (IReadOnlyList<ScoreElement>)p[m]).ToList();
            var tabs = tabNotes.Where(t => t.StartTick >= mStart && t.StartTick < mEnd).OrderBy(t => t.StartTick).ToList();
            var diagrams = notation.ChordDiagrams.Where(d => d.Tick >= mStart && d.Tick < mEnd).OrderBy(d => d.Tick).ToList();
            var columns = staffElements.SelectMany(e => e).Where(e => !e.IsMeasureRest).Select(e => e.StartTick)
                .Concat(tabs.Select(t => t.StartTick))
                .Concat(diagrams.Select(d => d.Tick))
                .Append(mStart)
                .Distinct()
                .OrderBy(t => t)
                .ToList();
            measures.Add(new ScoreMeasure
            {
                Index = m,
                StartTick = mStart,
                EndTick = mEnd,
                Numerator = num,
                Denominator = den,
                ShowsTimeSignature = m > 0 && timeline.MeterOfBar(m - 1) != (num, den),
                Staves = staffElements,
                TabNotes = tabs,
                Diagrams = diagrams,
                Columns = columns,
            });
        }

        return new ScoreDocument
        {
            Fifths = fifths,
            Numerator = project.Numerator,
            Denominator = project.Denominator,
            Staves = staves,
            Measures = measures,
            Tuning = tuning.ToArray(),
            GridTicks = grid,
        };
    }

    /// <summary>五線の第1線の白鍵の段。</summary>
    public static int BottomLineOf(StaffKind kind) => kind == StaffKind.Bass ? BassBottomLine : TrebleBottomLine;

    /// <summary>書く高さ（Treble8vb は実音より1オクターブ上に書く）。</summary>
    public static int WrittenNote(StaffKind kind, int note) => kind == StaffKind.Treble8vb ? note + 12 : note;

    /// <summary>五線の位置（白鍵の段）から、調号どおりの実音のノート番号を求める。範囲外は 0～127 に収める。</summary>
    public static int NoteAt(StaffKind kind, int position, int fifths)
    {
        int written = PitchSpeller.ToMidi(BottomLineOf(kind) + position, fifths);
        int sounding = kind == StaffKind.Treble8vb ? written - 12 : written;
        return Math.Clamp(sounding, 0, 127);
    }

    /// <summary>音部記号の選び方から五線を決める。</summary>
    internal static IReadOnlyList<StaffKind> DecideStaves(ClefMode clef, IReadOnlyCollection<Item> items) => clef switch
    {
        ClefMode.Treble => new[] { StaffKind.Treble },
        ClefMode.Treble8vb => new[] { StaffKind.Treble8vb },
        ClefMode.Bass => new[] { StaffKind.Bass },
        ClefMode.Grand => new[] { StaffKind.Treble, StaffKind.Bass },
        _ => new[] { items.Count == 0 || items.Average(i => i.Note.Note) >= GrandSplitNote ? StaffKind.Treble : StaffKind.Bass },
    };

    private static int StaffOf(ClefMode clef, int note) =>
        clef == ClefMode.Grand && note < GrandSplitNote ? 1 : 0;

    private static List<ScoreElement>[] BuildStaff(StaffKind kind, List<Item> items, int fifths, Arrangement.BarTimeline timeline, int measureCount)
    {
        long total = timeline.BarStart(measureCount);

        // 開始位置ごとにまとめ、次の開始で区切る
        var starts = items.GroupBy(i => i.Start).OrderBy(g => g.Key).ToList();
        var segments = new List<Segment>();
        long cursor = 0;
        for (int g = 0; g < starts.Count; g++)
        {
            long start = starts[g].Key;
            long end = starts[g].Max(i => i.End);
            if (g + 1 < starts.Count)
            {
                end = Math.Min(end, starts[g + 1].Key);
            }

            if (start > cursor)
            {
                segments.Add(new Segment(cursor, start, null));
            }

            segments.Add(new Segment(start, end, starts[g].Select(i => i.Note).OrderBy(n => n.Note).ToList()));
            cursor = end;
        }

        // 小節の数は「最後の音の終わり＋1小節」以上にしてあるので、最後は必ず休符で埋める
        segments.Add(new Segment(cursor, total, null));

        var measures = Enumerable.Range(0, measureCount).Select(_ => new List<ScoreElement>()).ToArray();
        int bottom = BottomLineOf(kind);
        foreach (Segment seg in segments)
        {
            long s = seg.Start;
            while (s < seg.End)
            {
                int measure = (int)timeline.BarIndexAt(s);
                long barEnd = timeline.BarStart(measure + 1);
                long e = Math.Min(seg.End, barEnd);
                long t = s;
                foreach (NoteDuration d in NoteDurations.Split(e - s))
                {
                    bool tiedFrom = t != seg.Start;
                    var heads = seg.Notes?.Select(n =>
                    {
                        SpelledPitch p = PitchSpeller.Spell(WrittenNote(kind, n.Note), fifths);
                        return new ScoreHead { Source = n, Pitch = p, Position = p.Diatonic - bottom, TiedFromPrevious = tiedFrom };
                    }).ToList() ?? new List<ScoreHead>();
                    measures[measure].Add(new ScoreElement
                    {
                        StartTick = t,
                        Duration = d,
                        Heads = heads,
                        TieToNext = heads.Count > 0 && t + d.Ticks < seg.End,
                        StemUp = heads.Count == 0 || heads.Average(h => h.Position) < 4,
                    });
                    t += d.Ticks;
                }

                s = e;
            }
        }

        for (int m = 0; m < measureCount; m++)
        {
            if (measures[m].All(e => e.IsRest))
            {
                measures[m] = new List<ScoreElement>
                {
                    new() { StartTick = timeline.BarStart(m), Duration = NoteDurations.All[0], IsMeasureRest = true, StemUp = true },
                };
            }
            else
            {
                MarkAccidentals(measures[m], fifths);
            }
        }

        return measures;
    }

    /// <summary>小節の中で、調号やその前の臨時記号と違う変化の音にだけ臨時記号を付ける。</summary>
    internal static void MarkAccidentals(IEnumerable<ScoreElement> elements, int fifths)
    {
        var current = new Dictionary<int, int>();
        foreach (ScoreElement element in elements)
        {
            foreach (ScoreHead head in element.Heads)
            {
                int diatonic = head.Pitch.Diatonic;
                int now = current.TryGetValue(diatonic, out int a) ? a : KeySignature.AlterOf(head.Pitch.Step, fifths);
                if (!head.TiedFromPrevious && head.Pitch.Alter != now)
                {
                    head.Accidental = head.Pitch.Alter switch
                    {
                        > 0 => Accidental.Sharp,
                        < 0 => Accidental.Flat,
                        _ => Accidental.Natural,
                    };
                }

                current[diatonic] = head.Pitch.Alter;
            }
        }
    }

    /// <summary>グリッドに揃えたノート。</summary>
    internal sealed record Item(NoteEvent Note, long Start, long End);

    private sealed record Segment(long Start, long End, List<NoteEvent>? Notes);
}
