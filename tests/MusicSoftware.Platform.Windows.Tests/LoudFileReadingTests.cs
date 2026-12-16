using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Windows.Audio;
using MusicSoftware.Platform.Windows.Files;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Tests;

/// <summary>
/// 音量の大きい曲の読み込みと出口の音割れ防止（Issue #246）のテスト。
/// 0dB 近くの音を AAC にすると、元に戻したときに 1.0 を超える部分ができる（報告の曲と同じ状態）。
/// それが読み込みで切られずに小数のまま出てくることを確かめる。
/// </summary>
public class LoudFileReadingTests
{
    /// <summary>編集用に AudioFileReader のまま開く形式の判定（判定条件・条件網羅：WAV／AIFF／MP3／どれでもない）</summary>
    [Theory]
    [InlineData("a.wav", true)]
    [InlineData("a.WAV", true)]
    [InlineData("a.aiff", true)]
    [InlineData("a.aif", true)]
    [InlineData("a.mp3", true)]
    [InlineData("a.MP3", true)]
    [InlineData("a.m4a", false)]
    [InlineData("a.flac", false)]
    [InlineData("a.wma", false)]
    [InlineData("a", false)]
    public void 編集用にAudioFileReaderのまま開く形式(string path, bool expected)
    {
        Assert.Equal(expected, WindowsAudioFileReaders.KeepsAudioFileReader(path));
    }

    [Fact]
    public void MediaFoundationには小数で出してもらう()
    {
        Assert.True(WindowsAudioFileReaders.FloatOutput().RequestFloatOutput);
        Assert.NotSame(WindowsAudioFileReaders.FloatOutput(), WindowsAudioFileReaders.FloatOutput());
    }

    [Fact]
    public void 大きな音のM4Aは_再生用も編集用も_1を超える値が切られずに小数で読める()
    {
        string dir = Path.Combine(Path.GetTempPath(), "loud-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string m4a = Path.Combine(dir, "loud.m4a");
            if (!TryWriteLoudAac(m4a))
            {
                // N エディションなど Media Foundation の AAC がない Windows では確かめられない
                return;
            }

            var readers = new WindowsAudioFileReaders();
            using (WaveStream play = readers.OpenForPlayback(m4a))
            {
                Assert.Equal(WaveFormatEncoding.IeeeFloat, play.WaveFormat.Encoding);
                Assert.True(MaxAbs(play) > 1.0f, "再生用の読み込みで 1.0 を超える部分が切られています");
            }

            using (WaveStream edit = readers.OpenForEditing(m4a))
            {
                Assert.IsType<MediaFoundationReader>(edit);
                Assert.Equal(WaveFormatEncoding.IeeeFloat, edit.WaveFormat.Encoding);
                Assert.True(MaxAbs(edit) > 1.0f, "編集用の読み込みで 1.0 を超える部分が切られています");
            }

            // 比べるために、前の読み込み方（初期設定＝16 ビット）では 1.0 で頭打ちになることも確かめる
            using (var old = new MediaFoundationReader(m4a))
            {
                Assert.Equal(16, old.WaveFormat.BitsPerSample);
                Assert.True(MaxAbs(old) <= 1.0f);
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Windowsの出力は_音割れ防止の設定をミキサーへ伝える()
    {
        using var output = new WasapiAudioOutput(NullLogger.Instance);
        Assert.True(output.LimiterEnabled);
        output.LimiterEnabled = false;
        Assert.False(output.LimiterEnabled);
        output.LimiterEnabled = true;
        Assert.True(output.LimiterEnabled);
    }

    /// <summary>0dB 近くの矩形波（2 秒、44.1kHz ステレオ）を AAC にする。作れなければ false。</summary>
    private static bool TryWriteLoudAac(string path)
    {
        var format = new WaveFormat(44100, 16, 2);
        var pcm = new byte[format.AverageBytesPerSecond * 2];
        int frames = pcm.Length / format.BlockAlign;
        for (int i = 0; i < frames; i++)
        {
            // 200Hz の矩形波を 0dB の少し手前（32000/32768）で。AAC は角を丸めるので、戻すと 1.0 を超える
            short value = (short)((i / 110) % 2 == 0 ? 32000 : -32000);
            for (int ch = 0; ch < 2; ch++)
            {
                int offset = (i * 2 + ch) * 2;
                pcm[offset] = (byte)(value & 0xFF);
                pcm[offset + 1] = (byte)((value >> 8) & 0xFF);
            }
        }

        try
        {
            using var source = new RawSourceWaveStream(new MemoryStream(pcm), format);
            MediaFoundationEncoder.EncodeToAac(source, path, 128000);
            return File.Exists(path) && new FileInfo(path).Length > 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    private static float MaxAbs(WaveStream stream)
    {
        ISampleProvider samples = stream.ToSampleProvider();
        var buffer = new float[8192];
        float max = 0;
        int read;
        while ((read = samples.Read(buffer)) > 0)
        {
            for (int i = 0; i < read; i++)
            {
                max = Math.Max(max, Math.Abs(buffer[i]));
            }
        }

        return max;
    }
}
