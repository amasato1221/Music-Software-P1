using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Playback;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests;

/// <summary>OS ごとの読み込みで曲を開く部品・波形・コード判定のテスト。</summary>
public class PlatformDecoderTests
{
    [Fact]
    public void 再生用に開き_位置と長さを扱える()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 4800);
        var decoders = new PlatformAudioDecoders(BasicAudioFileReaders.Instance);

        using IAudioDecoder decoder = decoders.Open(path);
        Assert.Equal(TimeSpan.FromMilliseconds(100), decoder.TotalTime);
        Assert.Equal(2, decoder.WaveFormat.Channels);
        decoder.CurrentTime = TimeSpan.FromMilliseconds(50);
        Assert.Equal(TimeSpan.FromMilliseconds(50), decoder.CurrentTime);
        var buffer = new float[100];
        Assert.Equal(100, decoder.Read(buffer));
    }

    [Fact]
    public void 分離用には_WAVはWAVとして_それ以外は再生と同じに開く()
    {
        using var files = new TestAudioFiles();
        string wav = files.WriteWave("a.wav", 480);
        string aiff = files.WriteAiff("b.aiff", 480);
        var readers = new CountingReaders();
        var decoders = new PlatformAudioDecoders(readers);

        using (decoders.OpenForSeparation(wav))
        {
            Assert.Equal(0, readers.PlaybackCount);
        }

        using (decoders.OpenForSeparation(aiff))
        {
            Assert.Equal(1, readers.PlaybackCount);
        }
    }

    [Fact]
    public void 部品がなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlatformAudioDecoders(null!));
        Assert.Throws<ArgumentNullException>(() => new WaveStreamDecoder(null!));
        Assert.Throws<ArgumentNullException>(() => new DecoderWaveformLoader(null!));
        Assert.Throws<ArgumentNullException>(() => new DecoderChordAnalyzer(null!));
    }

    [Fact]
    public void 波形は_曲を最後まで読んで作る()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 48000);
        var decoders = new PlatformAudioDecoders(BasicAudioFileReaders.Instance);

        float[] peaks = new DecoderWaveformLoader(decoders.Open).Load(path, 10, CancellationToken.None);

        Assert.Equal(10, peaks.Length);
        Assert.All(peaks, p => Assert.InRange(p, 0f, 1f));
    }

    [Fact]
    public void 長さがない曲の波形は_空()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 0);
        var decoders = new PlatformAudioDecoders(BasicAudioFileReaders.Instance);

        Assert.Empty(new DecoderWaveformLoader(decoders.Open).Load(path, 10, CancellationToken.None));
    }

    [Fact]
    public void 波形作りは_取り消せる()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 48000);
        var decoders = new PlatformAudioDecoders(BasicAudioFileReaders.Instance);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.Throws<OperationCanceledException>(() => new DecoderWaveformLoader(decoders.Open).Load(path, 10, cancel.Token));
    }

    [Fact]
    public void コード判定は_曲を開いて最後まで読む()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 48000);
        var decoders = new PlatformAudioDecoders(BasicAudioFileReaders.Instance);

        ChordTimeline timeline = new DecoderChordAnalyzer(decoders.Open).Analyze(path, CancellationToken.None);

        Assert.NotNull(timeline);
    }

    private sealed class CountingReaders : IAudioFileReaders
    {
        public int PlaybackCount { get; private set; }

        public string DialogFilter => string.Empty;

        public WaveStream OpenForEditing(string path) => BasicAudioFileReaders.Instance.OpenForEditing(path);

        public WaveStream OpenForPlayback(string path)
        {
            PlaybackCount++;
            return BasicAudioFileReaders.Instance.OpenForPlayback(path);
        }
    }
}
