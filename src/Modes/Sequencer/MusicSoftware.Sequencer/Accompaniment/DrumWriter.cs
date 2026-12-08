namespace MusicSoftware.Sequencer.Accompaniment;

/// <summary>ドラムの音番号（一般的な MIDI のドラムの割り当て。チャンネル10）。</summary>
public static class GmDrum
{
    /// <summary>キック</summary>
    public const int Kick = 36;

    /// <summary>サイドスティック</summary>
    public const int SideStick = 37;

    /// <summary>スネア</summary>
    public const int Snare = 38;

    /// <summary>クラップ</summary>
    public const int Clap = 39;

    /// <summary>フロアタム</summary>
    public const int TomFloor = 43;

    /// <summary>クローズドハイハット</summary>
    public const int ClosedHat = 42;

    /// <summary>ロータム</summary>
    public const int TomLow = 45;

    /// <summary>オープンハイハット</summary>
    public const int OpenHat = 46;

    /// <summary>ミッドタム</summary>
    public const int TomMid = 47;

    /// <summary>クラッシュシンバル</summary>
    public const int Crash = 49;

    /// <summary>ハイタム</summary>
    public const int TomHigh = 50;

    /// <summary>ライドシンバル</summary>
    public const int Ride = 51;
}

/// <summary>
/// ドラムのパートを作る。
/// <list type="bullet">
/// <item>スタイル：0=基本のビート（ジャンルごとのキック）、1=ハーフタイム（スネアは3拍目だけ）、2=4つ打ち（キックを毎拍）</item>
/// <item>4小節ごとにクラッシュ（ロックは常に、ほかは激しさ「ふつう」以上）</item>
/// <item>激しさ「ふつう」以上で4小節目の最後の拍をフィルにする（スネアの連打かタムまわし。乱数で選ぶ）</item>
/// <item>激しさ「手数多め」で、ポップ・ロック・ファンクにゴーストノート（ファンクは「ふつう」から）</item>
/// </list>
/// </summary>
internal static class DrumWriter
{
    private static readonly int[] Toms = { GmDrum.TomHigh, GmDrum.TomHigh, GmDrum.TomMid, GmDrum.TomMid, GmDrum.TomLow, GmDrum.TomLow, GmDrum.TomFloor, GmDrum.TomFloor };

    public static void Write(Performance p)
    {
        IReadOnlyList<long> kicks = KickOffsets(p);
        IReadOnlyList<long> snares = SnareOffsets(p);
        int barIndex = 0;
        foreach (long bar in p.BarStarts())
        {
            // フィルは最後の1拍（1拍しかない小節では使わない）
            bool fill = p.Level >= 1 && barIndex % 4 == 3 && p.Numerator > 1;
            long fillFrom = fill ? p.Bar - p.Beat : p.Bar;
            if (barIndex % 4 == 0 && (p.Level >= 1 || p.Genre == AccompanimentGenre.Rock))
            {
                p.Add(bar, p.Beat, GmDrum.Crash, 100);
            }

            foreach (long t in kicks.Where(t => t < fillFrom))
            {
                p.Add(bar + t, p.Sixteenth, GmDrum.Kick, 100);
            }

            foreach (long t in snares.Where(t => t < fillFrom))
            {
                p.Add(bar + t, p.Sixteenth, SnareSound(p), 95);
                if (p.Genre == AccompanimentGenre.Edm && p.Level == 2)
                {
                    // EDM の「手数多め」はクラップにスネアを重ねる
                    p.Add(bar + t, p.Sixteenth, GmDrum.Snare, 80);
                }
            }

            WriteHats(p, bar, fillFrom);
            WriteGhosts(p, bar, fillFrom, snares);
            if (fill)
            {
                WriteFill(p, bar + fillFrom, bar + p.Bar);
            }

            barIndex++;
        }
    }

