using MusicSoftware.Audio.Music;

namespace MusicSoftware.Sequencer.Notation;

/// <summary>コードダイアグラムの押さえ方。</summary>
/// <param name="Frets">押さえるフレット（1弦から順。0＝開放、-1＝弾かない）</param>
public sealed record ChordShape(IReadOnlyList<int> Frets)
{
    /// <summary>ダイアグラムの一番上に描くフレット（押さえる位置が4フレット以内なら1、それ以外は押さえるいちばん低いフレット）</summary>
    public int BaseFret
    {
        get
        {
            var pressed = Frets.Where(f => f > 0).ToList();
            return pressed.Count == 0 || pressed.Max() <= 4 ? 1 : pressed.Min();
        }
    }

    /// <summary>低い弦から並べた表記（例 "x32010"。10以上は括弧付き）</summary>
    public string ToText() => string.Concat(Frets.Reverse().Select(f => f switch
    {
        < 0 => "x",
        < 10 => f.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => "(" + f.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")",
    }));
}

/// <summary>
/// コード名とチューニングから押さえ方を決める。
/// ギター標準チューニングでは定番のフォームを使い、それ以外は4フレットの幅の中で探す。
/// </summary>
public static class ChordShapeFinder
{
    /// <summary>探すフレットの上限（既定）</summary>
    public const int DefaultMaxFret = 12;

    /// <summary>押さえる指の数の上限（セーハは1本と数える）</summary>
    public const int MaxFingers = 4;

    // 定番のフォーム（低い弦→高い弦の順）
    private static readonly Dictionary<string, string> StandardForms = new()
    {
        ["C"] = "x32010",
        ["D"] = "xx0232",
        ["E"] = "022100",
        ["F"] = "133211",
        ["G"] = "320003",
        ["A"] = "x02220",
        ["Am"] = "x02210",
        ["Dm"] = "xx0231",
        ["Em"] = "022000",
        ["C7"] = "x32310",
        ["D7"] = "xx0212",
        ["E7"] = "020100",
        ["G7"] = "320001",
        ["A7"] = "x02020",
        ["B7"] = "x21202",
        ["Am7"] = "x02010",
        ["Dm7"] = "xx0211",
        ["Em7"] = "020000",
        ["CM7"] = "x32000",
        ["FM7"] = "xx3210",
    };

    /// <summary>押さえ方を求める。見つからなければ null。</summary>
    /// <param name="chord">コード</param>
    /// <param name="tuning">開放弦（1弦から順）</param>
    /// <param name="maxFret">探すフレットの上限</param>
    public static ChordShape? Find(ChordSymbol chord, IReadOnlyList<int> tuning, int maxFret = DefaultMaxFret)
    {
        ArgumentNullException.ThrowIfNull(chord);
        ArgumentNullException.ThrowIfNull(tuning);
        if (tuning.SequenceEqual(TabTunings.GuitarStandard.OpenNotes) && StandardForms.TryGetValue(chord.Name, out string? form))
        {
            return new ChordShape(form.Reverse().Select(c => c == 'x' ? -1 : c - '0').ToArray());
        }

        return Search(chord, tuning, maxFret);
    }

    /// <summary>押さえ方が、そのコードとして正しいか（構成音をすべて含み、ほかの音がなく、いちばん低い音がベース音）。</summary>
    public static bool Matches(ChordShape shape, ChordSymbol chord, IReadOnlyList<int> tuning)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(chord);
        ArgumentNullException.ThrowIfNull(tuning);
        if (shape.Frets.Count != tuning.Count)
        {
            return false;
        }

        var sounding = Enumerable.Range(0, tuning.Count).Where(i => shape.Frets[i] >= 0).Select(i => tuning[i] + shape.Frets[i]).ToList();
        if (sounding.Count == 0)
        {
            return false;
        }

        var pcs = sounding.Select(Mod12).ToHashSet();
        var tones = Tones(chord);
        return pcs.IsSubsetOf(tones)
            && Required(chord).IsSubsetOf(pcs)
            && Mod12(sounding.Min()) == (chord.Bass ?? chord.Root);
    }

    private static ChordShape? Search(ChordSymbol chord, IReadOnlyList<int> tuning, int maxFret)
    {
        HashSet<int> tones = Tones(chord);
        HashSet<int> required = Required(chord);
        int bass = chord.Bass ?? chord.Root;
        int n = tuning.Count;
        int minSounding = Math.Min(3, n);
        int[]? best = null;
        double bestScore = double.MinValue;
        var frets = new int[n];

        for (int window = 0; window + 3 <= maxFret; window++)
        {
            int low = Math.Max(1, window);
            int high = window + 3;
            Dfs(n - 1, false);

            // 低い弦（n弦）から順に決める。いったん鳴らした弦より高い弦は、すべて鳴らす
            void Dfs(int index, bool started)
            {
                if (index < 0)
                {
                    Evaluate(window);
                    return;
                }

                if (!started)
                {
                    frets[index] = -1;
                    Dfs(index - 1, false);
                }

                if (tones.Contains(Mod12(tuning[index])))
                {
                    frets[index] = 0;
                    Dfs(index - 1, true);
                }

                for (int f = low; f <= high; f++)
                {
                    if (tones.Contains(Mod12(tuning[index] + f)))
                    {
                        frets[index] = f;
                        Dfs(index - 1, true);
                    }
                }
            }
        }

        return best is null ? null : new ChordShape(best);

        void Evaluate(int window)
        {
            var sounding = Enumerable.Range(0, n).Where(i => frets[i] >= 0).ToList();
            if (sounding.Count < minSounding)
            {
                return;
            }

            int lowest = sounding.Select(i => tuning[i] + frets[i]).Min();
            if (Mod12(lowest) != bass)
            {
                return;
            }

            var pcs = sounding.Select(i => Mod12(tuning[i] + frets[i])).ToHashSet();
            if (!required.IsSubsetOf(pcs))
            {
                return;
            }

            int fingers = CountFingers(frets);
            if (fingers > MaxFingers)
            {
                return;
            }

            int open = sounding.Count(i => frets[i] == 0);
            double score = (sounding.Count * 10) - (window * 3) - (fingers * 2) + open;
            if (score > bestScore)
            {
                bestScore = score;
                best = (int[])frets.Clone();
            }
        }
    }

    /// <summary>押さえる指の数（いちばん低いフレットを2本以上の弦で押さえるときはセーハで1本と数える）。</summary>
    internal static int CountFingers(IReadOnlyList<int> frets)
    {
        var pressed = frets.Where(f => f > 0).ToList();
        if (pressed.Count == 0)
        {
            return 0;
        }

        int min = pressed.Min();
        int atMin = pressed.Count(f => f == min);
        return atMin >= 2 ? pressed.Count - atMin + 1 : pressed.Count;
    }

    private static HashSet<int> Tones(ChordSymbol chord)
    {
        var tones = chord.PitchClasses.ToHashSet();
        if (chord.Bass is int b)
        {
            tones.Add(b);
        }

        return tones;
    }

    // 4音以上のコードは5度を省いてよい
    private static HashSet<int> Required(ChordSymbol chord)
    {
        var required = Tones(chord);
        if (chord.Type.Intervals.Count >= 4 && chord.Type.Intervals.Contains(7))
        {
            required.Remove(Mod12(chord.Root + 7));
        }

        return required;
    }

    private static int Mod12(int value) => ((value % 12) + 12) % 12;
}
