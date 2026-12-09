namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>
/// 立ち上がりの強さの並びから、テンポ（BPM）を見積もる（自己相関。120 BPM 付近を少し優先する）。
/// </summary>
public static class TempoEstimator
{
    /// <summary>見積もれなかったときのテンポ</summary>
    public const double DefaultTempo = 120;

    /// <summary>探すいちばん遅いテンポ</summary>
    public const double MinTempo = 60;

    /// <summary>探すいちばん速いテンポ</summary>
    public const double MaxTempo = 200;

    /// <summary>
    /// 見積もる。
    /// </summary>
    /// <param name="novelty">立ち上がりの強さ（フレームごと）</param>
    /// <param name="frameSeconds">1フレームの秒数</param>
    /// <returns>BPM（整数に丸める）。音がほとんどないときは <see cref="DefaultTempo"/></returns>
    public static double Estimate(IReadOnlyList<float> novelty, double frameSeconds)
    {
        ArgumentNullException.ThrowIfNull(novelty);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameSeconds);
        int minLag = (int)Math.Floor(60 / MaxTempo / frameSeconds);
        int maxLag = (int)Math.Ceiling(60 / MinTempo / frameSeconds);
        if (novelty.Count <= maxLag * 2)
        {
            return DefaultTempo;
        }

        double mean = novelty.Average();
        var centered = novelty.Select(v => v - mean).ToArray();
        double energy = centered.Sum(v => v * v);
        if (energy <= 1e-12)
        {
            return DefaultTempo;
        }

        int bestLag = -1;
        double best = 0;
        var scores = new double[maxLag + 2];
        for (int lag = Math.Max(1, minLag); lag <= maxLag + 1; lag++)
        {
            double sum = 0;
            for (int t = lag; t < centered.Length; t++)
            {
                sum += centered[t] * centered[t - lag];
            }

            double bpm = 60 / (lag * frameSeconds);
            double weight = Math.Exp(-0.5 * Math.Pow(Math.Log2(bpm / DefaultTempo), 2));
            scores[lag] = sum / energy * weight;
            if (lag <= maxLag && scores[lag] > best)
            {
                best = scores[lag];
                bestLag = lag;
            }
        }

        if (bestLag < 0)
        {
            return DefaultTempo;
        }

        // 前後の値で山の位置を細かく求める
        double refined = bestLag;
        if (bestLag > minLag && bestLag > 1)
        {
            double a = scores[bestLag - 1];
            double b = scores[bestLag];
            double c = scores[bestLag + 1];
            double denominator = a - 2 * b + c;
            if (denominator < 0)
            {
                refined = bestLag + 0.5 * (a - c) / denominator;
            }
        }

        return Math.Round(Math.Clamp(60 / (refined * frameSeconds), MinTempo, MaxTempo));
    }
}
