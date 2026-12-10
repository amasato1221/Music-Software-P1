using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Platform;
using MusicSoftware.Recorder.Platform;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>OS ごとの部品から録音・エフェクトの部品を作るテスト。</summary>
public class PlatformAdaptersTests
{
    [Fact]
    public void モードに渡された部品で_録音の部品を作る()
    {
        var env = new TestEnvironment();
        RecorderPlatform platform = PlatformAdapters.CreateRecorderPlatform(env.Context);
        RecorderPlatform defaults = RecorderPlatform.CreateDefault();

        Assert.IsType<DesktopShellRecycleBin>(platform.RecycleBin);
        Assert.IsType<PlatformAudioFileOpener>(platform.FileOpener);
        Assert.IsType<PlatformMp3Encoder>(platform.Mp3Encoder);
        Assert.False(platform.Mp3Encoder.IsAvailable);
        Assert.Same(defaults.FileSystem, platform.FileSystem);
        Assert.Equal(defaults.DefaultRecordingFolder, platform.DefaultRecordingFolder);
        Assert.Equal(defaults.PresetFolder, platform.PresetFolder);
        Assert.Same(env.Context.Vst3Host, platform.Vst3Host);
        Assert.InRange(platform.Clock(), DateTime.Now.AddMinutes(-1), DateTime.Now.AddMinutes(1));
        Assert.Throws<NotSupportedException>(() => platform.RecycleBin.MoveToRecycleBin("a.wav"));
    }

    [Fact]
    public void 部品がなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => PlatformAdapters.CreateRecorderPlatform(null!));
        Assert.Throws<ArgumentNullException>(() => new DesktopShellRecycleBin(null!));
        Assert.Throws<ArgumentNullException>(() => new PlatformAudioFileOpener(null!));
        Assert.Throws<ArgumentNullException>(() => new PlatformMp3Encoder(null!));
    }

    [Fact]
    public void ごみ箱は_OSのファイル操作に任せる()
    {
        var shell = new RecordingShell();
        new DesktopShellRecycleBin(shell).MoveToRecycleBin("a.wav");
        Assert.Equal("a.wav", shell.Trashed);
    }

    [Fact]
    public void 開いて読み_長さを返す()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 4800);
        var opener = new PlatformAudioFileOpener(BasicAudioFileReaders.Instance);

        Assert.Equal(BasicAudioFileReaders.Instance.DialogFilter, opener.DialogFilter);
        Assert.Equal(TimeSpan.FromMilliseconds(100), opener.TryGetDuration(path));
        using IAudioFile file = opener.Open(path);
        Assert.Equal(TimeSpan.FromMilliseconds(100), file.TotalTime);
        var buffer = new float[100];
        Assert.Equal(100, file.Samples.Read(buffer));
    }

    [Fact]
    public void 読めないファイルの長さは_不明()
    {
        using var files = new TestAudioFiles();
        var opener = new PlatformAudioFileOpener(BasicAudioFileReaders.Instance);
        Assert.Null(opener.TryGetDuration(files.WriteBroken("a.wav")));
    }

    [Fact]
    public void MP3変換は_OSごとの変換に任せる()
    {
        var fake = new RecordingEncoder();
        var encoder = new PlatformMp3Encoder(fake);
        encoder.Encode("in.wav", "out.mp3", 128);
        Assert.True(encoder.IsAvailable);
        Assert.Equal(("in.wav", "out.mp3", 128), fake.Last);
    }

    private sealed class RecordingShell : IDesktopShell
    {
        public string? Trashed { get; private set; }

        public void Reveal(string path)
        {
        }

        public void MoveToTrash(string path) => Trashed = path;
    }

    private sealed class RecordingEncoder : IMp3FileEncoder
    {
        public (string, string, int) Last { get; private set; }

        public bool IsAvailable => true;

        public void Encode(string wavPath, string mp3Path, int bitrateKbps) => Last = (wavPath, mp3Path, bitrateKbps);
    }
}
