namespace MusicSoftware.Sequencer.Accompaniment;

/// <summary>
/// ベースのパートを作る。音域は E1～D#2（分数コードは分母の音をルートにする）。
/// <list type="bullet">
/// <item>スタイル0 ルート弾き：シンプル＝全音符（ファンク・EDM は2分音符）、ふつう＝4分音符（ロックは8分、バラードは2分）、手数多め＝8分（ファンクは16分の刻み＋オクターブ）。EDM は「ふつう」以上で裏拍の8分</item>
/// <item>スタイル1 ルートと5度：拍ごとにルートと5度を交互に。手数多めは8分で、裏拍は直前の音をくり返す</item>
/// <item>スタイル2 動きのあるライン：ルート→3度→5度→オクターブの順。次のコードの前の音は半音で寄せる（上下は乱数）</item>
/// </list>
/// </summary>
internal static class BassWriter
{
    public static void Write(Performance p)
    {
        double gate = AccompanimentGenerator.Gate(p.Genre);
        foreach (PlacedChord c in p.Chords)
        {
            int root = AccompanimentGenerator.BassNote(c.Chord.Bass ?? c.Chord.Root);
            switch (p.Style)
            {
                case 0:
                    WriteRoot(p, c, root, gate);
                    break;
                case 1:
                    WriteRootFifth(p, c, root, gate);
                    break;
                default:
                    WriteWalking(p, c, root, gate);
                    break;
            }
        }
    }

    /// <summary>ルート弾きの音の間隔。</summary>
    internal static long RootStep(Performance p) => p.Level switch
    {
        0 => p.Genre is AccompanimentGenre.Funk or AccompanimentGenre.Edm ? 2 * p.Beat : p.Bar,
        1 => p.Genre switch
        {
            AccompanimentGenre.Rock => p.Eighth,
            AccompanimentGenre.Ballad => 2 * p.Beat,
            _ => p.Beat,
        },
        _ => p.Genre == AccompanimentGenre.Funk ? p.Sixteenth : p.Eighth,
    };

    private static void WriteRoot(Performance p, PlacedChord c, int root, double gate)
    {
        long step = RootStep(p);
        if (p.Genre == AccompanimentGenre.Edm && p.Level >= 1)
        {
            // 裏拍で弾む
            foreach (long t in p.Positions(c, p.Beat, p.Eighth, includeStart: false))
            {
                p.Add(t, AccompanimentGenerator.Scale(p.Eighth, gate), root, 95);
            }

            return;
        }

        bool funky = p.Genre == AccompanimentGenre.Funk && p.Level == 2;
        foreach (long t in p.Positions(c, step))
        {
            bool onBeat = t % p.Beat == 0;
            if (funky && !onBeat && !p.Chance(0.5))
            {
                // ファンクの16分は半分ほど抜く
                continue;
            }

            // ファンクは拍の最後の16分でオクターブ上
            int note = funky && t % p.Beat == 3 * p.Sixteenth ? root + 12 : root;
            p.Add(t, AccompanimentGenerator.Scale(step, gate), note, onBeat ? 95 : 80);
        }
    }

    private static void WriteRootFifth(Performance p, PlacedChord c, int root, double gate)
    {
        int fifth = root + AccompanimentGenerator.FifthInterval(c.Chord);
        long step = p.Level switch
        {
            0 => 2 * p.Beat,
            1 => p.Beat,
            _ => p.Eighth,
        };

        int last = root;
        foreach (long t in p.Positions(c, step))
        {
            if (t % p.Beat == 0)
            {
                // 拍の頭：コードの始まりから数えて偶数拍目はルート、奇数拍目は5度
                last = ((t - c.Start) / p.Beat) % 2 == 0 ? root : fifth;
            }

            p.Add(t, AccompanimentGenerator.Scale(step, gate), last, 90);
        }
    }

    private static void WriteWalking(Performance p, PlacedChord c, int root, double gate)
    {
        int[] tones =
        {
            root,
            root + AccompanimentGenerator.ThirdInterval(c.Chord),
            root + AccompanimentGenerator.FifthInterval(c.Chord),
            root + 12,
        };
        long step = p.Level == 0 ? 2 * p.Beat : p.Beat;
        IReadOnlyList<long> positions = p.Positions(c, step);
        PlacedChord? next = p.NextChord(c);
        for (int i = 0; i < positions.Count; i++)
        {
            long t = positions[i];
            int note = tones[i % tones.Length];
            bool approach = next is not null && i == positions.Count - 1 && i > 0;
            if (approach)
            {
                // 次のコードのルートへ半音で寄せる
                int target = AccompanimentGenerator.BassNote(next!.Chord.Bass ?? next.Chord.Root);
                note = p.Random.Next(2) == 0 ? target - 1 : target + 1;
            }

            p.Add(t, AccompanimentGenerator.Scale(step, gate), note, 90);
            if (p.Level == 2 && t + p.Eighth < c.End && p.Chance(0.5))
            {
                // 手数多め：裏拍に軽くオクターブ上を足す
                p.Add(t + p.Eighth, p.Sixteenth, note + 12, 60);
            }
        }
    }
}