    /// <summary>キックの位置（小節の頭から。小節に収まるものだけ、昇順）。シンセベース（808風）でも使う。</summary>
    internal static IReadOnlyList<long> KickOffsets(Performance p)
    {
        var list = new List<long>();
        if (p.Genre == AccompanimentGenre.Edm || (p.Settings.Part == SessionPart.Drums && p.Style == 2))
        {
            // 4つ打ち
            for (int b = 0; b < p.Numerator; b++)
            {
                list.Add(b * p.Beat);
            }

            return list;
        }

        list.Add(0);
        switch (p.Genre)
        {
            case AccompanimentGenre.Rock:
                list.Add(2 * p.Beat);
                AddIf(list, p.Level >= 1, p.Beat + p.Eighth);
                AddIf(list, p.Level >= 2, (2 * p.Beat) + p.Eighth);
                break;
            case AccompanimentGenre.Ballad:
                AddIf(list, p.Level >= 1, (2 * p.Beat) + p.Eighth);
                break;
            case AccompanimentGenre.Funk:
                list.Add(3 * p.Sixteenth);
                list.Add((2 * p.Beat) + p.Eighth);
                AddIf(list, p.Level >= 2, (3 * p.Beat) + p.Sixteenth);
                break;
            default:
                // ポップ
                list.Add(2 * p.Beat);
                AddIf(list, p.Level >= 1, p.Beat + p.Eighth);
                AddIf(list, p.Level >= 2, (3 * p.Beat) + p.Eighth);
                break;
        }

        IReadOnlyList<long> snares = p.Settings.Part == SessionPart.Drums && p.Style == 1 ? SnareOffsets(p) : Array.Empty<long>();
        return list.Where(t => t < p.Bar && !snares.Contains(t)).Distinct().Order().ToArray();
    }

    /// <summary>スネアの位置（ハーフタイムは3拍目、ほかは2・4拍目のような偶数拍）。</summary>
    internal static IReadOnlyList<long> SnareOffsets(Performance p)
    {
        if (p.Style == 1)
        {
            long half = p.Numerator >= 3 ? 2 * p.Beat : p.Beat;
            return half < p.Bar ? new[] { half } : Array.Empty<long>();
        }

        var list = new List<long>();
        for (int b = 1; b < p.Numerator; b += 2)
        {
            list.Add(b * p.Beat);
        }

        return list;
    }

    private static int SnareSound(Performance p) => p.Genre switch
    {
        AccompanimentGenre.Edm => GmDrum.Clap,
        AccompanimentGenre.Ballad when p.Level == 0 => GmDrum.SideStick,
        _ => GmDrum.Snare,
    };

    private static void WriteHats(Performance p, long bar, long fillFrom)
    {
        long step = p.Genre == AccompanimentGenre.Funk ? p.Sixteenth : p.Eighth;
        if (p.Level == 0)
        {
            step *= 2;
        }
        else if (p.Level == 2 && p.Genre is AccompanimentGenre.Pop or AccompanimentGenre.Edm)
        {
            step = p.Sixteenth;
        }

        int hat = p.Genre == AccompanimentGenre.Ballad && p.Level == 0 ? GmDrum.Ride : GmDrum.ClosedHat;
        bool edm = p.Genre == AccompanimentGenre.Edm;
        for (long t = 0; t < fillFrom; t += step)
        {
            bool offbeat = t % p.Beat == p.Eighth;
            if (edm && offbeat)
            {
                // EDM の裏拍はオープンハイハット（下で書く）
                continue;
            }

            p.Add(bar + t, p.Sixteenth, hat, t % p.Beat == 0 ? 80 : 60);
        }

        if (edm)
        {
            for (long t = p.Eighth; t < fillFrom; t += p.Beat)
            {
                p.Add(bar + t, p.Eighth, GmDrum.OpenHat, 70);
            }
        }
    }

    private static void WriteGhosts(Performance p, long bar, long fillFrom, IReadOnlyList<long> snares)
    {
        bool funk = p.Genre == AccompanimentGenre.Funk && p.Level >= 1;
        bool busy = p.Level == 2 && p.Genre is AccompanimentGenre.Pop or AccompanimentGenre.Rock;
        if (!funk && !busy)
        {
            return;
        }

        for (long t = p.Sixteenth; t < fillFrom; t += p.Sixteenth)
        {
            // 拍の頭とスネアの位置には入れない
            if (t % p.Beat != 0 && !snares.Contains(t) && p.Chance(0.25))
            {
                p.Add(bar + t, p.Sixteenth, GmDrum.Snare, 30);
            }
        }
    }

    private static void WriteFill(Performance p, long from, long to)
    {
        long step = p.Level == 2 ? p.Sixteenth : p.Eighth;
        bool toms = p.Random.Next(2) == 1;
        int count = (int)Math.Max(1, (to - from) / step);
        for (int i = 0; i < count; i++)
        {
            long t = from + (i * step);
            int note = toms ? Toms[i * Toms.Length / count] : GmDrum.Snare;

            // だんだん強く
            p.Add(t, step, note, 60 + (40 * i / count));
        }
    }

    private static void AddIf(List<long> list, bool condition, long value)
    {
        if (condition)
        {
            list.Add(value);
        }
    }
}
