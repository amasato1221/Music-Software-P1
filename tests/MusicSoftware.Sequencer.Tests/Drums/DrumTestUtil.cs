using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.Drums;

/// <summary>ドラムのテストで使う道具。</summary>
internal static class DrumTestUtil
{
    /// <summary>テストの出力先にコピーされた内蔵キットのフォルダ</summary>
    public static string BuiltInRoot => Path.Combine(AppContext.BaseDirectory, "Drums");

    /// <summary>WAV を書く（値はすべて value）。</summary>
    public static string WriteWav(string path, int rate = 48000, int channels = 1, int frames = 480, float value = 0.5f)
    {
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(rate, channels));
        var data = Enumerable.Repeat(value, frames * channels).ToArray();
        writer.WriteSamples(data, 0, data.Length);
        return path;
    }

    /// <summary>内蔵キットのフォルダと取り込み先を指定してライブラリを作る。</summary>
    public static DrumLibrary Library(TempDir dir, string? builtIn = null, FakeLogger? logger = null) =>
        new(builtIn ?? BuiltInRoot, Path.Combine(dir.Path, "user"), logger ?? new FakeLogger());
}
