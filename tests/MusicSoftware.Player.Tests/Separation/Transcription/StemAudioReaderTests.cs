using MusicSoftware.Player.Separation.Transcription;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class StemAudioReaderTests
{
    private static string WriteWav(float[] interleaved, int rate, int channels)
    {
        string path = Path.Combine(Path.GetTempPath(), $"stem-reader-{Guid.NewGuid():N}.wav");
        File.WriteAllBytes(path, SeparationFixture.MakeWav(interleaved, rate, channels));
        return path;
    }

    [Fact]
    public void ステレオは左右の平均にする()
    {
        string path = WriteWav([0.2f, 0.4f, -0.2f, 0.6f], 8000, 2);
        try
        {
            float[] mono = StemAudioReader.ReadMono(path, 8000, CancellationToken.None);
            Assert.Equal(2, mono.Length);
            Assert.Equal(0.3f, mono[0], 5);
            Assert.Equal(0.2f, mono[1], 5);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void モノラルはそのまま_周波数が違えば変換する()
    {
        float[] data = Enumerable.Range(0, 44100).Select(i => (float)Math.Sin(i * 0.01)).ToArray();
        string path = WriteWav(data, 44100, 1);
        try
        {
            Assert.Equal(data, StemAudioReader.ReadMono(path, 44100, CancellationToken.None));
            float[] half = StemAudioReader.ReadMono(path, 22050, CancellationToken.None);
            Assert.InRange(half.Length, 22000, 22100);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 三チャンネル以上は読めない_中止できる()
    {
        var source = new WaveFileReader(new MemoryStream(SeparationFixture.MakeWav(new float[30], 8000, 3))).ToSampleProvider();
        Assert.Throws<InvalidDataException>(() => StemAudioReader.ReadMono(source, 8000, CancellationToken.None));

        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var stereo = new WaveFileReader(new MemoryStream(SeparationFixture.MakeWav(new float[100], 8000, 2))).ToSampleProvider();
        Assert.Throws<OperationCanceledException>(() => StemAudioReader.ReadMono(stereo, 8000, cancel.Token));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentException>(() => StemAudioReader.ReadMono(" ", 8000, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => StemAudioReader.ReadMono((ISampleProvider)null!, 8000, CancellationToken.None));
        var source = new WaveFileReader(new MemoryStream(SeparationFixture.MakeWav(new float[2], 8000, 2))).ToSampleProvider();
        Assert.Throws<ArgumentOutOfRangeException>(() => StemAudioReader.ReadMono(source, 0, CancellationToken.None));
    }
}
