using MusicSoftware.Audio.Music;

namespace MusicSoftware.Recorder.Tuning;

/// <summary>チューナーの表示内容。</summary>
/// <param name="Frequency">周波数 (Hz)</param>
/// <param name="Note">一番近いノート番号</param>
/// <param name="Cents">そのノートからのずれ（セント、-50～+50）</param>
public readonly record struct TunerReading(double Frequency, int Note, double Cents)
{
    /// <summary>音名（例 "A4"）</summary>
    public string NoteName => NoteUtil.ToName(Note);

    /// <summary>周波数からチューナーの表示内容を作る。</summary>
    public static TunerReading FromFrequency(double frequency)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(frequency, 0);
        double note = 69 + 12 * Math.Log2(frequency / 440.0);
        int nearest = (int)Math.Round(note);
        return new TunerReading(frequency, nearest, (note - nearest) * 100);
    }
}

/// <summary>音程の検出（正規化自己相関法 NSDF）。</summary>
public static class PitchDetector
{
    /// <summary>これより小さい音（RMS）は検出しない</summary>
    public const float SilenceRms = 0.01f;

    /// <summary>はっきりした周期とみなす相関の強さ</summary>
    public const float MinClarity = 0.6f;

    /// <summary>
    /// モノラルのサンプル列から基本周波数を求める。無音・周期がはっきりしない場合は null。
    /// </summary>
    public static double? Detect(ReadOnlySpan<float> samples, int sampleRate, double minHz = 60, double maxHz = 1500)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        if (minHz <= 0 || maxHz <= minHz)
        {
            throw new ArgumentOutOfRangeException(nameof(minHz), "周波数の範囲が正しくありません。");
        }

        int n = samples.Length;
        int minLag = Math.Max(2, (int)(sampleRate / maxHz));
        int maxLag = Math.Min(n / 2, (int)(sampleRate / minHz) + 1);
        if (maxLag <= minLag + 1)
        {
            return null;
        }

        // 直流分（マイクのオフセットなど）を取り除いてから調べる
        double mean = 0;
        foreach (float s in samples)
        {
            mean += s;
        }

        mean /= n;
        var x = new double[n];
        double energy = 0;
        for (int i = 0; i < n; i++)
        {
            x[i] = samples[i] - mean;
            energy += x[i] * x[i];
        }

        if (Math.Sqrt(energy / n) < SilenceRms)
        {
            return null;
        }

        var nsdf = new double[maxLag + 2];
        for (int lag = minLag - 1; lag <= maxLag + 1; lag++)
        {
            double acf = 0;
            double m = 0;
            for (int i = 0; i + lag < n; i++)
            {
                acf += x[i] * x[i + lag];
                m += x[i] * x[i] + x[i + lag] * x[i + lag];
            }

            // 無音でないことは確認済みなので m は 0 にならないが、念のため 0 で割らないようにする
            nsdf[lag] = 2 * acf / Math.Max(m, 1e-12);
        }

        // 一番強い山の値を求め、その 9 割以上ある最初の山（＝基本周期）を選ぶ
        double best = 0;
        for (int lag = minLag; lag <= maxLag; lag++)
        {
            best = Math.Max(best, nsdf[lag]);
        }

        if (best < MinClarity)
        {
            return null;
        }

        for (int lag = minLag; lag <= maxLag; lag++)
        {
            bool isPeak = nsdf[lag] >= nsdf[lag - 1] && nsdf[lag] >= nsdf[lag + 1];
            if (isPeak && nsdf[lag] >= best * 0.9)
            {
                // 放物線で山の頂点を補間する
                double a = nsdf[lag - 1];
                double b = nsdf[lag];
                double c = nsdf[lag + 1];
                // 山の頂点では denominator ≦ 0。平らなとき（0）は a = c なので補間量も 0 になる
                double denominator = Math.Min(a - 2 * b + c, -1e-12);
                double shift = 0.5 * (a - c) / denominator;
                return sampleRate / (lag + shift);
            }
        }

        return null;
    }
}
