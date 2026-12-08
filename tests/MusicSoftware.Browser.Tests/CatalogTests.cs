using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Tests.Fakes;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Tests;

/// <summary>種類の推定（AudioClassifier.Classify）。判定条件・複数条件網羅は テスト仕様書 3.1。</summary>
public class AudioClassifierTests
{
    [Theory]
    // 決まった種類があれば、名前・長さに関係なくそれ（BC-01）
    [InlineData("drum loop", 10.0, AssetKind.OneShot, AssetKind.OneShot)]
    // 名前に loop（大文字・小文字を区別しない）／ループ（BC-02）
    [InlineData("Beat_LOOP_01", 0.5, null, AssetKind.Loop)]
    [InlineData("ギターループ", null, null, AssetKind.Loop)]
    // loop と oneshot の両方 → loop が先（BC-03）
    [InlineData("loop oneshot", 0.5, null, AssetKind.Loop)]
    // oneshot の各表記（BC-04）
    [InlineData("kick_oneshot", 30.0, null, AssetKind.OneShot)]
    [InlineData("kick one-shot", 30.0, null, AssetKind.OneShot)]
    [InlineData("kick one_shot", 30.0, null, AssetKind.OneShot)]
    [InlineData("kick One Shot", 30.0, null, AssetKind.OneShot)]
    [InlineData("キックワンショット", 30.0, null, AssetKind.OneShot)]
    // 長さがわからない（BC-05）
    [InlineData("song", null, null, AssetKind.LongAudio)]
    // 長さの境界（BC-06～09）
    [InlineData("a", 1.999, null, AssetKind.OneShot)]
    [InlineData("a", 2.0, null, AssetKind.Loop)]
    [InlineData("a", 60.0, null, AssetKind.Loop)]
    [InlineData("a", 60.001, null, AssetKind.LongAudio)]
    public void Classify(string name, double? seconds, AssetKind? fixedKind, AssetKind expected)
    {
        TimeSpan? duration = seconds is double s ? TimeSpan.FromSeconds(s) : null;
        Assert.Equal(expected, AudioClassifier.Classify(name, duration, fixedKind));
    }

    [Fact]
    public void Classify_NullName_Throws() =>
        Assert.Throws<ArgumentNullException>(() => AudioClassifier.Classify(null!, null));

    [Theory]
    [InlineData("beat_120bpm", 120)]
    [InlineData("beat 95 BPM", 95)]
    [InlineData("beat-128-bpm", 128)]
    [InlineData("BPM_90_drums", 90)]
    [InlineData("bpm140", 140)]
    [InlineData("loop 40bpm", 40)]
    [InlineData("loop 300bpm", 300)]
    [InlineData("loop 39bpm", null)]
    [InlineData("loop 301bpm", null)]
    [InlineData("loop 1200bpm", null)]
    [InlineData("bpm 1200", null)]
    [InlineData("no tempo 120", null)]
    [InlineData("", null)]
    public void ParseBpm(string name, int? expected) => Assert.Equal(expected, AudioClassifier.ParseBpm(name));

    [Fact]
    public void ParseBpm_Null_Throws() => Assert.Throws<ArgumentNullException>(() => AudioClassifier.ParseBpm(null!));
}

/// <summary>音声ファイルを探す（AudioFileScanner）。</summary>
public class AudioFileScannerTests
{
    [Theory]
    [InlineData("a.wav", true)]
    [InlineData("a.WAV", true)]
    [InlineData("a.mp3", true)]
    [InlineData("a.flac", true)]
    [InlineData("a.m4a", true)]
    [InlineData("a.aif", true)]
    [InlineData("a.aiff", true)]
    [InlineData("a.wma", true)]
    [InlineData("a.txt", false)]
    [InlineData("a", false)]
    public void IsAudioFile(string path, bool expected) => Assert.Equal(expected, AudioFileScanner.IsAudioFile(path));

    [Fact]
    public void IsAudioFile_Null_Throws() => Assert.Throws<ArgumentNullException>(() => AudioFileScanner.IsAudioFile(null!));

