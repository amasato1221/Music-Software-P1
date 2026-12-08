using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>エフェクトのテスト用の音の作り方。</summary>
public static class TestAudio
{
    /// <summary>サイン波（インターリーブ、全チャンネル同じ）</summary>
    public static float[] Sine(double frequency, int sampleRate, int frames, int channels = 1, float amplitude = 0.5f)
    {
        var result = new float[frames * channels];
        for (int f = 0; f < frames; f++)
        {
            float v = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * f / sampleRate));
            for (int ch = 0; ch < channels; ch++)
            {
                result[f * channels + ch] = v;
            }
        }

        return result;
    }

    /// <summary>RMS（実効値）</summary>
    public static float Rms(ReadOnlySpan<float> s)
    {
        double sum = 0;
        foreach (float v in s)
        {
            sum += v * v;
        }

        return s.Length == 0 ? 0 : (float)Math.Sqrt(sum / s.Length);
    }

    /// <summary>最大の絶対値</summary>
    public static float Peak(ReadOnlySpan<float> s)
    {
        float p = 0;
        foreach (float v in s)
        {
            p = Math.Max(p, Math.Abs(v));
        }

        return p;
    }
}

/// <summary>配列を読み出す ISampleProvider。</summary>
public sealed class ArraySampleProvider(float[] samples, int sampleRate, int channels) : ISampleProvider
{
    private int _pos;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);

    public int Read(Span<float> buffer)
    {
        int n = Math.Min(buffer.Length, samples.Length - _pos);
        samples.AsSpan(_pos, n).CopyTo(buffer);
        _pos += n;
        return n;
    }
}
