using MusicSoftware.Audio.Platform;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Export;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>OS ごとの部品を使うデコーダー・MP3 変換のテスト。</summary>
public class PlatformAdapterTests
{
    [Fact]
    public void OSごとの読み込みで開き_閉じる相手も返す()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 480);
        var decoder = new PlatformAudioClipDecoder(BasicAudioFileReaders.Instance);

        ISampleProvider samples = decoder.Open(path, out IDisposable owner);
        var buffer = new float[960];
        int read = samples.Read(buffer);
        owner.Dispose();

        Assert.Equal(BasicAudioFileReaders.Instance.DialogFilter, decoder.DialogFilter);
        Assert.Equal(960, read);
        Assert.IsType<WaveFileReader>(owner);
    }

    [Fact]
    public void MP3変換は_OSごとの変換に任せる()
    {
        var fake = new RecordingEncoder();
        var encoder = new PlatformMp3Encoder(fake);

        encoder.Encode("in.wav", "out.mp3", 256);

        Assert.True(encoder.IsAvailable);
        Assert.Equal(("in.wav", "out.mp3", 256), fake.Last);
        Assert.False(new PlatformMp3Encoder(UnsupportedMp3FileEncoder.Instance).IsAvailable);
    }

    [Fact]
    public void 部品がなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlatformAudioClipDecoder(null!));
        Assert.Throws<ArgumentNullException>(() => new PlatformMp3Encoder(null!));
    }

    private sealed class RecordingEncoder : IMp3FileEncoder
    {
        public (string, string, int) Last { get; private set; }

        public bool IsAvailable => true;

        public void Encode(string wavPath, string mp3Path, int bitrateKbps) => Last = (wavPath, mp3Path, bitrateKbps);
    }
}
