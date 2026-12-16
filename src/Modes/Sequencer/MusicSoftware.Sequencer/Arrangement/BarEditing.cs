using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Arrangement;

/// <summary>小節の区間（<see cref="StartBar"/> から <see cref="EndBar"/> の手前まで。番号は 0 始まり）。</summary>
/// <param name="StartBar">最初の小節</param>
/// <param name="EndBar">区間の後の最初の小節（<paramref name="StartBar"/> より大きい）</param>
public sealed record BarSection(long StartBar, long EndBar)
{
    /// <summary>小節の数</summary>
    public long Bars => EndBar - StartBar;

    /// <summary>画面に出す表し方（例「5～8 小節目」。1 小節なら「5 小節目」）</summary>
    public string Text => Bars == 1 ? $"{StartBar + 1} 小節目" : $"{StartBar + 1}～{EndBar} 小節目";
}

/// <summary>区間の 1 トラック分の中身（位置は区間の頭から数える）。</summary>
public sealed class BarBlockTrack
{
    /// <summary>ノート（区間の中で始まるもの。区間の終わりで短くしたもの）</summary>
    public List<NoteEvent> Notes { get; } = new();

    /// <summary>音声クリップ（区間にかかる部分だけを切り出したもの）</summary>
    public List<AudioClipRegion> Clips { get; } = new();

    /// <summary>オートメーションの点（パラメーターの ID ごと。区間の頭と終わりの値を含む）</summary>
    public Dictionary<string, List<AutomationPoint>> Lanes { get; } = new();

    /// <summary>何も入っていないか</summary>
    public bool IsEmpty => Notes.Count == 0 && Clips.Count == 0 && Lanes.Count == 0;
}

/// <summary>
/// 区間の写し（小節の数・長さ・拍子・テンポと、全トラックの中身・コード・マーカー。Issue #163）。
/// 貼り付けると、拍子・テンポも一緒に入り、後ろの拍子・テンポは元のままに戻る。何度貼り付けても中身は変わらない。
/// </summary>
public sealed class BarBlock
{
    /// <summary>小節の数（1 以上）</summary>
    public long Bars { get; init; }

    /// <summary>長さ（ティック）</summary>
    public long LengthTicks { get; init; }

    /// <summary>区間の頭の拍子</summary>
    public (int Numerator, int Denominator) StartMeter { get; init; }

    /// <summary>区間の中の拍子の変化点（小節の番号は区間の頭から。1 以上）</summary>
    public IReadOnlyList<MeterChange> Meters { get; init; } = Array.Empty<MeterChange>();

    /// <summary>区間の頭のテンポ</summary>
    public double StartTempo { get; init; }

    /// <summary>区間の中のテンポの変化点（位置は区間の頭から。1 以上）</summary>
    public IReadOnlyList<TempoChange> Tempos { get; init; } = Array.Empty<TempoChange>();

    /// <summary>トラックごとの中身（トラックの並び順）</summary>
    public IReadOnlyList<BarBlockTrack> Tracks { get; init; } = Array.Empty<BarBlockTrack>();

    /// <summary>コード（区間にかかる部分）</summary>
    public IReadOnlyList<ChordRegion> Chords { get; init; } = Array.Empty<ChordRegion>();

    /// <summary>マーカー（区間の中にあるもの）</summary>
    public IReadOnlyList<SongMarker> Markers { get; init; } = Array.Empty<SongMarker>();

    /// <summary>ノート・クリップ・オートメーション・コード・マーカーのどれもないか</summary>
    public bool IsEmpty => Tracks.All(t => t.IsEmpty) && Chords.Count == 0 && Markers.Count == 0;

    /// <summary>小節の数・拍子・テンポだけを残した写し（空の小節を入れるときに使う）。</summary>
    public BarBlock WithoutContent() => new()
    {
        Bars = Bars,
        LengthTicks = LengthTicks,
        StartMeter = StartMeter,
        Meters = Meters,
        StartTempo = StartTempo,
        Tempos = Tempos,
    };
}

