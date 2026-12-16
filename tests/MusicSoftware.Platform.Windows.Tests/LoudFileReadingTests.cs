using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Windows.Audio;
using MusicSoftware.Platform.Windows.Files;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Tests;

/// <summary>
/// 音量の大きい曲の読み込みと出口の音割れ防止（Issue #246）のテスト。
/// 1.0 を超える部分が切られるのは、読み込みで 16 ビット整数に変換するときだけ。
/// ここでは、AAC で作った M4A を小数（float）の形式で受け取れることと、前の読み込み方より小さくならないことを確かめる。
/// 中の AAC デコーダーが小数で出すかは Windows の種類による（CI の Windows Server では 16 ビットの刻みのまま小数になった）。
/// 実際に 1.0 を超える曲が切られないことは、報告の曲を利用者の Windows で測って確認した（最大 1.23、Issue #246）。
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
    public void M4Aは_再生用も編集用も_小数の形式で受け取り_前の読み込み方より小さくならない()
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

            float oldMax;
            using (var old = new MediaFoundationReader(m4a))
            {
                // 前の読み込み方（初期設定）は 16 ビット整数で、1.0 を超えられない
                Assert.Equal(WaveFormatEncoding.Pcm, old.WaveFormat.Encoding);
                Assert.Equal(16, old.WaveFormat.BitsPerSample);
                oldMax = MaxAbs(old);
                Assert.True(oldMax <= 1.0f);
            }

            var readers = new WindowsAudioFileReaders();
            using (WaveStream play = readers.OpenForPlayback(m4a))
            {
                Assert.Equal(WaveFormatEncoding.IeeeFloat, play.WaveFormat.Encoding);
                Assert.True(MaxAbs(play) >= oldMax - 1e-3f, "再生用の読み込みが前より小さくなっています");
            }

            using (WaveStream edit = readers.OpenForEditing(m4a))
            {
                Assert.IsType<MediaFoundationReader>(edit);
                Assert.Equal(WaveFormatEncoding.IeeeFloat, edit.WaveFormat.Encoding);
                Assert.True(MaxAbs(edit) >= oldMax - 1e-3f, "編集用の読み込みが前より小さくなっています");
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
