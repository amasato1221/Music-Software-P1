namespace MusicSoftware.Player.Chords;

/// <summary>
/// フレームごとのそれらしさから、曲全体で一番自然なコードの並びを選ぶ（隠れマルコフモデルとビタビ法）。
/// 状態は候補のコード＋「コードなし」。同じコードが続きやすく（StayProbability）、
/// 変わるときは曲のキーの音階に合うコードへ変わりやすい（キーに合わないコードは OutOfKeyWeight 倍）。
/// </summary>
public sealed class ChordDecoder
{
    /// <summary>既定の同じコードが次のフレームも続く確率（約 0.09 秒ごと。平均で約 2 秒続く）</summary>
    public const double DefaultStayProbability = 0.96;

    /// <summary>既定の、キーに合わないコードへの変わりやすさ（キーに合うコードを 1 として）</summary>
    public const double DefaultOutOfKeyWeight = 0.3;

    /// <summary>既定のそれらしさの差の効き方（対数確率 = 鋭さ × それらしさ）</summary>
    public const double DefaultSharpness = 15;

    /// <summary>作成する。</summary>
    public ChordDecoder(double stayProbability = DefaultStayProbability, double outOfKeyWeight = DefaultOutOfKeyWeight, double sharpness = DefaultSharpness)
    {
        if (stayProbability <= 0 || stayProbability >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(stayProbability), "0 より大きく 1 より小さくしてください。");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outOfKeyWeight);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sharpness);
        StayProbability = stayProbability;
        OutOfKeyWeight = outOfKeyWeight;
        Sharpness = sharpness;
    }

    /// <summary>同じコードが続く確率</summary>
    public double StayProbability { get; }

    /// <summary>キーに合わないコードへの変わりやすさ</summary>
    public double OutOfKeyWeight { get; }

    /// <summary>それらしさの差の効き方</summary>
    public double Sharpness { get; }

    /// <summary>候補がキーの音階に収まるか（キーが null ならすべて収まる扱い）。</summary>
    public static bool FitsKey(ChordCandidate candidate, MusicalKey? key)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return key is null || candidate.PitchClasses.All(key.Contains);
    }

    /// <summary>
    /// 並びを求める。結果はフレームごとの候補の番号（コードなしは -1）。
    /// </summary>
    /// <param name="scores">scores[フレーム][候補] のそれらしさ</param>
    /// <param name="silent">そのフレームが無音か（無音ならコードなしに強く寄せる）</param>
    /// <param name="candidates">候補</param>
    /// <param name="key">曲のキー（不明なら null）</param>
    /// <param name="noChordScore">コードなしのそれらしさ（これより低いコードしかなければコードなしになりやすい）</param>
    /// <param name="cancellationToken">中断</param>
    public int[] Decode(IReadOnlyList<double[]> scores, IReadOnlyList<bool> silent, IReadOnlyList<ChordCandidate> candidates, MusicalKey? key, double noChordScore, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(silent);
        ArgumentNullException.ThrowIfNull(candidates);
        if (silent.Count != scores.Count)
        {
            throw new ArgumentException("無音の印の数がフレームの数と違います。", nameof(silent));
        }

        int frames = scores.Count;
        int chords = candidates.Count;
        int states = chords + 1;   // 最後がコードなし
        if (frames == 0)
        {
            return [];
        }

        foreach (double[] row in scores)
        {
            if (row is null || row.Length != chords)
            {
                throw new ArgumentException("それらしさの数が候補の数と違います。", nameof(scores));
            }
        }

        // 変わる先の重み（キーに合うか）。コードなしはキーに合うコードと同じ
        var target = new double[states];
        double totalWeight = 0;
        for (int s = 0; s < states; s++)
        {
            target[s] = s == chords || FitsKey(candidates[s], key) ? 1 : OutOfKeyWeight;
            totalWeight += target[s];
        }

        double logStay = Math.Log(StayProbability);
        var logSwitch = new double[states];
        for (int s = 0; s < states; s++)
        {
            logSwitch[s] = Math.Log((1 - StayProbability) * target[s] / totalWeight);
        }

        var previous = new double[states];
        var current = new double[states];
        var back = new int[frames][];
        for (int s = 0; s < states; s++)
        {
            previous[s] = Emission(scores[0], silent[0], s, chords, noChordScore) + Math.Log(target[s] / totalWeight);
        }

        for (int t = 1; t < frames; t++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 一番良い前の状態と2番目（自分自身から変わることはないため）
            int best1 = 0, best2 = -1;
            for (int s = 1; s < states; s++)
            {
                if (previous[s] > previous[best1])
                {
                    best2 = best1;
                    best1 = s;
                }
                else if (best2 < 0 || previous[s] > previous[best2])
                {
                    best2 = s;
                }
            }

            back[t] = new int[states];
            for (int s = 0; s < states; s++)
            {
                int from = best1 != s ? best1 : best2;
                double stay = previous[s] + logStay;
                double change = from >= 0 ? previous[from] + logSwitch[s] : double.NegativeInfinity;
                if (stay >= change)
                {
                    current[s] = stay;
                    back[t][s] = s;
                }
                else
                {
                    current[s] = change;
                    back[t][s] = from;
                }

                current[s] += Emission(scores[t], silent[t], s, chords, noChordScore);
            }

            (previous, current) = (current, previous);
        }

        int state = 0;
        for (int s = 1; s < states; s++)
        {
            if (previous[s] > previous[state])
            {
                state = s;
            }
        }

        var result = new int[frames];
        for (int t = frames - 1; t >= 0; t--)
        {
            result[t] = state == chords ? -1 : state;
            if (t > 0)
            {
                state = back[t][state];
            }
        }

        return result;
    }

    private double Emission(double[] scores, bool silent, int state, int chords, double noChordScore)
    {
        if (silent)
        {
            // 無音ならコードなしにほぼ決める
            return state == chords ? 0 : -1000;
        }

        return Sharpness * (state == chords ? noChordScore : scores[state]);
    }
}