/// <summary>
/// 小節単位の編集（Issue #163）。区間の挿入・削除・くり返し・写し・貼り付けを、全トラックのノート・音声クリップ・オートメーション、
/// コードトラック、テンポ・拍子の変化点、マーカー、ループ範囲に一緒にかける。
/// 境目をまたぐノート・コードは境目で短くし、音声クリップは境目で分ける（音の続きが消えないように）。
/// 音声クリップの秒は、編集する前のテンポで数える（曲のテンポに合わせるクリップは元のテンポで数える。<see cref="ClipClock"/>）。
/// </summary>
public static class BarEditing
{
    private const double Epsilon = 1e-9;

    /// <summary>
    /// ループ範囲を小節の頭にそろえた区間（始めは切り下げ、終わりは切り上げ）。範囲がない（終わりが始め以前）なら null。
    /// </summary>
    public static BarSection? SectionFromLoop(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        LoopRange loop = project.Loop;
        if (loop.EndTick <= loop.StartTick)
        {
            return null;
        }

        BarTimeline timeline = project.BuildTimeline();
        return new BarSection(timeline.BarIndexAt(loop.StartTick), timeline.BarIndexAt(timeline.CeilingToBar(loop.EndTick)));
    }

    /// <summary>
    /// 位置をはさむマーカーとマーカーの間の区間（前にマーカーがなければ曲の頭から、後になければ曲の終わりまで）。
    /// 曲の終わりより後で、後ろにマーカーもなければ null。
    /// </summary>
    public static BarSection? SectionBetweenMarkers(SequencerProject project, long tick)
    {
        ArgumentNullException.ThrowIfNull(project);
        BarTimeline timeline = project.BuildTimeline();
        long start = project.Markers.Where(m => m.Tick <= tick).Select(m => m.Tick).DefaultIfEmpty(0).Max();
        long end = project.Markers.Where(m => m.Tick > tick).Select(m => m.Tick).DefaultIfEmpty(project.EndTick).Min();
        long startBar = timeline.BarIndexAt(start);
        long endBar = timeline.BarIndexAt(timeline.CeilingToBar(end));
        return endBar > startBar ? new BarSection(startBar, endBar) : null;
    }

    /// <summary>区間の中身を写す（曲は変えない）。</summary>
    public static BarBlock Copy(SequencerProject project, BarSection section)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(section);
        BarTimeline timeline = project.BuildTimeline();
        TempoMap map = project.BuildTempoMap();
        long a = timeline.BarStart(section.StartBar);
        long b = timeline.BarStart(section.EndBar);

        var tracks = new List<BarBlockTrack>();
        foreach (SequencerTrack track in project.Tracks)
        {
            var part = new BarBlockTrack();
            foreach (NoteEvent note in track.Notes.Where(n => n.StartTick >= a && n.StartTick < b))
            {
                NoteEvent copy = note.Clone();
                copy.StartTick -= a;
                copy.LengthTicks = Math.Min(note.EndTick, b) - note.StartTick;
                part.Notes.Add(copy);
            }

            foreach (AudioClipRegion clip in track.Clips)
            {
                ClipClock clock = ClipClock.For(clip, map);
                double from = Math.Max(0, clock.SecondsBetween(clip.StartTick, a));
                double to = Math.Min(clip.DurationSeconds, clock.SecondsBetween(clip.StartTick, b));
                if (to - from > Epsilon)
                {
                    AudioClipRegion copy = clip.Clone();
                    copy.State = Slice(clip.State, from, to) with { StartTick = Math.Max(clip.StartTick, a) - a };
                    part.Clips.Add(copy);
                }
            }

            foreach (AutomationLane lane in track.Automation.Where(l => l.Points.Count > 0))
            {
                var points = new List<AutomationPoint> { new(0, RightValue(lane.Points, a)) };
                points.AddRange(lane.Points.Where(p => p.Tick > a && p.Tick < b).Select(p => p with { Tick = p.Tick - a }));
                points.Add(new AutomationPoint(b - a, LeftValue(lane.Points, b)));
                part.Lanes[lane.ParameterId] = points;
            }

            tracks.Add(part);
        }

