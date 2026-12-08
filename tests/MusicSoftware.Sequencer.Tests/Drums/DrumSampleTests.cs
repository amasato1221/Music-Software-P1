using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.Drums;

/// <summary>DrumSample のテスト。</summary>
public sealed class DrumSampleTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void 作成_nullと奇数の長さは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new DrumSample(null!));
        Assert.Throws<ArgumentException>(() => new DrumSample(new float[3]));
        var sample = new DrumSample(new float[4]);
        Assert.Equal(2, sample.Frames);
    }

    [Fact]
    public void 読み込み_48kHzモノラルは左右に同じ値()
    {
        DrumSample sample = DrumSample.Load(DrumTestUtil.WriteWav(_dir.File("a.wav"), 48000, 1, 480, 0.25f));
        Assert.Equal(480, sample.Frames);
        Assert.All(sample.Data, v => Assert.Equal(0.25f, v, 4));
    }

    [Fact]
    public void 読み込み_44100Hzは48kHzに変換する()
    {
        DrumSample sample = DrumSample.Load(DrumTestUtil.WriteWav(_dir.File("b.wav"), 44100, 2, 441));
        Assert.InRange(sample.Frames, 478, 481);
    }

    [Fact]
    public void 読み込み_3チャンネル以上は先頭の2つを使う()
    {
        using (var writer = new WaveFileWriter(_dir.File("c.wav"), WaveFormat.CreateIeeeFloatWaveFormat(48000, 3)))
        {
            writer.WriteSamples(new[] { 0.1f, 0.2f, 0.9f, 0.1f, 0.2f, 0.9f }, 0, 6);
        }

        DrumSample sample = DrumSample.Load(_dir.File("c.wav"));
        Assert.Equal(new[] { 0.1f, 0.2f, 0.1f, 0.2f }, sample.Data);
    }

    [Fact]
    public void 読み込み_上限より長い音は切る()
    {
        int rate = 8000;
        DrumSample sample = DrumSample.Load(DrumTestUtil.WriteWav(_dir.File("d.wav"), rate, 1, (int)(rate * (DrumSample.MaxSeconds + 1))));
        Assert.InRange(sample.Frames, (int)(DrumSample.MaxSeconds * DrumSample.SampleRate) - 10, (int)(DrumSample.MaxSeconds * DrumSample.SampleRate));
    }

    [Fact]
    public void 読み込み_空のファイルは0フレーム()
    {
        DrumSample sample = DrumSample.Load(DrumTestUtil.WriteWav(_dir.File("e.wav"), 48000, 1, 0));
        Assert.Equal(0, sample.Frames);
    }

    [Fact]
    public void 読み込み_WAVでなければ例外()
    {
        File.WriteAllText(_dir.File("x.wav"), "not wav");
        Assert.ThrowsAny<Exception>(() => DrumSample.Load(_dir.File("x.wav")));
    }

    [Fact]
    public void FromProvider_nullと不正な形式は例外()
    {
        Assert.Throws<ArgumentNullException>(() => DrumSample.FromProvider(null!));
        Assert.Throws<InvalidDataException>(() => DrumSample.FromProvider(new BadProvider(0, 48000)));
        Assert.Throws<InvalidDataException>(() => DrumSample.FromProvider(new BadProvider(1, 0)));
    }

    [Fact]
    public void Resample_1フレームと0フレーム()
    {
        Assert.Empty(DrumSample.Resample(Array.Empty<float>(), 1, 0, 48000));
        Assert.Equal(new[] { 0.5f, 0.5f }, DrumSample.Resample(new[] { 0.5f }, 1, 1, 48000));

        // 半分の周波数なら間を直線で埋める
        float[] up = DrumSample.Resample(new[] { 0f, 1f }, 1, 2, 24000);
        Assert.Equal(new[] { 0f, 0f, 0.5f, 0.5f, 1f, 1f }, up);
    }

    /// <summary>形式だけ持つ音（WaveFormat の値をそのまま返す）</summary>
    private sealed class BadProvider(int channels, int rate) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = new FakeFormat(channels, rate);

        public int Read(Span<float> buffer) => 0;

        private sealed class FakeFormat : WaveFormat
        {
            public FakeFormat(int ch, int sr)
            {
                channels = (short)ch;
                sampleRate = sr;
            }
        }
    }
}
