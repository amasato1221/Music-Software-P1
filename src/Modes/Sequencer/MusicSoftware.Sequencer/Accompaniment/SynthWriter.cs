namespace MusicSoftware.Sequencer.Accompaniment;

/// <summary>
/// シンセのパートを作る。
/// <list type="bullet">
/// <item>スタイル0 パッド：低いルート（C3～B3）＋上の和音（C4～C6）をコードの間のばす。手数多めは小節ごとに弾き直し、いちばん上の音のオクターブ上を足す</item>
/// <item>スタイル1 リズミカルなコード：2拍を16分×8 に分け、シンプル＝頭だけ、ふつう＝3-3-2、手数多め＝もっと細かく。EDM は裏拍</item>
/// <item>スタイル2 シンセベース（808風）：キックと同じ位置で、次の音までのばす低いルート（C1～B1）。手数多めは小節の最後の16分にオクターブ上（乱数）</item>
/// </list>
/// </summary>
internal static class SynthWriter
{
    /// <summary>2拍の中の16分の位置（激しさ別）</summary>
    private static readonly int[][] Cells =
    {
        new[] { 0 },
        new[] { 0, 3, 6 },
        new[] { 0, 2, 3, 5, 6 },
    };

    public static void Write(Performance p)
    {
        switch (p.Style)
        {
            case 0:
                WritePad(p);
                break;
            case 1:
                WriteStabs(p);
                break;
            default:
                Write808(p);
                break;
        }
    }

    /// <summary>リズミカルなコードの位置。</summary>
    internal static IReadOnlyList<long> StabPositions(Performance p, PlacedChord c)
    {
        if (p.Genre == AccompanimentGenre.Edm)
        {
            long step = p.Level == 0 ? 2 * p.Beat : p.Beat;
            var list = p.Positions(c, step, p.Eighth, includeStart: false).ToList();
            if (p.Level == 2)
            {
                list.AddRange(p.Positions(c, p.Beat, 3 * p.Sixteenth, includeStart: false));
            }

            return list.Order().ToArray();
        }

        // 2拍ごとの「セル」の中の16分の位置
        long cell = 2 * p.Beat;
        var set = new SortedSet<long> { c.Start };
        foreach (int sixteenth in Cells[p.Level])
        {
            foreach (long t in p.Positions(c, cell, sixteenth * p.Sixteenth, includeStart: false))
            {
                set.Add(t);
            }
        }

        return set.ToArray();
    }

    private static void WritePad(Performance p)
    {
        double center = 70;
        foreach (PlacedChord c in p.Chords)
        {
            int[] voicing = AccompanimentGenerator.Voice(c.Chord, center, 60, 84);
            center = voicing.Average();
            IReadOnlyList<long> positions = p.Level == 2 ? p.Positions(c, p.Bar) : new[] { c.Start };
            for (int i = 0; i < positions.Count; i++)
            {
                long t = positions[i];
                long length = (i + 1 < positions.Count ? positions[i + 1] : c.End) - t;
                p.Add(t, length, 48 + (c.Chord.Bass ?? c.Chord.Root), 65);
                foreach (int note in voicing)
                {
                    p.Add(t, length, note, 70);
                }

                if (p.Level == 2)
                {
                    p.Add(t, length, voicing[^1] + 12, 55);
                }
            }
        }
    }

    private static void WriteStabs(Performance p)
    {
        double center = 68;
        long length = AccompanimentGenerator.Scale(p.Sixteenth, 1.5);
        foreach (PlacedChord c in p.Chords)
        {
            int[] voicing = AccompanimentGenerator.Voice(c.Chord, center, 57, 81);
            center = voicing.Average();
            foreach (long t in StabPositions(p, c))
            {
                foreach (int note in voicing)
                {
                    p.Add(t, length, note, 85);
                }
            }
        }
    }

    private static void Write808(Performance p)
    {
        IReadOnlyList<long> kicks = DrumWriter.KickOffsets(p);
        foreach (PlacedChord c in p.Chords)
        {
            int root = 24 + (c.Chord.Bass ?? c.Chord.Root);
            var set = new SortedSet<long> { c.Start };
            foreach (long bar in p.BarStarts())
            {
                foreach (long k in kicks)
                {
                    long t = bar + k;
                    if (t > c.Start && t < c.End)
                    {
                        set.Add(t);
                    }
                }
            }

            long[] positions = set.ToArray();
            for (int i = 0; i < positions.Length; i++)
            {
                long t = positions[i];
                long end = i + 1 < positions.Length ? positions[i + 1] : c.End;
                p.Add(t, end - t, root, 100);
            }

            if (p.Level == 2)
            {
                foreach (long bar in p.BarStarts())
                {
                    long t = bar + p.Bar - p.Sixteenth;
                    if (t > c.Start && t < c.End && p.Chance(0.3))
                    {
                        p.Add(t, p.Sixteenth, root + 12, 90);
                    }
                }
            }
        }
    }
}
