using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Library;
using MusicSoftware.Browser.Tests.Fakes;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Tests;

/// <summary>タグの読み取り（TagText）。</summary>
public class TagTextTests
{
    [Theory]
    [InlineData(null, new string[0])]
    [InlineData("  ", new string[0])]
    [InlineData("ドラム, ロック、明るい，ゆっくり", new[] { "ドラム", "ロック", "明るい", "ゆっくり" })]
    [InlineData("#lofi ＃chill　夜", new[] { "lofi", "chill", "夜" })]
    [InlineData("Rock rock ROCK", new[] { "Rock" })]
    [InlineData("# ,,  a", new[] { "a" })]
    public void Parse(string? input, string[] expected) => Assert.Equal(expected, TagText.Parse(input));

    [Fact]
    public void Parse_TruncatesLongTag()
    {
        string tag = Assert.Single(TagText.Parse(new string('あ', 25)));
        Assert.Equal(TagText.MaxTagLength, tag.Length);
    }

    [Fact]
    public void Parse_LimitsCount()
    {
        string input = string.Join(",", Enumerable.Range(1, 25).Select(i => "t" + i));
        IReadOnlyList<string> tags = TagText.Parse(input);
        Assert.Equal(TagText.MaxTags, tags.Count);
        Assert.Equal("t20", tags[^1]);
    }

    [Fact]
    public void Format()
    {
        Assert.Equal("a, b", TagText.Format(new[] { "a", "b" }));
        Assert.Equal("", TagText.Format(Array.Empty<string>()));
        Assert.Throws<ArgumentNullException>(() => TagText.Format(null!));
    }
}

/// <summary>保存データの読み書き（AssetLibraryStore）。</summary>
public class AssetLibraryStoreTests
{
    [Fact]
    public void Load_Missing_ReturnsEmpty()
    {
        using var dir = new TempDir();
        var store = new AssetLibraryStore(Path.Combine(dir.Path, "browser"));
        AssetLibraryData data = store.Load();
        Assert.Empty(data.Folders);
        Assert.Empty(data.Items);
    }

    [Fact]
    public void SaveAndLoad_RoundTrip_IgnoresCase()
    {
        using var dir = new TempDir();
        var store = new AssetLibraryStore(Path.Combine(dir.Path, "browser"));
        var data = new AssetLibraryData();
        data.Folders.Add("C:/loops");
        data.Items["file:/A.wav"] = new AssetMetadata { Tags = { "ドラム" }, Favorite = true, KindOverride = AssetKind.Loop };

        Assert.True(store.Save(data));
        AssetLibraryData loaded = store.Load();

        Assert.Equal(new[] { "C:/loops" }, loaded.Folders);
        AssetMetadata meta = loaded.Items["FILE:/a.WAV"];
        Assert.Equal(new[] { "ドラム" }, meta.Tags);
        Assert.True(meta.Favorite);
        Assert.Equal(AssetKind.Loop, meta.KindOverride);
        Assert.Contains("\"Loop\"", File.ReadAllText(store.FilePath));
        Assert.False(File.Exists(store.FilePath + ".tmp"));
    }

    [Fact]
    public void Load_NullsInJson_AreNormalized()
    {
        using var dir = new TempDir();
        var store = new AssetLibraryStore(dir.Path);
        File.WriteAllText(store.FilePath, """{"Version":2,"Folders":[null,"", "x"],"Items":{"a":null,"b":{"Tags":null,"Favorite":true}}}""");

        AssetLibraryData data = store.Load();

        Assert.Equal(2, data.Version);
        Assert.Equal(new[] { "x" }, data.Folders);
        Assert.False(data.Items.ContainsKey("a"));
        Assert.Empty(data.Items["B"].Tags);
    }

    [Fact]
    public void Load_NullDocument_ReturnsEmpty()
    {
        using var dir = new TempDir();
        var store = new AssetLibraryStore(dir.Path);
        File.WriteAllText(store.FilePath, "null");
        AssetLibraryData data = store.Load();
        Assert.Equal(1, data.Version);
        Assert.Empty(data.Items);
    }

