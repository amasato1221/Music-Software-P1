using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Arrangement;

/// <summary>
/// 小節とティックの換算（アレンジ画面・ピアノロールのルーラー、再生位置の表示、メトロノーム、書き出しの範囲で使う）。
/// 小節の番号は 0 始まり（画面には +1 して出す）。
/// 拍子の変化点（Issue #164）があれば、変化点ごとに小節の長さを変えて数える。0 より前（カウントイン中）は最初の拍子で延ばして数える。
/// 作った後は変わらないので、音声スレッドからそのまま読める。
/// </summary>
public sealed class BarTimeline
{
    private readonly Segment[] _segments;

    /// <summary>1 小節のティック数を指定して作る（拍子は変わらない。1 拍＝1 小節として扱う）。</summary>
    /// <param name="ticksPerBar">1 小節のティック数（1 以上）</param>
    public BarTimeline(long ticksPerBar)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ticksPerBar, 1);
        _segments = new[] { new Segment(0, 0, 1, 4, ticksPerBar, ticksPerBar) };
    }

    /// <summary>最初の拍子と変化点から作る。</summary>
    /// <param name="numerator">最初の分子（1～32 に丸める）</param>
    /// <param name="denominator">最初の分母（2,4,8,16 以外は 4）</param>
    /// <param name="changes">変化点（順不同でよい。番号が 0 以下は最初の拍子を置き換え、同じ番号は後のものを使う）</param>
    /// <param name="ticksPerQuarter">4 分音符のティック数（1 未満は 1。ふだんは <see cref="SequencerProject.Ppq"/>）</param>
    public BarTimeline(int numerator, int denominator, IEnumerable<MeterChange>? changes = null, int ticksPerQuarter = SequencerProject.Ppq)
    {
        long quarter = Math.Max(1, ticksPerQuarter);
        var meters = new SortedDictionary<long, (int Num, int Den)> { [0] = Fix(numerator, denominator) };
        foreach (MeterChange change in changes ?? Array.Empty<MeterChange>())
        {
            meters[Math.Max(0, change.BarIndex)] = Fix(change.Numerator, change.Denominator);
        }

        var segments = new List<Segment>(meters.Count);
        foreach ((long bar, (int num, int den)) in meters)
        {
            long beat = Math.Max(1, quarter * 4 / den);
            long start = segments.Count == 0 ? 0 : segments[^1].StartTick + ((bar - segments[^1].BarIndex) * segments[^1].BarTicks);
            segments.Add(new Segment(bar, start, num, den, beat, beat * num));
        }

        _segments = segments.ToArray();
    }

    /// <summary>曲の最初の小節のティック数（拍子が変わる曲では、その位置の長さは <see cref="BarLength"/> で求める）</summary>
    public long TicksPerBar => _segments[0].BarTicks;

    /// <summary>途中で拍子が変わるか</summary>
    public bool HasChanges => _segments.Length > 1;

    /// <summary>拍子が切り替わる小節（最初の小節 0 を含む、順に）。</summary>
    public IEnumerable<(long BarIndex, long Tick, int Numerator, int Denominator)> Meters =>
        _segments.Select(s => (s.BarIndex, s.StartTick, s.Numerator, s.Denominator));

    /// <summary>曲の拍子と変化点から作る。</summary>
    public static BarTimeline For(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new BarTimeline(project.Numerator, project.Denominator, project.MeterChanges, project.TicksPerQuarter);
    }

    /// <summary>ティックを含む小節の番号（0 始まり。0 より前は 0）。</summary>
    public long BarIndexAt(long tick)
    {
        if (tick <= 0)
        {
            return 0;
        }

        Segment s = SegmentAtTick(tick);
        return s.BarIndex + ((tick - s.StartTick) / s.BarTicks);
    }

    /// <summary>小節の頭のティック（番号が負なら 0）。</summary>
    public long BarStart(long barIndex)
    {
        long bar = Math.Max(0, barIndex);
        Segment s = SegmentAtBar(bar);
        return s.StartTick + ((bar - s.BarIndex) * s.BarTicks);
    }

    /// <summary>小節のティック数。</summary>
    public long BarLength(long barIndex) => SegmentAtBar(Math.Max(0, barIndex)).BarTicks;

    /// <summary>ティックを、それを含む小節の頭へ切り下げる。</summary>
    public long FloorToBar(long tick) => BarStart(BarIndexAt(tick));

    /// <summary>ティックを、次の小節の頭へ切り上げる（小節の頭ちょうどならそのまま。0 以下は 0）。</summary>
    public long CeilingToBar(long tick)
    {
        long floor = FloorToBar(tick);
        return tick <= floor ? floor : BarStart(BarIndexAt(tick) + 1);
    }

    /// <summary>
    /// 範囲に頭がある小節を、<paramref name="every"/> 小節おきに返す（番号が every の倍数の小節だけ。ルーラーの番号を間引くため）。
    /// </summary>
    /// <param name="fromTick">範囲の始め（これより前の小節は含めない。切り下げた小節から数える）</param>
    /// <param name="toTick">範囲の終わり（この位置に頭がある小節まで含める）</param>
    /// <param name="every">何小節おきか（1 未満は 1）</param>
    public IEnumerable<(long Index, long Tick)> BarsBetween(long fromTick, long toTick, long every = 1)
    {
        long step = Math.Max(1, every);
        long first = BarIndexAt(fromTick);
        first -= first % step;
        for (long index = first; BarStart(index) <= toTick; index += step)
        {
            yield return (index, BarStart(index));
        }
    }

    /// <summary>その位置の拍子。</summary>
    public (int Numerator, int Denominator) MeterAt(long tick)
    {
        Segment s = SegmentAtTick(tick);
        return (s.Numerator, s.Denominator);
    }

    /// <summary>小節の拍子。</summary>
    public (int Numerator, int Denominator) MeterOfBar(long barIndex)
    {
        Segment s = SegmentAtBar(Math.Max(0, barIndex));
        return (s.Numerator, s.Denominator);
    }

    /// <summary>その位置の 1 拍のティック数。</summary>
    public long BeatTicksAt(long tick) => SegmentAtTick(tick).BeatTicks;

    /// <summary>
    /// その位置か、その後で最初の拍の頭（メトロノームの次の音）。小節の頭なら <c>IsDownbeat</c> が true。
    /// 0 より前は最初の拍子の拍で数える。
    /// </summary>
    public (double Tick, bool IsDownbeat) NextBeat(double tick)
    {
        int index = tick < 0 ? 0 : IndexAtTick((long)Math.Floor(tick));
        Segment s = _segments[index];
        long k = (long)Math.Ceiling((tick - s.StartTick) / s.BeatTicks);
        double beat = s.StartTick + ((double)k * s.BeatTicks);
        int next = index + 1;
        if (next < _segments.Length && beat >= _segments[next].StartTick)
        {
            return (_segments[next].StartTick, true);
        }

        return (beat, FloorMod(k, s.Numerator) == 0);
    }

    /// <summary>範囲にある拍の頭（小節の頭なら <c>IsBar</c> が true）。グリッドの線を引くため。</summary>
    /// <param name="fromTick">範囲の始め（この位置を含む）</param>
    /// <param name="toTick">範囲の終わり（この位置を含む）</param>
    public IEnumerable<(long Tick, bool IsBar)> BeatsBetween(long fromTick, long toTick)
    {
        double t = Math.Max(0, fromTick);
        while (true)
        {
            (double beat, bool bar) = NextBeat(t);
            if (beat > toTick)
            {
                yield break;
            }

            yield return ((long)beat, bar);
            t = beat + 1;
        }
    }

    /// <summary>
    /// グリッドの縦線（小節・拍・グリッド）を範囲の分だけ返す。小節ごとにその拍子で数えるので、拍子の変化点でも線がずれない。
    /// 線の間隔が <paramref name="minPixels"/> より狭くなるときは、グリッド → 拍 → 小節の順に粗くする（小節の線は必ず出す）。
    /// </summary>
    /// <param name="fromTick">範囲の始め（この位置を含む）</param>
    /// <param name="toTick">範囲の終わり（この位置を含む）</param>
    /// <param name="gridTicks">グリッドのティック数（0 以下ならグリッドの線は出さず、拍の線までにする）</param>
    /// <param name="pixelsPerTick">1 ティックの幅（ピクセル）</param>
    /// <param name="minPixels">線と線の最小の間隔（ピクセル）</param>
    public IEnumerable<(long Tick, GridLineKind Kind)> GridLines(long fromTick, long toTick, long gridTicks, double pixelsPerTick, double minPixels = 5)
    {
        for (long bar = BarIndexAt(fromTick); BarStart(bar) <= toTick; bar++)
        {
            long start = BarStart(bar);
            Segment s = SegmentAtBar(bar);
            if (start >= fromTick)
            {
                yield return (start, GridLineKind.Bar);
            }

            long step = gridTicks > 0 && gridTicks * pixelsPerTick >= minPixels
                ? gridTicks
                : (s.BeatTicks * pixelsPerTick >= minPixels ? s.BeatTicks : s.BarTicks);
            for (long t = start + step; t < start + s.BarTicks && t <= toTick; t += step)
            {
                if (t >= fromTick)
                {
                    yield return (t, (t - start) % s.BeatTicks == 0 ? GridLineKind.Beat : GridLineKind.Grid);
                }
            }
        }
    }

    /// <summary>
    /// 位置を「小節:拍:ティック」（小節と拍は 1 から）で表す。カウントイン中（負の値）は最初の拍子で数え、小節が 0 以下になる。
    /// </summary>
    public string FormatPosition(long tick)
    {
        Segment s = tick < 0 ? _segments[0] : SegmentAtTick(tick);
        long rel = tick - s.StartTick;
        long bars = FloorDiv(rel, s.BarTicks);
        long inBar = rel - (bars * s.BarTicks);
        long beat = inBar / s.BeatTicks;
        long sub = inBar - (beat * s.BeatTicks);
        return $"{s.BarIndex + bars + 1}:{beat + 1}:{sub:000}";
    }

    /// <summary>負の数でも切り捨てになる割り算。</summary>
    internal static long FloorDiv(long a, long b)
    {
        long q = a / b;
        return (a % b != 0) && ((a < 0) != (b < 0)) ? q - 1 : q;
    }

    private static long FloorMod(long a, long b) => a - (FloorDiv(a, b) * b);

    private static (int Num, int Den) Fix(int numerator, int denominator) =>
        (Math.Clamp(numerator, 1, 32), SequencerProject.IsValidDenominator(denominator) ? denominator : 4);

    private Segment SegmentAtTick(long tick) => _segments[IndexAtTick(tick)];

    private int IndexAtTick(long tick)
    {
        int i = _segments.Length - 1;
        while (i > 0 && _segments[i].StartTick > tick)
        {
            i--;
        }

        return i;
    }

    private Segment SegmentAtBar(long bar)
    {
        int i = _segments.Length - 1;
        while (i > 0 && _segments[i].BarIndex > bar)
        {
            i--;
        }

        return _segments[i];
    }

    private sealed record Segment(long BarIndex, long StartTick, int Numerator, int Denominator, long BeatTicks, long BarTicks);
}

/// <summary>グリッドの縦線の種類（<see cref="BarTimeline.GridLines"/>）。</summary>
public enum GridLineKind
{
    /// <summary>小節の頭</summary>
    Bar,

    /// <summary>拍の頭</summary>
    Beat,

    /// <summary>グリッド</summary>
    Grid,
}
