using System.Text;
using MusicSoftware.Browser.Catalog;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Tests;

/// <summary>
/// 内蔵ループ（Issue #176）。いつも探す場所への登録と、リポジトリに入れたループのファイル
/// （src/MusicSoftware.App/Assets/Loops、tools/loops/make_loops.py で作ったもの）が決まりどおりかを確かめる。
/// </summary>
public class BuiltInLoopTests
{
    private const int SampleRate = 44100;

    private static readonly string LoopRoot = Path.Combine(FindRepoRoot(), "src", "MusicSoftware.App", "Assets", "Loops");

    [Fact]
    public void いつも探す場所に区分ごとの内蔵ループがある()
    {
        AssetFolder[] loops = BrowserMode.DefaultFolders().Where(f => f.Name.StartsWith("内蔵ループ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "ドラム", "ベース", "コード", "メロディ", "効果音" }, loops.Select(f => f.AutoTag));
        Assert.All(loops, f =>
        {
            Assert.True(f.IsBuiltIn);
            Assert.Equal(AssetKind.Loop, f.FixedKind);
            Assert.Equal($"内蔵ループ（{f.AutoTag}）", f.Name);
            Assert.Equal(Path.Combine(AppContext.BaseDirectory, "Loops"), Path.GetDirectoryName(f.Path));
        });
        Assert.Equal(BrowserMode.BuiltInLoopGroups.Select(g => g.Folder), loops.Select(f => Path.GetFileName(f.Path)));
    }

    [Fact]
    public void リポジトリのループのフォルダは区分と同じ()
    {
        string[] folders = Directory.GetDirectories(LoopRoot).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(BrowserMode.BuiltInLoopGroups.Select(g => g.Folder).Order(StringComparer.Ordinal), folders);
    }

    [Fact]
    public void ループは48個で名前に区分とテンポがありループと読める()
    {
        var files = BrowserMode.BuiltInLoopGroups
            .SelectMany(g => Directory.GetFiles(Path.Combine(LoopRoot, g.Folder), "*.wav").Select(f => (g.Tag, File: f)))
            .ToArray();
        Assert.Equal(48, files.Length);
        Assert.Equal(new[] { 16, 10, 10, 8, 4 }, BrowserMode.BuiltInLoopGroups.Select(g => files.Count(f => f.Tag == g.Tag)));
        Assert.All(files, f =>
        {
            string name = Path.GetFileNameWithoutExtension(f.File);
            Assert.StartsWith(f.Tag + "_", name, StringComparison.Ordinal);
            Assert.EndsWith("_loop", name, StringComparison.Ordinal);
            Assert.Contains(AudioClassifier.ParseBpm(name), new int?[] { 90, 100, 120, 128 });

            // 場所で決めなくても、名前からループと読める（ほかのフォルダへ写しても同じ）
            Assert.Equal(AssetKind.Loop, AudioClassifier.Classify(name, null));
        });
    }

    [Fact]
    public void ループは44100Hzモノラル16bitでちょうど2小節()
    {
        foreach (string file in Directory.GetFiles(LoopRoot, "*.wav", SearchOption.AllDirectories))
        {
            (int rate, int channels, int bits, long frames) = ReadWavHeader(file);
            Assert.Equal((SampleRate, 1, 16), (rate, channels, bits));
            int bpm = AudioClassifier.ParseBpm(Path.GetFileNameWithoutExtension(file))!.Value;
            long expected = (long)Math.Round(8 * 60.0 / bpm * SampleRate);
            Assert.True(frames == expected, $"{Path.GetFileName(file)}: {frames} フレーム（2小節は {expected}）");
        }
    }

    [Fact]
    public void 出どころの説明がある()
    {
        string credits = File.ReadAllText(Path.Combine(LoopRoot, "CREDITS.md"));
        Assert.Contains("CC0", credits, StringComparison.Ordinal);
        Assert.Contains("tools/loops/make_loops.py", credits, StringComparison.Ordinal);
    }

    /// <summary>WAV の見出し（fmt と data の大きさ）を読む。</summary>
    private static (int Rate, int Channels, int Bits, long Frames) ReadWavHeader(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path), Encoding.ASCII);
        Assert.Equal("RIFF", new string(reader.ReadChars(4)));
        reader.ReadInt32();
        Assert.Equal("WAVE", new string(reader.ReadChars(4)));
        int rate = 0, channels = 0, bits = 0;
        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            string id = new(reader.ReadChars(4));
            int size = reader.ReadInt32();
            if (id == "fmt ")
            {
                reader.ReadInt16();
                channels = reader.ReadInt16();
                rate = reader.ReadInt32();
                reader.ReadInt32();
                reader.ReadInt16();
                bits = reader.ReadInt16();
                reader.BaseStream.Seek(size - 16, SeekOrigin.Current);
            }
            else if (id == "data")
            {
                return (rate, channels, bits, size / (channels * bits / 8));
            }
            else
            {
                reader.BaseStream.Seek(size, SeekOrigin.Current);
            }
        }

        throw new InvalidDataException($"data がありません: {path}");
    }

    private static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MusicSoftware.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("MusicSoftware.slnx が見つかりません。");
    }
}