    [Fact]
    public void Load_Broken_KeepsCopyAndStartsEmpty()
    {
        using var dir = new TempDir();
        var logger = new FakeLogger();
        var store = new AssetLibraryStore(dir.Path, logger);
        File.WriteAllText(store.FilePath, "{ broken");

        AssetLibraryData data = store.Load();

        Assert.Empty(data.Items);
        Assert.True(File.Exists(Path.Combine(dir.Path, AssetLibraryStore.BrokenFileName)));
        Assert.Contains(logger.Messages, m => m.StartsWith("W:", StringComparison.Ordinal));
    }

    [Fact]
    public void Load_Broken_WithoutLoggerAndCopyFails()
    {
        using var dir = new TempDir();
        var store = new AssetLibraryStore(dir.Path);
        File.WriteAllText(store.FilePath, "{ broken");
        Directory.CreateDirectory(Path.Combine(dir.Path, AssetLibraryStore.BrokenFileName));
        Assert.Empty(store.Load().Items);

        var logger = new FakeLogger();
        Assert.Empty(new AssetLibraryStore(dir.Path, logger).Load().Items);
        Assert.Equal(2, logger.Messages.Count);
    }

    [Fact]
    public void Load_ReadError_StartsEmptyWithoutBrokenCopy()
    {
        using var dir = new TempDir();
        var logger = new FakeLogger();
        var store = new AssetLibraryStore(dir.Path, logger, _ => throw new IOException("使用中"));
        File.WriteAllText(store.FilePath, "{}");

        Assert.Empty(store.Load().Items);
        Assert.False(File.Exists(Path.Combine(dir.Path, AssetLibraryStore.BrokenFileName)));
        Assert.Contains("W:素材ブラウザのデータを読めませんでした", logger.Messages);

        var silent = new AssetLibraryStore(dir.Path, null, _ => throw new UnauthorizedAccessException());
        Assert.Empty(silent.Load().Items);
    }

    [Fact]
    public void Save_Fails_WhenDirectoryIsAFile()
    {
        using var dir = new TempDir();
        string file = dir.File("blocker");
        var logger = new FakeLogger();
        var store = new AssetLibraryStore(file, logger);

        Assert.False(store.Save(new AssetLibraryData()));
        Assert.Contains(logger.Messages, m => m.StartsWith("E:", StringComparison.Ordinal));
        Assert.Throws<ArgumentNullException>(() => store.Save(null!));
        Assert.Throws<ArgumentException>(() => new AssetLibraryStore(" "));
    }
}

/// <summary>タグ・お気に入り・フォルダ・長さの控え（AssetLibrary）。</summary>
public class AssetLibraryTests
{
    [Fact]
    public void TagsFavoriteKind_AreStoredAndEmptyEntriesRemoved()
    {
        var library = new AssetLibrary(new AssetLibraryData());

        Assert.Empty(library.GetTags("k"));
        Assert.False(library.IsFavorite("k"));
        Assert.Null(library.GetKindOverride("k"));

        library.SetTags("k", new[] { "b", "A" });
        library.SetFavorite("K", true);
        library.SetKindOverride("k", AssetKind.OneShot);

        Assert.Equal(new[] { "b", "A" }, library.GetTags("k"));
        Assert.True(library.IsFavorite("k"));
        Assert.Equal(AssetKind.OneShot, library.GetKindOverride("k"));
        Assert.Equal(new[] { "A", "b" }, library.AllTags());

        library.SetTags("k", Array.Empty<string>());
        library.SetFavorite("k", false);
        library.SetKindOverride("k", null);
        Assert.Null(library.Find("k"));
        Assert.Throws<ArgumentNullException>(() => library.SetTags("k", null!));
        Assert.Throws<ArgumentException>(() => library.SetFavorite(" ", true));
    }

