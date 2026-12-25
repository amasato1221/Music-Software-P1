
namespace MusicSoftware.Player.Separation.Slicing;

/// <summary>
/// 1音の高さを、自己相関に近い方法（YIN）で見積もる。和音や雑音では分からないことがある（目安）。
/// </summary>
public static class PitchEstimator
{
    /// <summary>見積もる最も低い高さ（Hz）</summary>
    public const double LowestHz = 40;

    /// <summary>見積もる最も高い高さ（Hz）</summary>
    public const double HighestHz = 1000;

    /// <summary>周期とみなす値（YIN のしきい値。小さいほど厳しい）</summary>
    public const double Threshold = 0.15;

    /// <summary>比べる長さ（サンプル）の上限</summary>
    public const int WindowSize = 2048;

    /// <summary>
    /// 見積もる。分からなければ null。
    /// </summary>
    /// <param name="audio">モノラルの音</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <returns>MIDI ノート番号（0～127）</returns>
    public static int? EstimateMidi(ReadOnlySpan<float> audio, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        int minLag = Math.Max(2, (int)(sampleRate / HighestHz));
        int maxLag = (int)Math.Ceiling(sampleRate / LowestHz);
        int window = Math.Min(WindowSize, audio.Length - maxLag - 1);
        if (window < maxLag)
        {
            // 最も低い音の2周期分もないときは見積もらない
            return null;
        }

        // 差の二乗の和 d(τ) と、その累積平均で割った値 d'(τ)
        var normalized = new double[maxLag + 1];
        double running = 0;
        normalized[0] = 1;
        for (int lag = 1; lag <= maxLag; lag++)
        {
            double sum = 0;
            for (int i = 0; i < window; i++)
            {
                double d = audio[i] - audio[i + lag];
                sum += d * d;
            }

            running += sum;
            normalized[lag] = running <= 0 ? 1 : sum * lag / running;
        }

        for (int lag = minLag; lag <= maxLag; lag++)
        {
            if (normalized[lag] >= Threshold)
            {
                continue;
            }

            // しきい値を下回った後の谷の底を周期とする
            while (lag + 1 <= maxLag && normalized[lag + 1] < normalized[lag])
            {
                lag++;
            }

            double hz = (double)sampleRate / lag;
            int note = (int)Math.Round(69 + 12 * Math.Log2(hz / 440));
            return Math.Clamp(note, 0, 127);
        }

        return null;
    }
}
