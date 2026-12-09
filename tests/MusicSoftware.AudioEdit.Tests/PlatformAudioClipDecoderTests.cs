using MusicSoftware.Audio.Platform;
using MusicSoftware.AudioEdit.Audio;

namespace MusicSoftware.AudioEdit.Tests;

/// <summary>OS ごとの読み込みを使うデコーダーのテスト。</summary>
public class PlatformAudioClipDecoderTests
{
    [Fact]
    public void OSごとの読み込みで開いて全体を読む()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 480);
        var decoder = new PlatformAudioClipDecoder(BasicAudioFileReaders.Instance);

        AudioClip clip = decoder.Decode(path);

        Assert.Equal(BasicAudioFileReaders.Instance.DialogFilter, decoder.DialogFilter);
        Assert.Equal(480, clip.FrameCount);
    }

    [Fact]
    public void 読み込みがなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlatformAudioClipDecoder(null!));
    }
}