    [Fact]
    public void Constructor_RebuildsCaseInsensitiveDictionary()
    {
        var data = new AssetLibraryData();
        data.Items["Key"] = new AssetMetadata { Favorite = true };
        var library = new AssetLibrary(data);
        Assert.True(library.IsFavorite("KEY"));
        Assert.Throws<ArgumentNullException>(() => new AssetLibrary((AssetLibraryData)null!));
    }

    [Fact]
    public void Durations_CacheSnapshotAndApply()
    {
        using var dir = new TempDir();
        var store = new AssetLibraryStore(dir.Path);
        var library = new AssetLibrary(store);

        library.CacheDuration("a", 10, 20, null);
        Assert.Null(library.Find("a"));

        library.CacheDuration("a", 10, 20, TimeSpan.FromSeconds(3));
        Assert.True(library.TryGetCachedDuration("a", 10, 20, out TimeSpan? hit));
        Assert.Equal(TimeSpan.FromSeconds(3), hit);
        Assert.False(library.TryGetCachedDuration("a", 11, 20, out TimeSpan? miss1));
        Assert.Null(miss1);
        Assert.False(library.TryGetCachedDuration("a", 10, 21, out _));
        Assert.False(library.TryGetCachedDuration("none", 10, 20, out _));
        library.SetFavorite("fav", true);
        Assert.False(library.TryGetCachedDuration("fav", 0, 0, out _));

        IReadOnlyDictionary<string, CachedDuration> snapshot = library.SnapshotDurations();
        Assert.Single(snapshot);
        Assert.Equal(new CachedDuration(10, 20, TimeSpan.FromSeconds(3)), snapshot["A"]);

        // 1件もなければ保存しない
        File.Delete(store.FilePath);
        library.ApplyDurations(Array.Empty<DurationUpdate>());
        Assert.False(File.Exists(store.FilePath));

        library.ApplyDurations(new[] { new DurationUpdate("b", 1, 2, TimeSpan.FromSeconds(4)) });
        Assert.True(File.Exists(store.FilePath));
        Assert.True(new AssetLibrary(store).TryGetCachedDuration("b", 1, 2, out _));
        Assert.Throws<ArgumentNullException>(() => library.ApplyDurations(null!));
    }

    [Fact]
    public void Durations_IncompleteEntriesAreIgnored()
    {
        var data = new AssetLibraryData();
        data.Items["noSeconds"] = new AssetMetadata { FileSize = 1, ModifiedTicks = 2, Favorite = true };
        data.Items["noSize"] = new AssetMetadata { DurationSeconds = 3, ModifiedTicks = 2 };
        data.Items["noTicks"] = new AssetMetadata { DurationSeconds = 3, FileSize = 1 };
        var library = new AssetLibrary(data);

        Assert.False(library.TryGetCachedDuration("noSeconds", 1, 2, out _));
        Assert.Empty(library.SnapshotDurations());
    }

    [Fact]
    public void Folders_AddRemove()
    {
        var library = new AssetLibrary(new AssetLibraryData());

        Assert.Equal(FolderAddResult.Invalid, library.AddFolder(null));
        Assert.Equal(FolderAddResult.Invalid, library.AddFolder("  "));
        Assert.Equal(FolderAddResult.Added, library.AddFolder(" C:/Loops "));
        Assert.Equal(FolderAddResult.Duplicate, library.AddFolder("c:/loops"));
        Assert.Equal(new[] { "C:/Loops" }, library.Folders);

        Assert.False(library.RemoveFolder("D:/none"));
        Assert.True(library.RemoveFolder("c:/LOOPS"));
        Assert.Empty(library.Folders);
    }

    [Fact]
    public void Save_ReportsFailure()
    {
        using var dir = new TempDir();
        var library = new AssetLibrary(new AssetLibraryData(), new AssetLibraryStore(dir.File("blocker")));
        library.SetFavorite("a", true);
        Assert.True(library.LastSaveFailed);
    }
}
