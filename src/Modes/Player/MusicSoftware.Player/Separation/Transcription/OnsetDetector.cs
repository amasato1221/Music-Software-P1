using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>
/// 音の立ち上がりを、周波数の帯ごとの大きさの増え方から見つける。
/// </summary>
public sealed class OnsetDetector
{
    /// <summary>FFT の長さ</summary>
    public const int FftSize = 1024;

    /// <summary>フレームの間隔（サンプル）</summary>
    public const int Hop = 256;

    private readonly int _sampleRate;

    /// <summary>作成する。</summary>
    public OnsetDetector(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        _sampleRate = sampleRate;
    }

    /// <summary>1フレームの秒数</summary>
    public double FrameSeconds => (double)Hop / _sampleRate;

    /// <summary>
    /// 帯ごとの大きさ（エネルギー）をフレームごとに求める。
    /// </summary>
    /// <param name="audio">モノラルの音</param>
    /// <param name="bands">帯（下限 Hz・上限 Hz）</param>
    /// <param name="cancel">中止</param>
    /// <returns>[帯][フレーム]</returns>
    public float[][] BandEnergies(ReadOnlySpan<float> audio, IReadOnlyList<(double Low, double High)> bands, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(bands);
        int frames = audio.Length < FftSize ? 0 : (audio.Length - FftSize) / Hop + 1;
        var result = new float[bands.Count][];
        for (int b = 0; b < bands.Count; b++)
        {
            result[b] = new float[frames];
        }

        var window = new float[FftSize];
        for (int i = 0; i < FftSize; i++)
        {
            window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / FftSize));
        }

        int bins = FftSize / 2;
        var ranges = bands.Select(b => (Low: Bin(b.Low, bins), High: Bin(b.High, bins))).ToArray();
        var real = new float[FftSize];
        var imaginary = new float[FftSize];
        for (int t = 0; t < frames; t++)
        {
            cancel.ThrowIfCancellationRequested();
            for (int i = 0; i < FftSize; i++)
            {
                real[i] = audio[t * Hop + i] * window[i];
                imaginary[i] = 0;
            }

            Fft.Transform(real, imaginary);
            for (int b = 0; b < ranges.Length; b++)
            {
                float sum = 0;
                for (int k = ranges[b].Low; k < ranges[b].High; k++)
                {
                    sum += real[k] * real[k] + imaginary[k] * imaginary[k];
                }

                result[b][t] = sum;
            }
        }

        return result;
    }

    /// <summary>
    /// 大きさの増え方（デシベルで前のフレームより増えた分）。
    /// 小さすぎる音の揺れを拾わないよう、全体の最大の <paramref name="floorRatio"/> 倍を下限にしてから比べる。
    /// </summary>
    public static float[] Rise(float[] energy, double floorRatio = 1e-3)
    {
        ArgumentNullException.ThrowIfNull(energy);
        var result = new float[energy.Length];
        float max = energy.Length == 0 ? 0 : energy.Max();
        if (max <= 0)
        {
            return result;
        }

        double floor = max * floorRatio;
        for (int t = 1; t < energy.Length; t++)
        {
            double before = Math.Max(floor, energy[t - 1]);
            double now = Math.Max(floor, energy[t]);
            result[t] = (float)Math.Max(0, 10 * Math.Log10(now / before));
        }

        return result;
    }

    /// <summary>フレームの番号を秒にする（窓の中央の位置。立ち上がりは窓の中ほどに入ったときに大きく増えるため）。</summary>
    public double FrameToSeconds(int frame) => (frame * Hop + FftSize / 2.0) / _sampleRate;

    /// <summary>
    /// 山を拾う。前後 <paramref name="radius"/> フレームでいちばん大きく、
    /// 前後 <paramref name="averageRadius"/> フレームの平均より <paramref name="delta"/> 以上大きく、
    /// 全体の最大値に対して <paramref name="threshold"/> 以上で、前の山から <paramref name="minGap"/> フレーム以上離れたもの。
    /// </summary>
    /// <returns>山のフレームと、最大値を 1 とした強さ</returns>
    public static IReadOnlyList<(int Frame, double Strength)> PickPeaks(
        float[] novelty, double threshold, double delta, int radius = 3, int averageRadius = 10, int minGap = 8)
    {
        ArgumentNullException.ThrowIfNull(novelty);
        var peaks = new List<(int, double)>();
        float max = novelty.Length == 0 ? 0 : novelty.Max();
        if (max <= 0)
        {
            return peaks;
        }

        int last = int.MinValue / 2;
        for (int t = 0; t < novelty.Length; t++)
        {
            double v = novelty[t] / max;
            if (v < threshold || t - last < minGap || !IsLocalMax(novelty, t, radius))
            {
                continue;
            }

            if (v < Average(novelty, t, averageRadius) / max + delta)
            {
                continue;
            }

            peaks.Add((t, v));
            last = t;
        }

        return peaks;
    }

    private static bool IsLocalMax(float[] data, int t, int radius)
    {
        for (int i = Math.Max(0, t - radius); i <= Math.Min(data.Length - 1, t + radius); i++)
        {
            // 同じ値が並ぶときは最初の1つだけを山とする
            if (data[i] > data[t] || (i < t && data[i] == data[t]))
            {
                return false;
            }
        }

        return true;
    }

    private static double Average(float[] data, int t, int radius)
    {
        int from = Math.Max(0, t - radius);
        int to = Math.Min(data.Length - 1, t + radius);
        double sum = 0;
        for (int i = from; i <= to; i++)
        {
            sum += data[i];
        }

        return sum / (to - from + 1);
    }

    private int Bin(double hz, int bins) => Math.Clamp((int)Math.Round(hz * FftSize / _sampleRate), 0, bins);
}
