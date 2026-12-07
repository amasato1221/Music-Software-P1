namespace MusicSoftware.Audio.Dsp;

/// <summary>
/// 音声サンプルからスペクトラム表示用の棒グラフの値（0～1）を計算する。
/// 周波数軸は対数（20Hz～20kHz）で区切る。
/// </summary>
public sealed class SpectrumAnalyzer
{
    private const double MinFrequency = 20;
    private const double MaxFrequency = 20000;
    private const double FloorDb = -80;

    private readonly float[] _window;

    /// <summary>解析器を作成する。</summary>
    /// <param name="fftSize">FFTの長さ（2のべき乗）</param>
    /// <param name="barCount">棒の本数</param>
    public SpectrumAnalyzer(int fftSize = 2048, int barCount = 32)
    {
        if (!Fft.IsPowerOfTwo(fftSize))
        {
            throw new ArgumentException("FFTの長さは2のべき乗にしてください。", nameof(fftSize));
        }

        if (barCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(barCount));
        }

        FftSize = fftSize;
        BarCount = barCount;

        // ハン窓（端の不連続による誤差を減らす）
        _window = new float[fftSize];
        for (int i = 0; i < fftSize; i++)
        {
            _window[i] = (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / (fftSize - 1))));
        }
    }

    /// <summary>FFTの長さ</summary>
    public int FftSize { get; }

    /// <summary>棒の本数</summary>
    public int BarCount { get; }

    /// <summary>
    /// モノラルのサンプル列から棒グラフの値を計算する。サンプルが FftSize より短い場合は 0 で埋める。
    /// </summary>
    public float[] ComputeBars(IReadOnlyList<float> samples, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        var real = new float[FftSize];
        var imaginary = new float[FftSize];
        int length = Math.Min(samples.Count, FftSize);
        for (int i = 0; i < length; i++)
        {
            real[i] = samples[i] * _window[i];
        }

        Fft.Transform(real, imaginary);

        int binCount = FftSize / 2;
        double binWidth = (double)sampleRate / FftSize;
        double maxFrequency = Math.Min(MaxFrequency, sampleRate / 2.0);
        var bars = new float[BarCount];
        double ratio = Math.Pow(maxFrequency / MinFrequency, 1.0 / BarCount);

        for (int bar = 0; bar < BarCount; bar++)
        {
            double lowFrequency = MinFrequency * Math.Pow(ratio, bar);
            double highFrequency = lowFrequency * ratio;
            int low = Math.Clamp((int)(lowFrequency / binWidth), 1, binCount - 1);
            int high = Math.Clamp((int)Math.Ceiling(highFrequency / binWidth), low + 1, binCount);

            double peak = 0;
            for (int bin = low; bin < high; bin++)
            {
                double magnitude = Math.Sqrt(real[bin] * real[bin] + imaginary[bin] * imaginary[bin]) * 4 / FftSize;
                if (magnitude > peak)
                {
                    peak = magnitude;
                }
            }

            double db = peak > 0 ? 20 * Math.Log10(peak) : FloorDb;
            bars[bar] = (float)Math.Clamp((db - FloorDb) / -FloorDb, 0, 1);
        }

        return bars;
    }
}
