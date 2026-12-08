namespace MusicSoftware.AudioEdit.Timing;

/// <summary>テンポ検出の結果。</summary>
/// <param name="Bpm">テンポ（1分あたりの拍数）</param>
/// <param name="FirstBeatSeconds">最初の拍の位置（秒、0 以上で1拍より前）</param>
/// <param name="Confidence">確からしさの目安（0～1）</param>
public sealed record TempoEstimate(double Bpm, double FirstBeatSeconds, double Confidence);

/// <summary>
/// 打点らしさの時間変化（<see cref="OnsetEnvelope"/>）の自己相関からテンポを出し、拍の位置を合わせる。
/// </summary>
public static class TempoDetector
{
    /// <summary>探すテンポの下限</summary>
    public const double MinBpm = 60;

    /// <summary>探すテンポの上限</summary>
    public const double MaxBpm = 200;

    /// <summary>判定できないときのテンポ</summary>
    public const double DefaultBpm = 120;

    /// <summary>
    /// テンポを出す。音が短すぎる・無音などで判定できないときは 120、確からしさ 0 を返す。
    /// </summary>
    public static TempoEstimate Detect(OnsetEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        IReadOnlyList<float> v = envelope.Values;
        double spv = envelope.SecondsPerValue;
        int minLag = (int)Math.Floor(60.0 / MaxBpm / spv);
        int maxLag = (int)Math.Ceiling(60.0 / MinBpm / spv);

        // 平均を引いて自己相関を取る（最低でも一番遅いテンポの2拍分が必要）
        int n = v.Count;
        if (n <= maxLag * 2 + 1)
        {
            return new TempoEstimate(DefaultBpm, 0, 0);
        }

        double mean = v.Average();
        var x = new double[n];
        double energy = 0;
        for (int i = 0; i < n; i++)
        {
            x[i] = v[i] - mean;
            energy += x[i] * x[i];
        }

        if (energy <= 0)
        {
            return new TempoEstimate(DefaultBpm, 0, 0);
        }

        double bestScore = double.NegativeInfinity;
        int bestLag = minLag;
        for (int lag = minLag; lag <= maxLag; lag++)
        {
            double score = Correlation(x, lag) + 0.5 * Correlation(x, lag * 2);

            // 人が感じやすい 120 前後を少しだけ優先する（倍・半分の取り違えを減らす）
            double bpm = 60.0 / (lag * spv);
            double octaves = Math.Log2(bpm / DefaultBpm);
            score *= Math.Exp(-0.5 * octaves * octaves / 0.8);
            if (score > bestScore)
            {
                bestScore = score;
                bestLag = lag;
            }
        }

        double period = RefinePeriod(x, bestLag);
        double phase = FindPhase(v, period);
        (phase, period) = FitBeats(v, phase, period);
        double confidence = Math.Clamp(Correlation(x, bestLag) / energy, 0, 1);
        return new TempoEstimate(60.0 / (period * spv), phase * spv, confidence);
    }

    /// <summary>0 ずらしと lag ずらしの相関（重なる数の違いを補正。lag は長さの半分以下で呼ぶ）</summary>
    private static double Correlation(double[] x, int lag)
    {
        double sum = 0;
        int count = x.Length - lag;
        for (int i = 0; i < count; i++)
        {
            sum += x[i] * x[i + lag];
        }

        return sum * x.Length / count;
    }

    /// <summary>最良のずらし幅の前後3点を放物線で結び、半端な値まで細かくする。</summary>
    internal static double RefinePeriod(double[] x, int lag)
    {
        double a = Correlation(x, lag - 1);
        double b = Correlation(x, lag);
        double c = Correlation(x, lag + 1);
        double denominator = a - 2 * b + c;
        if (denominator >= 0)
        {
            // 山になっていない（平ら・谷）ときは細かくしない
            return lag;
        }

        double offset = 0.5 * (a - c) / denominator;
        return lag + Math.Clamp(offset, -0.5, 0.5);
    }

    /// <summary>
    /// 予想した拍の近く（周期の ±15%）で一番大きい所を拍とし、拍の番号と位置に直線を当てはめて
    /// 周期と最初の拍を細かく合わせる（周期の小さな誤差が曲の後半で大きなずれになるのを防ぐ）。
    /// </summary>
    internal static (double Phase, double Period) FitBeats(IReadOnlyList<float> v, double phase, double period)
    {
        int radius = Math.Max(1, (int)(period * 0.15));
        double sumK = 0, sumP = 0, sumKK = 0, sumKP = 0;
        int count = 0;
        for (int k = 0; phase + k * period < v.Count; k++)
        {
            int center = (int)Math.Round(phase + k * period);
            int best = -1;
            float bestValue = 0;
            for (int i = Math.Max(0, center - radius); i <= Math.Min(v.Count - 1, center + radius); i++)
            {
                if (v[i] > bestValue)
                {
                    bestValue = v[i];
                    best = i;
                }
            }

            if (best >= 0)
            {
                sumK += k;
                sumP += best;
                sumKK += (double)k * k;
                sumKP += (double)k * best;
                count++;
            }
        }

        // 拍が2つ未満では直線を引けない（拍の番号は重ならないので、2つ以上なら分母は正）
        if (count < 2)
        {
            return (phase, period);
        }

        double denominator = count * sumKK - sumK * sumK;
        double fittedPeriod = (count * sumKP - sumK * sumP) / denominator;
        double fittedPhase = (sumP - fittedPeriod * sumK) / count;

        // 当てはめが大きく外れたとき（拍がほとんど見つからない等）は使わない
        if (Math.Abs(fittedPeriod - period) > period * 0.05)
        {
            return (phase, period);
        }

        // 最初の拍は 0 以上で1拍より前に
        fittedPhase %= fittedPeriod;
        if (fittedPhase < 0)
        {
            fittedPhase += fittedPeriod;
        }

        return (fittedPhase, fittedPeriod);
    }

    /// <summary>拍の位置（周期の中のずれ）を、拍の位置の値の合計が一番大きくなる所に合わせる。</summary>
    private static double FindPhase(IReadOnlyList<float> v, double period)
    {
        int steps = Math.Max(1, (int)Math.Floor(period));
        double best = double.NegativeInfinity;
        int bestPhase = 0;
        for (int phase = 0; phase < steps; phase++)
        {
            double sum = 0;
            for (double t = phase; t < v.Count; t += period)
            {
                sum += v[Math.Min((int)Math.Round(t), v.Count - 1)];
            }

            if (sum > best)
            {
                best = sum;
                bestPhase = phase;
            }
        }

        return bestPhase;
    }
}
