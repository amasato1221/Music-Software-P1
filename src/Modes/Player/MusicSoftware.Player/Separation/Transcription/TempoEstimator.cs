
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
    /// <returns>BPM（小数第2位に丸める。細かい値と拍の位置は <see cref="BeatGridEstimator.Fit"/> で求める）。音がほとんどないときは <see cref="DefaultTempo"/></returns>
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

        // 周期が整数のフレームにならないときに山が2つに割れないよう、少しならす
        double[] smooth = Smooth(novelty);
        double mean = smooth.Average();
        var centered = smooth.Select(v => v - mean).ToArray();
        double energy = centered.Sum(v => v * v);
        if (energy <= 1e-12)
        {
            return DefaultTempo;
        }

        int lowest = Math.Max(1, minLag);
        int bestLag = -1;
        double best = 0;
        var scores = new double[maxLag + 1];
        for (int lag = lowest; lag <= maxLag; lag++)
        {
            double sum = 0;
            for (int t = lag; t < centered.Length; t++)
            {
                sum += centered[t] * centered[t - lag];
            }

            double bpm = 60 / (lag * frameSeconds);
            double weight = Math.Exp(-0.5 * Math.Pow(Math.Log2(bpm / DefaultTempo), 2));
            scores[lag] = sum / energy * weight;
            if (scores[lag] > best)
            {
                best = scores[lag];
                bestLag = lag;
            }
        }

        if (bestLag < 0)
        {
            return DefaultTempo;
        }

        // 範囲の内側の山なら、前後の値（どちらも山より小さい）で山の位置を細かく求める
        double refined = bestLag;
        if (bestLag > lowest && bestLag < maxLag)
        {
            double a = scores[bestLag - 1];
            double b = scores[bestLag];
            double c = scores[bestLag + 1];
            refined = bestLag + 0.5 * (a - c) / (a - 2 * b + c);
        }

        return Math.Round(Math.Clamp(60 / (refined * frameSeconds), MinTempo, MaxTempo), 2);
    }

    /// <summary>前後2フレームで重み 1・2・3・2・1 の平均をとる（端は届く範囲だけ）。</summary>
    internal static double[] Smooth(IReadOnlyList<float> data)
    {
        double[] weights = [1, 2, 3, 2, 1];
        var result = new double[data.Count];
        for (int t = 0; t < data.Count; t++)
        {
            double sum = 0;
            double total = 0;
            for (int k = -2; k <= 2; k++)
            {
                int i = t + k;
                if (i >= 0 && i < data.Count)
                {
                    sum += data[i] * weights[k + 2];
                    total += weights[k + 2];
                }
            }

            result[t] = sum / total;
        }

        return result;
    }
}
