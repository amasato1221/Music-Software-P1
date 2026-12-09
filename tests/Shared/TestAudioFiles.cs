using NAudio.Wave;

namespace MusicSoftware.Tests.Fakes;

/// <summary>テスト用の音声ファイル（WAV・AIFF）を一時フォルダに作る。Dispose でフォルダごと消す。</summary>
public sealed class TestAudioFiles : IDisposable
{
    /// <summary>作成する。</summary>
    public TestAudioFiles()
    {
        Folder = Path.Combine(Path.GetTempPath(), "ms-audio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
    }

    /// <summary>一時フォルダ</summary>
    public string Folder { get; }

    /// <summary>フォルダ内のパス</summary>
    public string PathOf(string name) => Path.Combine(Folder, name);

    /// <summary>WAV を作る（1フレームごとに値が 0.001 ずつ増える、各チャンネル同じ値）。</summary>
    /// <param name="name">ファイル名</param>
    /// <param name="frames">フレーム数</param>
    /// <param name="format">形式（null は 48kHz・ステレオ・float）</param>
    public string WriteWave(string name, int frames, WaveFormat? format = null)
    {
        format ??= WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        string path = PathOf(name);
        using var writer = new WaveFileWriter(path, format);
        writer.WriteSamples(Ramp(frames, format.Channels), 0, frames * format.Channels);
        return path;
    }

    /// <summary>AIFF を作る（16bit・48kHz・ステレオ）。</summary>
    /// <param name="name">ファイル名</param>
    /// <param name="frames">フレーム数</param>
    public string WriteAiff(string name, int frames)
    {
        string wav = WriteWave(name + ".src.wav", frames, new WaveFormat(48000, 16, 2));
        string path = PathOf(name);
        using (var reader = new WaveFileReader(wav))
        {
            AiffFileWriter.CreateAiffFile(path, reader);
        }

        File.Delete(wav);
        return path;
    }

    /// <summary>中身が壊れたファイルを作る。</summary>
    /// <param name="name">ファイル名</param>
    public string WriteBroken(string name)
    {
        string path = PathOf(name);
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5 });
        return path;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(Folder, true);
        }
        catch (IOException)
        {
            // 開いたままのファイルがあっても、テストの結果には関係しない
        }
    }

    private static float[] Ramp(int frames, int channels)
    {
        var samples = new float[frames * channels];
        for (int i = 0; i < frames; i++)
        {
            for (int c = 0; c < channels; c++)
            {
                samples[(i * channels) + c] = (i % 1000) * 0.001f;
            }
        }

        return samples;
    }
}
