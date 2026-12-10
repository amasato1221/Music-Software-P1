using MusicSoftware.Audio.Platform;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.IO;

namespace MusicSoftware.Sampler.Tests;

/// <summary>OS ごとの読み込みを使うデコーダーのテスト。</summary>
public class PlatformSampleFileDecoderTests
{
    [Fact]
    public void OSごとの読み込みで開いて全体を読む()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 480);
        var decoder = new PlatformSampleFileDecoder(BasicAudioFileReaders.Instance);

        SampleBuffer buffer = decoder.Decode(path);

        Assert.Equal(BasicAudioFileReaders.Instance.DialogFilter, decoder.DialogFilter);
        Assert.Equal(480, buffer.FrameCount);
    }

    [Fact]
    public void 読み込みがなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlatformSampleFileDecoder(null!));
    }
}
