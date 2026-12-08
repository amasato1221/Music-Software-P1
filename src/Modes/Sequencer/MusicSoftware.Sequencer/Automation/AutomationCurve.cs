namespace MusicSoftware.Sequencer.Automation;

/// <summary>
/// オートメーションの点の並びの計算（値の読み取り・点の追加・移動・範囲の置き換え・間引き）。
/// どの関数も、位置の順に並んだ点の並びを前提にし、結果も位置の順に並べて返す。
/// </summary>
public static class AutomationCurve
{
    /// <summary>
    /// 位置での値。点と点の間は直線でつなぐ。最初の点より前は最初の点の値、最後の点より後は最後の点の値。
    /// 点がなければ null（レーンを使わず、つまみの値のままにする）。
    /// </summary>
    public static double? ValueAt(IReadOnlyList<AutomationPoint> points, double tick)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
        {
            return null;
        }

        // tick より後ろにある最初の点
        int next = UpperBound(points, tick);
        if (next == 0)
        {
            return points[0].Value;
        }

        if (next == points.Count)
        {
            return points[^1].Value;
        }

        AutomationPoint a = points[next - 1];
        AutomationPoint b = points[next];
        double t = (tick - a.Tick) / (b.Tick - a.Tick);
        return a.Value + ((b.Value - a.Value) * t);
    }

    /// <summary>位置が tick より後ろにある最初の点の番号（なければ件数）。</summary>
    public static int UpperBound(IReadOnlyList<AutomationPoint> points, double tick)
    {
        ArgumentNullException.ThrowIfNull(points);
        int lo = 0;
        int hi = points.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (points[mid].Tick <= tick)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>値を 0～1、位置を 0 以上に直し、位置の順に並べる（同じ位置の点は元の順を保つ）。</summary>
    public static List<AutomationPoint> Normalize(IEnumerable<AutomationPoint>? points)
    {
        if (points is null)
        {
            return new List<AutomationPoint>();
        }

        return points
            .Select(p => new AutomationPoint(Math.Max(0, p.Tick), ClampValue(p.Value)))
            .OrderBy(p => p.Tick)
            .ToList();
    }

    /// <summary>値を 0～1 に収める（NaN は 0）。</summary>
    public static double ClampValue(double value) => double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);

    /// <summary>点を加えた並びを返す。同じ位置の点があれば値を置き換える。</summary>
    /// <returns>新しい並びと、加えた点の番号</returns>
    public static (List<AutomationPoint> Points, int Index) Add(IReadOnlyList<AutomationPoint> points, long tick, double value)
    {
        ArgumentNullException.ThrowIfNull(points);
        var result = points.ToList();
        var point = new AutomationPoint(Math.Max(0, tick), ClampValue(value));
        int same = result.FindIndex(p => p.Tick == point.Tick);
        if (same >= 0)
        {
            result[same] = point;
            return (result, same);
        }

        int index = UpperBound(result, point.Tick);
        result.Insert(index, point);
        return (result, index);
    }

    /// <summary>番号の点を消した並びを返す（番号が範囲外なら同じ内容の写し）。</summary>
    public static List<AutomationPoint> RemoveAt(IReadOnlyList<AutomationPoint> points, int index)
    {
        ArgumentNullException.ThrowIfNull(points);
        var result = points.ToList();
        if (index >= 0 && index < result.Count)
        {
            result.RemoveAt(index);
        }

        return result;
    }

    /// <summary>
    /// 番号の点を動かした並びを返す。並び順が変わらないよう、位置は前後の点の間に収める。
    /// 番号が範囲外なら同じ内容の写し。
    /// </summary>
    public static List<AutomationPoint> Move(IReadOnlyList<AutomationPoint> points, int index, long tick, double value)
    {
        ArgumentNullException.ThrowIfNull(points);
        var result = points.ToList();
        if (index < 0 || index >= result.Count)
        {
            return result;
        }

        long min = index > 0 ? result[index - 1].Tick : 0;
        long max = index < result.Count - 1 ? result[index + 1].Tick : long.MaxValue;
        result[index] = new AutomationPoint(Math.Clamp(tick, min, max), ClampValue(value));
        return result;
    }

    /// <summary>
    /// startTick～endTick（両端を含む）にある点を消し、代わりに newPoints を入れた並びを返す。
    /// 線を描いたとき・つまみの動きを記録したときに使う。startTick と endTick は逆でもよい。
    /// </summary>
    public static List<AutomationPoint> ReplaceRange(IReadOnlyList<AutomationPoint> points, long startTick, long endTick, IEnumerable<AutomationPoint> newPoints)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(newPoints);
        long from = Math.Min(startTick, endTick);
        long to = Math.Max(startTick, endTick);
        var kept = points.Where(p => p.Tick < from || p.Tick > to);
        var added = newPoints.Select(p => new AutomationPoint(Math.Max(0, p.Tick), ClampValue(p.Value)));

        // 範囲の前の点 → 新しい点 → 範囲の後の点 の順にする
        return kept.Where(p => p.Tick < from)
            .Concat(added.OrderBy(p => p.Tick))
            .Concat(kept.Where(p => p.Tick > to))
            .ToList();
    }

    /// <summary>
    /// 描いた線・記録した動きの点を間引く。前後の点を結んだ直線から tolerance 以内にしか離れていない点は消す。
    /// 最初と最後の点は必ず残す。
    /// </summary>
    /// <param name="points">位置の順に並んだ点</param>
    /// <param name="tolerance">値の許容差（0以上）</param>
    public static List<AutomationPoint> Thin(IReadOnlyList<AutomationPoint> points, double tolerance)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (tolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }

        if (points.Count <= 2)
        {
            return points.ToList();
        }

        var result = new List<AutomationPoint> { points[0] };
        for (int i = 1; i < points.Count - 1; i++)
        {
            AutomationPoint prev = result[^1];
            AutomationPoint next = points[i + 1];
            AutomationPoint cur = points[i];
            double expected = next.Tick == prev.Tick
                ? prev.Value
                : prev.Value + ((next.Value - prev.Value) * (cur.Tick - prev.Tick) / (next.Tick - prev.Tick));

            // 段差（同じ位置の2点）と、直線から離れた点は残す
            if (cur.Tick == prev.Tick || cur.Tick == next.Tick || Math.Abs(cur.Value - expected) > tolerance)
            {
                result.Add(cur);
            }
        }

        result.Add(points[^1]);
        return result;
    }

    /// <summary>
    /// 指定位置の近くにある点の番号（いちばん近いもの）。なければ -1。
    /// 位置の差が tickTolerance 以下、かつ値の差が valueTolerance 以下のものが対象。
    /// </summary>
    public static int HitTest(IReadOnlyList<AutomationPoint> points, double tick, double value, double tickTolerance, double valueTolerance)
    {
        ArgumentNullException.ThrowIfNull(points);
        int best = -1;
        double bestDistance = double.MaxValue;
        for (int i = 0; i < points.Count; i++)
        {
            double dt = Math.Abs(points[i].Tick - tick);
            double dv = Math.Abs(points[i].Value - value);
            if (dt <= tickTolerance && dv <= valueTolerance)
            {
                // 位置と値のずれを、許容差を1とした割合で比べる
                double distance = (tickTolerance > 0 ? dt / tickTolerance : 0) + (valueTolerance > 0 ? dv / valueTolerance : 0);
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }
        }

        return best;
    }
}
