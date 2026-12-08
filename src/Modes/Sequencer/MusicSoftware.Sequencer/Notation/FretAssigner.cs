using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Notation;

/// <summary>TAB譜の位置（弦とフレット）。</summary>
/// <param name="StringNumber">弦（1＝1弦）</param>
/// <param name="Fret">フレット（0＝開放）</param>
public readonly record struct FretPosition(int StringNumber, int Fret);

/// <summary>
/// ノートを弦とフレットに割り当てる。
/// 同時に鳴る音は別々の弦にし、押さえる幅（いちばん低いフレットと高いフレットの差）と、
/// 前の音からの手の移動が小さい組み合わせを選ぶ。弦の指定（<see cref="NoteEvent.TabString"/>）があれば優先する。
/// </summary>
public static class FretAssigner
{
    /// <summary>フレットの上限（既定）</summary>
    public const int DefaultMaxFret = 24;

    private const double UnassignedCost = 1000;

    private const double IgnoredStringCost = 500;

    /// <summary>その弦で弾くときのフレット。弾けなければ null。</summary>
    /// <param name="note">ノート番号</param>
    /// <param name="tuning">開放弦（1弦から順）</param>
    /// <param name="stringNumber">弦（1＝1弦）</param>
    /// <param name="maxFret">フレットの上限</param>
    public static int? FretOn(int note, IReadOnlyList<int> tuning, int stringNumber, int maxFret = DefaultMaxFret)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        if (stringNumber < 1 || stringNumber > tuning.Count)
        {
            return null;
        }

        int fret = note - tuning[stringNumber - 1];
        return fret >= 0 && fret <= maxFret ? fret : null;
    }

    /// <summary>
    /// ノートを割り当てる。弾けない音（音域の外、同時に鳴る音が弦の数より多い）は結果に入らない。
    /// </summary>
    /// <param name="notes">ノート</param>
    /// <param name="tuning">開放弦（1弦から順）</param>
    /// <param name="timeOf">同時に鳴るとみなす位置（null ならノートの開始位置）</param>
    /// <param name="maxFret">フレットの上限</param>
    public static Dictionary<NoteEvent, FretPosition> Assign(
        IEnumerable<NoteEvent> notes,
        IReadOnlyList<int> tuning,
        Func<NoteEvent, long>? timeOf = null,
        int maxFret = DefaultMaxFret)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(tuning);
        timeOf ??= n => n.StartTick;
        var result = new Dictionary<NoteEvent, FretPosition>();
        double? hand = null;
        foreach (var group in notes.GroupBy(timeOf).OrderBy(g => g.Key))
        {
            NoteEvent[] chord = group.OrderByDescending(n => n.Note).ThenBy(n => n.StartTick).ToArray();
            FretPosition?[] best = Solve(chord, tuning, maxFret, hand);
            var fretted = new List<int>();
            for (int i = 0; i < chord.Length; i++)
            {
                if (best[i] is FretPosition pos)
                {
                    result[chord[i]] = pos;
                    if (pos.Fret > 0)
                    {
                        fretted.Add(pos.Fret);
                    }
                }
            }

            if (fretted.Count > 0)
            {
                hand = fretted.Average();
            }
        }

        return result;
    }

    private static FretPosition?[] Solve(NoteEvent[] chord, IReadOnlyList<int> tuning, int maxFret, double? hand)
    {
        // 音ごとの候補（弦の指定があり弾けるなら、その弦だけ）
        var options = new List<FretPosition>[chord.Length];
        var wanted = new int?[chord.Length];
        for (int i = 0; i < chord.Length; i++)
        {
            var all = new List<FretPosition>();
            for (int s = 1; s <= tuning.Count; s++)
            {
                if (FretOn(chord[i].Note, tuning, s, maxFret) is int fret)
                {
                    all.Add(new FretPosition(s, fret));
                }
            }

            // 指定の弦を先に試す（ほかの音と弦が重なったときは、指定以外の弦も使う）
            int? preferred = chord[i].TabString;
            options[i] = all.OrderBy(p => p.StringNumber == preferred ? 0 : 1).ToList();
            wanted[i] = all.Any(p => p.StringNumber == preferred) ? preferred : null;
        }

        var current = new FretPosition?[chord.Length];
        var best = new FretPosition?[chord.Length];
        double bestCost = double.MaxValue;
        Search(0, 0, 0);
        return best;

        void Search(int index, int usedStrings, int unassigned)
        {
            // 割り当てられない音の数だけで、すでに見つけたものより悪ければ打ち切る
            if (unassigned * UnassignedCost > bestCost)
            {
                return;
            }

            if (index == chord.Length)
            {
                double cost = Cost(current, wanted, hand);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    Array.Copy(current, best, current.Length);
                }

                return;
            }

            foreach (FretPosition option in options[index])
            {
                int bit = 1 << option.StringNumber;
                if ((usedStrings & bit) == 0)
                {
                    current[index] = option;
                    Search(index + 1, usedStrings | bit, unassigned);
                }
            }

            // 割り当てない（弦が足りない・弾けない音）
            current[index] = null;
            Search(index + 1, usedStrings, unassigned + 1);
        }
    }

    /// <summary>組み合わせの悪さ（小さいほど良い）。</summary>
    /// <param name="positions">音ごとの位置（割り当てなければ null）</param>
    /// <param name="wanted">音ごとの指定の弦（指定がない、またはその弦で弾けなければ null）</param>
    /// <param name="hand">前の音の手の位置（フレットの平均。まだなければ null）</param>
    internal static double Cost(IReadOnlyList<FretPosition?> positions, IReadOnlyList<int?> wanted, double? hand)
    {
        int unassigned = positions.Count(p => p is null);
        int ignored = Enumerable.Range(0, positions.Count).Count(i => wanted[i] is int w && positions[i] is FretPosition p && p.StringNumber != w);
        var fretted = positions.Where(p => p is { Fret: > 0 }).Select(p => p!.Value.Fret).ToList();
        double cost = (unassigned * UnassignedCost) + (ignored * IgnoredStringCost);
        if (fretted.Count > 0)
        {
            cost += (fretted.Max() - fretted.Min()) * 2.0;
            cost += fretted.Sum() * 0.05;
            if (hand is double h)
            {
                cost += Math.Abs(fretted.Average() - h);
            }
        }

        return cost;
    }
}