    [Fact]
    public void Scan_MissingOrEmptyFolder_ReturnsEmpty()
    {
        Assert.Empty(AudioFileScanner.Scan(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid())).Files);
        Assert.Empty(AudioFileScanner.Scan("   ").Files);
        Assert.Throws<ArgumentNullException>(() => AudioFileScanner.Scan(null!));
    }

    [Fact]
    public void Scan_FindsAudioInSubfolders_SkipsOthersAndHidden()
    {
        using var dir = new TempDir();
        string a = dir.File("a.wav", 10);
        dir.File("sub/b.mp3");
        dir.File("readme.txt");
        string hidden = dir.File(".hidden.wav");
        // Windows では先頭の「.」だけでは隠しファイルにならないため、隠し属性も付ける
        File.SetAttributes(hidden, File.GetAttributes(hidden) | FileAttributes.Hidden);

        AudioFileScanResult result = AudioFileScanner.Scan(dir.Path);

        Assert.False(result.Truncated);
        Assert.Equal(2, result.Files.Count);
        AudioFileEntry entry = result.Files.Single(f => f.FullPath == a);
        Assert.Equal(10, entry.Size);
        Assert.Equal(File.GetLastWriteTimeUtc(a).Ticks, entry.ModifiedTicks);
    }

    [Fact]
    public void Scan_StopsAtLimit()
    {
        using var dir = new TempDir();
        dir.File("1.wav");
        dir.File("2.wav");
        dir.File("3.wav");

        AudioFileScanResult limited = AudioFileScanner.Scan(dir.Path, 2);
        AudioFileScanResult exact = AudioFileScanner.Scan(dir.Path, 3);

        Assert.True(limited.Truncated);
        Assert.Equal(2, limited.Files.Count);
        Assert.False(exact.Truncated);
        Assert.Equal(3, exact.Files.Count);
    }

    [Fact]
    public void Scan_Cancelled_Throws()
    {
        using var dir = new TempDir();
        dir.File("1.wav");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => AudioFileScanner.Scan(dir.Path, 10, cts.Token));
    }
}

/// <summary>WAV の長さ（WavInfoReader）。</summary>
public class WavInfoReaderTests
{
    [Fact]
    public void GetDuration_Wav_ReturnsLength()
    {
        using var dir = new TempDir();
        string path = dir.Wav("a.wav", 1.5);
        Assert.Equal(1.5, new WavInfoReader().GetDuration(path)!.Value.TotalSeconds, 3);
    }

    [Fact]
    public void GetDuration_NotWavOrBroken_ReturnsNull()
    {
        using var dir = new TempDir();
        var reader = new WavInfoReader();
        Assert.Null(reader.GetDuration(dir.File("a.mp3")));
        Assert.Null(reader.GetDuration(dir.File("broken.wav", 8)));
        Assert.Null(reader.GetDuration(Path.Combine(dir.Path, "missing.wav")));
        Assert.Throws<ArgumentNullException>(() => reader.GetDuration(null!));
    }
}

/// <summary>音声フォルダから一覧を作る（AudioCatalogBuilder）。</summary>
public class AudioCatalogBuilderTests
{
    private static readonly IReadOnlyDictionary<string, CachedDuration> NoCache = new Dictionary<string, CachedDuration>();

    [Fact]
    public void Build_ClassifiesTagsAndSkipsDuplicates()
    {
        using var dir = new TempDir();
        dir.File("drums/kick.wav");
        dir.File("drums/beat 120bpm.wav");
        var reader = new FakeInfoReader();
        reader.Durations["beat 120bpm.wav"] = TimeSpan.FromSeconds(8);
        var builder = new AudioCatalogBuilder(reader);
        var folders = new[]
        {
            new AssetFolder("ドラム", Path.Combine(dir.Path, "drums"), true, AssetKind.OneShot, "ドラム"),
            new AssetFolder("全部", dir.Path, false),
        };

        AudioCatalog catalog = builder.Build(folders, NoCache);

        // 2つ目のフォルダ（親フォルダ）でも同じファイルが見つかるが、1件ずつだけ
        Assert.Equal(2, catalog.Items.Count);
        Assert.All(catalog.Items, i => Assert.Equal("ドラム", i.SourceName));
        Assert.All(catalog.Items, i => Assert.Equal(new[] { "ドラム" }, i.AutoTags));
        Assert.All(catalog.Items, i => Assert.Equal(AssetKind.OneShot, i.DetectedKind));
        AssetItem beat = catalog.Items.Single(i => i.Name == "beat 120bpm");
        Assert.Equal(120, beat.Bpm);
        Assert.Equal(TimeSpan.FromSeconds(8), beat.Duration);
        Assert.Equal(2, catalog.NewDurations.Count);
        Assert.Empty(catalog.TruncatedFolders);
    }

