using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.IO;
using MusicSoftware.Sampler.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sampler.Tests.Kits;

/// <summary>SampleIo（音の読み書き）と WavSampleDecoder のテスト。</summary>
public class SampleIoTests
{
    /// <summary>決まった値をくり返し返す（count が 0 なら終わりなし）。</summary>
    private sealed class Source(int sampleRate, int channels, long count) : ISampleProvider
    {
        private long _given;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);

        public int Read(Span<float> buffer)
        {
            int n = count == 0 ? buffer.Length : (int)Math.Min(buffer.Length, count - _given);
            buffer[..n].Fill(0.25f);
            _given += n;
            return n;
        }
    }

    [Fact]
    public void 最後まで読んで48kHzステレオにする()
    {
        SampleBuffer b = SampleIo.ReadAll(new Source(24000, 1, 2400));
        Assert.Equal(4800, b.FrameCount);
        Assert.Equal(0.25f, b.Get(100, 1));
        Assert.False(b.IsTruncated);
    }

    [Fact]
    public void 終わりのない音は上限で切る()
    {
        SampleBuffer b = SampleIo.ReadAll(new Source(48000, 2, 0));
        Assert.Equal(SampleBuffer.MaxFrames, b.FrameCount);
        Assert.True(b.IsTruncated);
    }

    [Fact]
    public void nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => SampleIo.ReadAll(null!));
        Assert.Throws<ArgumentNullException>(() => SampleIo.WriteWav(null!, "x.wav"));
    }

    [Fact]
    public void WAVに書いて読み戻す()
    {
        using var dir = new TempDirectory();
        Directory.CreateDirectory(dir.Path);
        string path = Path.Combine(dir.Path, "a.wav");
        SampleIo.WriteWav(TestSamples.Ramp(50, 0.01f), path);

        var decoder = new WavSampleDecoder();
        Assert.Contains("*.wav", decoder.DialogFilter, StringComparison.Ordinal);
        SampleBuffer b = decoder.Decode(path);
        Assert.Equal(50, b.FrameCount);
        Assert.Equal(0.3f, b.Get(30, 0), 4);

        // 書いたファイルは閉じられている（もう一度上書きできる）
        SampleIo.WriteWav(SampleBuffer.Silence(1), path);
    }
}
