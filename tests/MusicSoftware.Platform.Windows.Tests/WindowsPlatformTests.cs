using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Windows.Audio;
using MusicSoftware.Platform.Windows.Files;
using MusicSoftware.Platform.Windows.Shell;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Tests;

/// <summary>Windows 用の部品のまとめと、判定のある部分のテスト。</summary>
public class WindowsPlatformTests
{
    [Fact]
    public void 部品のまとめは_Windows用の実装を返す()
    {
        PlatformServices platform = WindowsPlatform.Create(NullLogger.Instance);

        Assert.IsType<WasapiAudioOutput>(platform.AudioOutput);
        Assert.IsType<WasapiAudioInput>(platform.AudioInput);
        Assert.IsType<MusicSoftware.Audio.Midi.MidiInputHub>(platform.MidiInput);   // 1台用の NAudioMidiInput を機器ごとに束ねる（Issue #175）
        Assert.IsType<WindowsAudioFileReaders>(platform.AudioFiles);
        Assert.IsType<MediaFoundationMp3FileEncoder>(platform.Mp3Encoder);
        Assert.IsType<WindowsDesktopShell>(platform.DesktopShell);
        Assert.IsType<MediaFoundationConverter>(platform.WavConverter);
        platform.AudioOutput.Dispose();
        platform.AudioInput.Dispose();
        platform.MidiInput.Dispose();
    }

    [Theory]
    [InlineData(true, "/select,\"C:\\a b\\c.wav\"")]
    [InlineData(false, "\"C:\\a b\\c.wav\"")]
    public void エクスプローラーの引数は_ファイルなら選んだ状態_フォルダならそのまま(bool isFile, string expected)
    {
        Assert.Equal(expected, WindowsDesktopShell.BuildExplorerArguments("C:\\a b\\c.wav", isFile));
    }

    [Fact]
    public void ごみ箱へ移すファイルがなければ_例外()
    {
        var shell = new WindowsDesktopShell();
        Assert.Throws<FileNotFoundException>(() => shell.MoveToTrash(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav")));
    }

    /// <summary>判定「PCM か」かつ「16bit か」の複数条件網羅</summary>
    [Theory]
    [InlineData(true, 16, true)]
    [InlineData(true, 24, false)]
    [InlineData(false, 32, false)]
    [InlineData(false, 16, false)]
    public void MP3変換にそのまま渡せるのは_16bitPCMだけ(bool pcm, int bits, bool expected)
    {
        WaveFormat format = pcm
            ? new WaveFormat(48000, bits, 2)
            : bits == 16
                ? WaveFormat.CreateCustomFormat(WaveFormatEncoding.Adpcm, 48000, 2, 48000 * 4, 4, 16)
                : WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        Assert.Equal(expected, MediaFoundationMp3FileEncoder.IsPcm16(format));
    }

    [Fact]
    public void MP3変換は_16bitのWAVも_floatのWAVも_変換できる()
    {
        var encoder = new MediaFoundationMp3FileEncoder();
        if (!encoder.IsAvailable)
        {
            // N エディションなど Media Foundation の MP3 がない Windows では確かめられない
            return;
        }

        string dir = Path.Combine(Path.GetTempPath(), "mp3-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string pcm16 = Path.Combine(dir, "a.wav");
            string float32 = Path.Combine(dir, "b.wav");
            WriteTone(pcm16, new WaveFormat(48000, 16, 2));
            WriteTone(float32, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2));

            encoder.Encode(pcm16, Path.Combine(dir, "a.mp3"), 192);
            encoder.Encode(float32, Path.Combine(dir, "b.mp3"), 192);

            Assert.True(new FileInfo(Path.Combine(dir, "a.mp3")).Length > 0);
            Assert.True(new FileInfo(Path.Combine(dir, "b.mp3")).Length > 0);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 音声ファイルの読み込みは_AIFFもWAVも開ける()
    {
        var readers = new WindowsAudioFileReaders();
        Assert.Contains("*.mp3", readers.DialogFilter);
        string dir = Path.Combine(Path.GetTempPath(), "read-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string wav = Path.Combine(dir, "a.wav");
            WriteTone(wav, new WaveFormat(48000, 16, 2));
            using (WaveStream edit = readers.OpenForEditing(wav))
            {
                Assert.IsType<AudioFileReader>(edit);
            }

            using (WaveStream play = readers.OpenForPlayback(wav))
            {
                Assert.IsType<MediaFoundationReader>(play);
            }

            string aiff = Path.Combine(dir, "a.aiff");
            using (var reader = new WaveFileReader(wav))
            {
                AiffFileWriter.CreateAiffFile(aiff, reader);
            }

            using WaveStream aiffPlay = readers.OpenForPlayback(aiff);
            Assert.IsType<AiffFileReader>(aiffPlay);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static void WriteTone(string path, WaveFormat format)
    {
        using var writer = new WaveFileWriter(path, format);
        var samples = new float[48000 * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = 0.2f * MathF.Sin(i * 0.05f);
        }

        writer.WriteSamples(samples, 0, samples.Length);
    }
}