    [Fact]
    public void Build_WithoutFixedKind_UsesDurationAndNoAutoTag()
    {
        using var dir = new TempDir();
        dir.File("a.wav");
        var reader = new FakeInfoReader();
        reader.Durations["a.wav"] = TimeSpan.FromSeconds(10);

        AudioCatalog catalog = new AudioCatalogBuilder(reader).Build(new[] { new AssetFolder("x", dir.Path, false) }, NoCache);

        AssetItem item = Assert.Single(catalog.Items);
        Assert.Equal(AssetKind.Loop, item.DetectedKind);
        Assert.Empty(item.AutoTags);
        Assert.Null(item.Bpm);
    }

    [Fact]
    public void Build_UsesCacheOnlyWhenSizeAndTimeMatch()
    {
        using var dir = new TempDir();
        string a = dir.File("a.wav", 4);
        string b = dir.File("b.wav", 4);
        string c = dir.File("c.wav", 4);
        long ticks = File.GetLastWriteTimeUtc(a).Ticks;
        var cache = new Dictionary<string, CachedDuration>(StringComparer.OrdinalIgnoreCase)
        {
            [AssetItem.FileKey(a)] = new(4, ticks, TimeSpan.FromSeconds(30)),            // 一致 → 控えを使う
            [AssetItem.FileKey(b)] = new(5, File.GetLastWriteTimeUtc(b).Ticks, TimeSpan.FromSeconds(30)), // 大きさが違う
            [AssetItem.FileKey(c)] = new(4, 1, TimeSpan.FromSeconds(30)),                // 日時が違う
        };
        var reader = new FakeInfoReader();

        AudioCatalog catalog = new AudioCatalogBuilder(reader).Build(new[] { new AssetFolder("x", dir.Path, false) }, cache);

        Assert.Equal(TimeSpan.FromSeconds(30), catalog.Items.Single(i => i.Name == "a").Duration);
        Assert.Equal(2, reader.Calls.Count);
        Assert.DoesNotContain(a, reader.Calls);
        Assert.Equal(2, catalog.NewDurations.Count);
    }

    [Fact]
    public void Build_TruncatedAndUnreadableFolders()
    {
        var builder = new AudioCatalogBuilder(new FakeInfoReader(), 1, (path, max, _) => path switch
        {
            "bad" => throw new IOException("読めない"),
            "denied" => throw new UnauthorizedAccessException(),
            "arg" => throw new ArgumentException("x"),
            _ => new AudioFileScanResult(new[] { new AudioFileEntry("/x/a.wav", 1, 1) }, max == 1),
        });
        var folders = new[]
        {
            new AssetFolder("壊れ", "bad", false),
            new AssetFolder("拒否", "denied", false),
            new AssetFolder("引数", "arg", false),
            new AssetFolder("多い", "many", false),
        };

        AudioCatalog catalog = builder.Build(folders, NoCache);

        Assert.Single(catalog.Items);
        Assert.Equal(new[] { "多い" }, catalog.TruncatedFolders);
    }

    [Fact]
    public void Constructor_And_Build_NullArguments()
    {
        Assert.Throws<ArgumentNullException>(() => new AudioCatalogBuilder(null!));
        var builder = new AudioCatalogBuilder(new FakeInfoReader());
        Assert.Throws<ArgumentNullException>(() => builder.Build(null!, NoCache));
        Assert.Throws<ArgumentNullException>(() => builder.Build(Array.Empty<AssetFolder>(), null!));
    }
}

/// <summary>素材1つ分（AssetItem）。</summary>
public class AssetItemTests
{
    [Fact]
    public void Constructor_Defaults()
    {
        var item = new AssetItem("k", AssetKind.Loop, "名前", null!);
        Assert.Equal("", item.SourceName);
        Assert.Empty(item.AutoTags);
        Assert.Null(item.FilePath);
        Assert.Null(item.PreviewPreset);
        Assert.Throws<ArgumentException>(() => new AssetItem(" ", AssetKind.Loop, "n", "s"));
        Assert.Throws<ArgumentException>(() => new AssetItem("k", AssetKind.Loop, "", "s"));
    }

    [Fact]
    public void FromReference_FileAndNamed()
    {
        AssetItem file = AssetItem.FromReference(new AssetReference(AssetKind.Loop, "a", "/x/a.wav"), "録音");
        AssetItem named = AssetItem.FromReference(new AssetReference(AssetKind.SynthPreset, "ベース", null, "ベース"), "シンセ");

        Assert.Equal("file:/x/a.wav", file.Key);
        Assert.Equal("synthpreset:ベース", named.Key);
        Assert.Equal("ベース", named.PreviewPreset);
        Assert.Equal("シンセ", named.SourceName);
        Assert.Throws<ArgumentNullException>(() => AssetItem.FromReference(null!, "x"));
    }
}
