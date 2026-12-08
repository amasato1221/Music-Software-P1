namespace MusicSoftware.Sequencer.Accompaniment;

/// <summary>
/// 鍵盤のパートを作る。和音は G3～G5 の間で、前のコードから滑らかにつながる転回形を選ぶ。
/// <list type="bullet">
/// <item>スタイル0 白玉：シンプル＝コードの間のばす、ふつう＝小節ごとに弾き直す、手数多め＝半小節ごと＋左手でルート</item>
/// <item>スタイル1 刻み：ジャンルと激しさで間隔を変える。ファンクは16分を間引き、EDM は裏拍</item>
/// <item>スタイル2 アルペジオ：構成音を下から順に（手数多めは上って下りる）。シンプル＝4分、ふつう＝8分、手数多め＝16分（バラードは1段ゆっくり）</item>
/// </list>
/// </summary>
internal static class KeysWriter
{
    /// <summary>和音の下限（G3）</summary>
    internal const int Low = 55;

    /// <summary>和音の上限（G5）</summary>
    internal const int High = 79;

    /// <summary>最初の和音の平均の高さの目安（F#4）</summary>
    internal const double StartCenter = 66;

    public static void Write(Performance p)
    {
        double center = StartCenter;
        foreach (PlacedChord c in p.Chords)
        {
            int[] voicing = AccompanimentGenerator.Voice(c.Chord, center, Low, High);
            center = voicing.Average();
            switch (p.Style)
            {
                case 0:
                    WriteHold(p, c, voicing);
                    break;
                case 1:
                    WriteComp(p, c, voicing);
                    break;
                default:
                    WriteArpeggio(p, c, voicing);
                    break;
            }
        }
    }

    /// <summary>刻みの位置。</summary>
    internal static IReadOnlyList<long> CompPositions(Performance p, PlacedChord c)
    {
        switch (p.Genre)
        {
            case AccompanimentGenre.Edm:
                // 裏拍。手数多めは16分の裏も
                var edm = p.Positions(c, p.Beat, p.Eighth, includeStart: false).ToList();
                if (p.Level == 2)
                {
                    edm.AddRange(p.Positions(c, p.Beat, 3 * p.Sixteenth, includeStart: false));
                }

                return edm.Order().ToArray();
            case AccompanimentGenre.Funk:
                if (p.Level == 0)
                {
                    return p.Positions(c, p.Beat, p.Eighth, includeStart: false);
                }

                double keep = p.Level == 1 ? 0.5 : 0.7;
                return p.Positions(c, p.Sixteenth).Where(t => t % p.Beat == 0 || p.Chance(keep)).ToArray();
            default:
                return p.Positions(c, CompStep(p));
        }
    }

    /// <summary>刻みの間隔（ポップ・ロック・バラード）。</summary>
    internal static long CompStep(Performance p) => (p.Genre, p.Level) switch
    {
        (AccompanimentGenre.Rock, 0) => p.Beat,
        (AccompanimentGenre.Rock, _) => p.Eighth,
        (AccompanimentGenre.Ballad, 0) => p.Bar,
        (AccompanimentGenre.Ballad, 1) => 2 * p.Beat,
        (AccompanimentGenre.Ballad, _) => p.Beat,
        (_, 0) => 2 * p.Beat,
        (_, 1) => p.Beat,
        _ => p.Eighth,
    };

    private static void WriteHold(Performance p, PlacedChord c, int[] voicing)
    {
        // シンプルは弾き直さない
        IReadOnlyList<long> positions = p.Level switch
        {
            0 => new[] { c.Start },
            1 => p.Positions(c, p.Bar),
            _ => p.Positions(c, Math.Max(1, p.Bar / 2)),
        };
        for (int i = 0; i < positions.Count; i++)
        {
            long t = positions[i];
            long end = i + 1 < positions.Count ? positions[i + 1] : c.End;
            foreach (int note in voicing)
            {
                p.Add(t, end - t, note, 75);
            }

            if (p.Level == 2)
            {
                // 左手でルート（C3～B3）
                p.Add(t, end - t, 48 + (c.Chord.Bass ?? c.Chord.Root), 70);
            }
        }
    }

    private static void WriteComp(Performance p, PlacedChord c, int[] voicing)
    {
        long length = p.Genre == AccompanimentGenre.Funk ? p.Sixteenth : AccompanimentGenerator.Scale(CompStep(p), 0.6);
        foreach (long t in CompPositions(p, c))
        {
            int velocity = t % p.Beat == 0 ? 85 : 70;
            foreach (int note in voicing)
            {
                p.Add(t, length, note, velocity);
            }
        }
    }

    private static void WriteArpeggio(Performance p, PlacedChord c, int[] voicing)
    {
        int level = p.Genre == AccompanimentGenre.Ballad ? Math.Max(0, p.Level - 1) : p.Level;
        long step = level switch
        {
            0 => p.Beat,
            1 => p.Eighth,
            _ => p.Sixteenth,
        };

        // 上の主音を足して上る。手数多めは下りも（両端はくり返さない）
        var up = voicing.Append(voicing[0] + 12).ToList();
        List<int> pattern = p.Level == 2 ? up.Concat(Enumerable.Reverse(up).Skip(1).SkipLast(1)).ToList() : up;
        IReadOnlyList<long> positions = p.Positions(c, step);
        for (int i = 0; i < positions.Count; i++)
        {
            p.Add(positions[i], step, pattern[i % pattern.Count], i % pattern.Count == 0 ? 80 : 68);
        }
    }
}
