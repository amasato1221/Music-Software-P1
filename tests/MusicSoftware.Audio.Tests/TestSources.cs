using NAudio.Wave;

namespace MusicSoftware.Audio.Tests;

/// <summary>決まった値を返すテスト用の音。</summary>
public sealed class ConstantSource : ISampleProvider
{
    private long _remaining;

    public ConstantSource(int sampleRate, int channels, float value, long totalSamples = long.MaxValue)
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
        Value = value;
        _remaining = totalSamples;
    }

    public WaveFormat WaveFormat { get; }

    public float Value { get; set; }

    public int Read(Span<float> buffer)
    {
        int n = (int)Math.Min(buffer.Length, _remaining);
        buffer[..n].Fill(Value);
        _remaining -= n;
        return n;
    }
}

/// <summary>サイン波を返すテスト用の音（モノラル）。</summary>
public sealed class SineSource : ISampleProvider
{
    private readonly double _frequency;
    private long _index;

    public SineSource(int sampleRate, double frequency)
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
        _frequency = frequency;
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        for (int i = 0; i < buffer.Length; i++)
        {
            buffer[i] = (float)Math.Sin(2 * Math.PI * _frequency * _index++ / WaveFormat.SampleRate);
        }

        return buffer.Length;
    }
}