        return new BarBlock
        {
            Bars = section.Bars,
            LengthTicks = b - a,
            StartMeter = timeline.MeterOfBar(section.StartBar),
            Meters = project.MeterChanges
                .Where(m => m.BarIndex > section.StartBar && m.BarIndex < section.EndBar)
                .Select(m => new MeterChange((int)(m.BarIndex - section.StartBar), m.Numerator, m.Denominator))
                .ToList(),
            StartTempo = map.TempoAt(a),
            Tempos = project.TempoChanges.Where(t => t.Tick > a && t.Tick < b).Select(t => new TempoChange(t.Tick - a, t.Bpm)).ToList(),
            Tracks = tracks,
            Chords = project.ChordTrack
                .Where(c => c.StartTick < b && c.EndTick > a)
                .Select(c => new ChordRegion(Math.Max(c.StartTick, a) - a, Math.Min(c.EndTick, b) - Math.Max(c.StartTick, a), c.Name))
                .ToList(),
            Markers = project.Markers.Where(m => m.Tick >= a && m.Tick < b).Select(m => new SongMarker(m.Tick - a, m.Name)).ToList(),
        };
    }

    /// <summary>区間と同じ長さ（同じ拍子・テンポ）の空の小節を、区間の頭に入れる（区間から後ろは後ろへずれる）。</summary>
    public static void InsertEmpty(SequencerProject project, BarSection section) =>
        Insert(project, section.StartBar, Copy(project, section).WithoutContent());

    /// <summary>区間をそのすぐ後ろにもう一度入れる（後ろは区間の長さだけずれる）。</summary>
    public static void Repeat(SequencerProject project, BarSection section) =>
        Insert(project, section.EndBar, Copy(project, section));

    /// <summary>
    /// 小節の頭に区間の写しを入れる（その小節から後ろは写しの長さだけ後ろへずれる）。
    /// その位置をまたぐノート・コードはその位置で短くし、音声クリップは分けて後ろの部分をずらす。
    /// </summary>
    /// <param name="project">曲</param>
    /// <param name="atBar">入れる小節（0 始まり、負なら 0）</param>
    /// <param name="block">入れる写し</param>
    public static void Insert(SequencerProject project, long atBar, BarBlock block)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(block);
        long bar = Math.Max(0, atBar);
        BarTimeline timeline = project.BuildTimeline();
        TempoMap map = project.BuildTempoMap();
        long at = timeline.BarStart(bar);
        long length = block.LengthTicks;

        // 拍子：後ろの変化点をずらし、写しの拍子を入れ、写しの後ろはもとの拍子に戻す
        var meters = MeterPoints(timeline).ToDictionary(m => m.Key < bar ? m.Key : m.Key + block.Bars, m => m.Value);
        meters[bar] = block.StartMeter;
        foreach (MeterChange change in block.Meters)
        {
            meters[bar + change.BarIndex] = (change.Numerator, change.Denominator);
        }

        meters.TryAdd(bar + block.Bars, timeline.MeterOfBar(bar));

        var tempos = map.Points.ToDictionary(p => p.Tick < at ? p.Tick : p.Tick + length, p => p.Bpm);
        tempos[at] = block.StartTempo;
        foreach (TempoChange change in block.Tempos)
        {
            tempos[at + change.Tick] = change.Bpm;
        }

        tempos.TryAdd(at + length, map.TempoAt(at));
        WriteTimeChanges(project, meters, tempos);

        for (int i = 0; i < project.Tracks.Count; i++)
        {
            SequencerTrack track = project.Tracks[i];
            BarBlockTrack? part = i < block.Tracks.Count ? block.Tracks[i] : null;
            InsertNotes(track, at, length, track.IsAudio ? null : part);
            InsertClips(track, map, at, length, track.IsAudio ? part : null);
            InsertAutomation(track, at, length, part);
        }

        var chords = new List<ChordRegion>();
        foreach (ChordRegion chord in project.ChordTrack)
        {
            if (chord.StartTick >= at)
            {
                chord.StartTick += length;
            }
            else if (chord.EndTick > at)
            {
                chord.LengthTicks = at - chord.StartTick;
            }

            chords.Add(chord);
        }

        chords.AddRange(block.Chords.Select(c => new ChordRegion(c.StartTick + at, c.LengthTicks, c.Name)));
        project.ChordTrack = ChordTrack.Normalize(chords);

        foreach (SongMarker marker in project.Markers)
        {
            if (marker.Tick >= at)
            {
                marker.Tick += length;
            }
        }

        project.Markers.AddRange(block.Markers.Select(m => new SongMarker(m.Tick + at, m.Name)));
        ProjectSerializer.NormalizeMarkers(project);

        LoopRange loop = project.Loop;
        if (loop.StartTick >= at)
        {
            loop.StartTick += length;
        }

        if (loop.EndTick > at)
        {
            loop.EndTick += length;
        }
    }

    /// <summary>
    /// 区間を消して後ろを詰める。区間をまたぐノート・コードは区間の分だけ短くし、境目にかかる音声クリップは区間の部分を切り取る。
    /// ループ範囲が区間の中だけにあったときは、詰めた後の同じ位置（同じ長さ）にする。
    /// </summary>
    public static void Delete(SequencerProject project, BarSection section)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(section);
        BarTimeline timeline = project.BuildTimeline();
        TempoMap map = project.BuildTempoMap();
        long a = timeline.BarStart(section.StartBar);
        long b = timeline.BarStart(section.EndBar);
        long length = b - a;

        // 拍子・テンポ：区間の中の変化点を捨て、区間の後ろの拍子・テンポを区間の頭から使う
        var meters = MeterPoints(timeline)
            .Where(m => m.Key < section.StartBar || m.Key > section.EndBar)
            .ToDictionary(m => m.Key < section.StartBar ? m.Key : m.Key - section.Bars, m => m.Value);
        meters[section.StartBar] = timeline.MeterOfBar(section.EndBar);
        var tempos = map.Points.Where(p => p.Tick < a || p.Tick > b).ToDictionary(p => p.Tick < a ? p.Tick : p.Tick - length, p => p.Bpm);
        tempos[a] = map.TempoAt(b);
        WriteTimeChanges(project, meters, tempos);

        foreach (SequencerTrack track in project.Tracks)
        {
            var notes = new List<NoteEvent>();
            foreach (NoteEvent note in track.Notes)
            {
                if (DeleteSpan(note.StartTick, note.EndTick, a, b) is { } span)
                {
                    (note.StartTick, note.LengthTicks) = span;
                    notes.Add(note);
                }
            }

            track.Notes = notes;
            track.Clips = DeleteClips(track.Clips, map, a, b);
            foreach (AutomationLane lane in track.Automation.Where(l => l.Points.Count > 0))
            {
                var points = lane.Points.Where(p => p.Tick < a).ToList();
                points.Add(new AutomationPoint(a, LeftValue(lane.Points, a)));
                points.Add(new AutomationPoint(a, RightValue(lane.Points, b)));
                points.AddRange(lane.Points.Where(p => p.Tick > b).Select(p => p with { Tick = p.Tick - length }));
                lane.Points = Tidy(points);
            }
        }

        var chords = new List<ChordRegion>();
        foreach (ChordRegion chord in project.ChordTrack)
        {
            if (DeleteSpan(chord.StartTick, chord.EndTick, a, b) is { } span)
            {
                (chord.StartTick, chord.LengthTicks) = span;
                chords.Add(chord);
            }
        }

        project.ChordTrack = ChordTrack.Normalize(chords);

        project.Markers.RemoveAll(m => m.Tick >= a && m.Tick < b);
        foreach (SongMarker marker in project.Markers)
        {
            if (marker.Tick >= b)
            {
                marker.Tick -= length;
            }
        }

        LoopRange loop = project.Loop;
        long loopStart = DeletePoint(loop.StartTick, a, b);
        long loopEnd = DeletePoint(loop.EndTick, a, b);
        if (loopEnd <= loopStart)
        {
            loopEnd = loopStart + (loop.EndTick - loop.StartTick);
        }

        (loop.StartTick, loop.EndTick) = (loopStart, loopEnd);
    }

    /// <summary>位置での値（左から近づいた値。段差があれば段差の前の値）。点が 1 つ以上あること。</summary>
    internal static double LeftValue(IReadOnlyList<AutomationPoint> points, long tick)
    {
        int next = points.ToList().FindIndex(p => p.Tick >= tick);
        if (next <= 0)
        {
            // 位置より前に点がない（最初の点の値）、または後に点がない（最後の点の値）
            return next == 0 ? points[0].Value : points[^1].Value;
        }

        AutomationPoint before = points[next - 1];
        AutomationPoint after = points[next];
        return before.Value + ((after.Value - before.Value) * (tick - before.Tick) / (after.Tick - before.Tick));
    }

    /// <summary>位置での値（右から近づいた値。段差があれば段差の後の値）。点が 1 つ以上あること。</summary>
    internal static double RightValue(IReadOnlyList<AutomationPoint> points, long tick) => AutomationCurve.ValueAt(points, tick)!.Value;

    /// <summary>区間を消したときのノート・コードの位置と長さ（区間の中に収まるものは null）。</summary>
    internal static (long Start, long Length)? DeleteSpan(long start, long end, long a, long b)
    {
        long newStart = DeletePoint(start, a, b);
        long newEnd = DeletePoint(end, a, b);
        return newEnd > newStart ? (newStart, newEnd - newStart) : null;
    }

    /// <summary>区間を消したときの位置（区間の前はそのまま、区間の中は区間の頭、区間の後ろは詰める）。</summary>
    internal static long DeletePoint(long tick, long a, long b) => tick <= a ? tick : (tick >= b ? tick - (b - a) : a);

    /// <summary>クリップの使う範囲を、頭から from 秒～to 秒の部分にした値（切った側のフェードはなくす）。</summary>
    internal static AudioClipState Slice(AudioClipState state, double from, double to)
    {
        double duration = to - from;
        double fadeIn = from <= Epsilon ? Math.Min(state.FadeInSeconds, duration) : 0;
        double fadeOut = to >= state.DurationSeconds - Epsilon ? Math.Min(state.FadeOutSeconds, duration - fadeIn) : 0;
        return state with
        {
            OffsetSeconds = state.OffsetSeconds + from,
            DurationSeconds = duration,
            FadeInSeconds = fadeIn,
            FadeOutSeconds = fadeOut,
        };
    }

    private static void InsertNotes(SequencerTrack track, long at, long length, BarBlockTrack? part)
    {
        foreach (NoteEvent note in track.Notes)
        {
            if (note.StartTick >= at)
            {
                note.StartTick += length;
            }
            else if (note.EndTick > at)
            {
                note.LengthTicks = at - note.StartTick;
            }
        }

        foreach (NoteEvent note in part?.Notes ?? Enumerable.Empty<NoteEvent>())
        {
            NoteEvent copy = note.Clone();
            copy.StartTick += at;
            track.Notes.Add(copy);
        }
    }

    private static void InsertClips(SequencerTrack track, TempoMap map, long at, long length, BarBlockTrack? part)
    {
        var clips = new List<AudioClipRegion>();
        foreach (AudioClipRegion clip in track.Clips)
        {
            clips.Add(clip);
            if (clip.StartTick >= at)
            {
                clip.StartTick += length;
                continue;
            }

            double seconds = ClipClock.For(clip, map).SecondsBetween(clip.StartTick, at);
            if (seconds < clip.DurationSeconds - Epsilon)
            {
                // 位置をまたぐクリップは分けて、後ろの部分を入れた小節の後ろへ
                AudioClipState state = clip.State;
                AudioClipRegion right = clip.Clone();
                right.State = Slice(state, seconds, state.DurationSeconds) with { StartTick = at + length };
                clip.State = Slice(state, 0, seconds);
                clips.Add(right);
            }
        }

        foreach (AudioClipRegion clip in part?.Clips ?? Enumerable.Empty<AudioClipRegion>())
        {
            AudioClipRegion copy = clip.Clone();
            copy.StartTick += at;
            clips.Add(copy);
        }

        track.Clips = clips;
    }

    private static void InsertAutomation(SequencerTrack track, long at, long length, BarBlockTrack? part)
    {
        foreach (AutomationLane lane in track.Automation)
        {
            List<AutomationPoint>? added = part?.Lanes.GetValueOrDefault(lane.ParameterId);
            if (lane.Points.Count == 0 && added is null)
            {
                continue;
            }

            var points = lane.Points.Where(p => p.Tick < at).ToList();
            var after = lane.Points.Where(p => p.Tick >= at).Select(p => p with { Tick = p.Tick + length }).ToList();
            if (lane.Points.Count > 0)
            {
                // 入れた部分の前後で、もとの線の形を変えない
                points.Add(new AutomationPoint(at, LeftValue(lane.Points, at)));
                after.Insert(0, new AutomationPoint(at + length, RightValue(lane.Points, at)));
            }

            points.AddRange((added ?? new List<AutomationPoint>()).Select(p => p with { Tick = p.Tick + at }));
            points.AddRange(after);
            lane.Points = Tidy(points);
        }
    }

    private static List<AudioClipRegion> DeleteClips(List<AudioClipRegion> source, TempoMap map, long a, long b)
    {
        var clips = new List<AudioClipRegion>();
        foreach (AudioClipRegion clip in source)
        {
            if (clip.StartTick >= b)
            {
                clip.StartTick -= b - a;
                clips.Add(clip);
                continue;
            }

            AudioClipState state = clip.State;
            ClipClock clock = ClipClock.For(clip, map);
            double toA = clock.SecondsBetween(clip.StartTick, a);
            double toB = clock.SecondsBetween(clip.StartTick, b);
            bool keepsHead = toA > Epsilon;
            bool keepsTail = toB < state.DurationSeconds - Epsilon;
            if (keepsHead && toA >= state.DurationSeconds - Epsilon)
            {
                // 区間より前で終わる
                clips.Add(clip);
                continue;
            }

            if (keepsHead)
            {
                clip.State = Slice(state, 0, toA);
                clips.Add(clip);
            }

            if (keepsTail)
            {
                // 区間の後ろの部分を区間の頭へ（頭の部分も残すときは分ける）
                AudioClipRegion tail = keepsHead ? clip.Clone() : clip;
                tail.State = Slice(state, Math.Max(0, toB), state.DurationSeconds) with { StartTick = a };
                clips.Add(tail);
            }
        }

        return clips;
    }

    /// <summary>拍子が切り替わる小節（0 を含む）。</summary>
    private static Dictionary<long, (int Numerator, int Denominator)> MeterPoints(BarTimeline timeline) =>
        timeline.Meters.ToDictionary(m => m.BarIndex, m => (m.Numerator, m.Denominator));

    /// <summary>小節・位置 0 を最初の拍子・テンポにし、残りを変化点にして直す（変わらない変化点は捨てる）。</summary>
    private static void WriteTimeChanges(SequencerProject project, Dictionary<long, (int Numerator, int Denominator)> meters, Dictionary<long, double> tempos)
    {
        (project.Numerator, project.Denominator) = meters[0];
        project.MeterChanges = meters.Where(m => m.Key > 0).Select(m => new MeterChange((int)m.Key, m.Value.Numerator, m.Value.Denominator)).ToList();
        project.Tempo = tempos[0];
        project.TempoChanges = tempos.Where(t => t.Key > 0).Select(t => new TempoChange(t.Key, t.Value)).ToList();
        ProjectSerializer.NormalizeTimeChanges(project);
    }

    /// <summary>位置の順に並べ、続けて同じ位置・同じ値の点を 1 つにする。</summary>
    private static List<AutomationPoint> Tidy(List<AutomationPoint> points)
    {
        var result = new List<AutomationPoint>();
        foreach (AutomationPoint point in AutomationCurve.Normalize(points))
        {
            if (result.Count == 0 || result[^1] != point)
            {
                result.Add(point);
            }
        }

        return result;
    }
}
