using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Player.Chords;

/// <summary>
/// 音のかたまり（モノラル）から「クロマ」（12の音名 C, C#, …, B ごとの強さ）を求める。
/// FFT の各周波数を一番近い音名に足し合わせる。低すぎる音（ベースの倍音が濁る）と高すぎる音（シンバルなど）は使わない。
/// </summary>
public sealed class ChromaExtractor
{
    /// <summary>既定の FFT の長さ（48kHz で約 0.17 秒、周波数の細かさ約 5.9Hz）</summary>
    public const int DefaultFrameSize = 8192;

    /// <summary>使う周波数の下限（Hz、A1）</summary>
    public const double MinFrequency = 55;

    /// <summary>使う周波数の上限（Hz）</summary>
    public const double MaxFrequency = 4200;

    private readonly float[] _window;
    private readonly int[] _pitchClassOfBin;
    private readonly float[] _real;
    private readonly float[] _imaginary;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="frameSize">FFT の長さ（2のべき乗）</param>
    public ChromaExtractor(int sampleRate, int frameSize = DefaultFrameSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        if (!Fft.IsPowerOfTwo(frameSize))
        {
            throw new ArgumentException("FFT の長さは2のべき乗にしてください。", nameof(frameSize));
        }

        SampleRate = sampleRate;
        FrameSize = frameSize;
        _window = new float[frameSize];
        for (int i = 0; i < frameSize; i++)
        {
            _window[i] = (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / (frameSize - 1))));
        }

        _pitchClassOfBin = new int[frameSize / 2];
        double binWidth = (double)sampleRate / frameSize;
        for (int bin = 0; bin < _pitchClassOfBin.Length; bin++)
        {
            double frequency = bin * binWidth;
            _pitchClassOfBin[bin] = frequency >= MinFrequency && frequency <= MaxFrequency ? PitchClassOf(frequency) : -1;
        }

        _real = new float[frameSize];
        _imaginary = new float[frameSize];
    }

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; }

    /// <summary>FFT の長さ</summary>
    public int FrameSize { get; }

    /// <summary>周波数に一番近い音名（0=C, 1=C#, …, 9=A, 11=B）。</summary>
    public static int PitchClassOf(double frequency)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frequency);
        int midi = (int)Math.Round(69 + 12 * Math.Log2(frequency / 440.0));
        return ((midi % 12) + 12) % 12;
    }

    /// <summary>
    /// クロマを求める。短い場合は 0 で埋める。結果は最大値が 1 になるように正規化する（全部 0 ならそのまま）。
    /// </summary>
    /// <param name="mono">モノラルのサンプル</param>
    /// <param name="rms">音の大きさ（実効値。無音かどうかの判定に使う）</param>
    public float[] Compute(ReadOnlySpan<float> mono, out double rms)
    {
        int length = Math.Min(mono.Length, FrameSize);
        double sum = 0;
        Array.Clear(_imaginary);
        for (int i = 0; i < FrameSize; i++)
        {
            float value = i < length ? mono[i] : 0f;
            sum += value * value;
            _real[i] = value * _window[i];
        }

        rms = length == 0 ? 0 : Math.Sqrt(sum / length);
        Fft.Transform(_real, _imaginary);

        var chroma = new float[12];
        for (int bin = 1; bin < _pitchClassOfBin.Length; bin++)
        {
            int pc = _pitchClassOfBin[bin];
            if (pc >= 0)
            {
                chroma[pc] += MathF.Sqrt(_real[bin] * _real[bin] + _imaginary[bin] * _imaginary[bin]);
            }
        }

        float max = chroma.Max();
        if (max > 0)
        {
            for (int i = 0; i < 12; i++)
            {
                chroma[i] /= max;
            }
        }

        return chroma;
    }
}
