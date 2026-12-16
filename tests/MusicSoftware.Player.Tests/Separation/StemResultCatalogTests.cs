using System.Text;
using MusicSoftware.Audio.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>分離済みの結果の記録と一覧（StemResultCatalog・FileStamp）のテスト。</summary>
public class StemResultCatalogTests
{
    private static readonly string Save = SeparationFixture.SaveFolder;
    private static readonly DateTime T1 = new(2026, 12, 14, 1, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime T2 = new(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);
    private static readonly FileStamp Stamp = new(1234, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

    /// <summary>保存先の中に、パートのファイルを持つ結果のフォルダを作る</summary>
    private static string AddResult(SeparationFixture f, string name, params StemKind[] kinds)
    {
        string folder = Path.Combine(Save, name);
        f.Deps.CreateDirectory(folder);
        foreach (StemKind kind in kinds.Length == 0 ? StemKinds.All.ToArray() : kinds)
        {
            f.Files[Path.Combine(folder, StemKinds.FileName(kind))] = [1];
        }

        return folder;
    }

    private static string RecordPath(string folder) => Path.Combine(folder, StemResultCatalog.RecordFileName);

    // ───────────── 作成・記録の読み書き ─────────────

    [Fact]
    public void 引数の誤り()
    {
        var f = new SeparationFixture();
        var catalog = new StemResultCatalog(f.Deps);
        Assert.Throws<ArgumentNullException>(() => new StemResultCatalog(null!));
        Assert.Throws<ArgumentException>(() => catalog.Write(" ", SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, T1));
        Assert.Throws<ArgumentException>(() => catalog.Write(Save, " ", StemLayout.Four, StemVocalMode.Auto, T1));
        Assert.Throws<ArgumentException>(() => catalog.Read(" "));
        Assert.Throws<ArgumentException>(() => catalog.FindStemFiles(" "));
        Assert.Throws<ArgumentException>(() => catalog.List(" "));
        Assert.Throws<ArgumentNullException>(() => catalog.FindSame(null!, SeparationFixture.Song, StemLayout.Four));
        Assert.Throws<ArgumentException>(() => catalog.FindSame([], " ", StemLayout.Four));
        Assert.Throws<ArgumentNullException>(() => catalog.IsSeparated(null!, SeparationFixture.Song));
        Assert.Throws<ArgumentException>(() => catalog.IsSeparated([], " "));
    }

    [Fact]
    public void 記録を書いて読み戻せる_曲の大きさと日時あり()
    {
        var f = new SeparationFixture();
        f.Stamps[SeparationFixture.Song] = Stamp;
        var catalog = new StemResultCatalog(f.Deps);
        string folder = AddResult(f, "曲");

        StemResultRecord written = catalog.Write(folder, SeparationFixture.Song, StemLayout.Six, StemVocalMode.Absent, T1);
        StemResultRecord? read = catalog.Read(folder);

        Assert.Equal(written, read);
        Assert.Equal(1, read!.Version);
        Assert.Equal(SeparationFixture.Song, read.SourcePath);
        Assert.Equal(1234, read.SourceLength);
        Assert.Equal(Stamp.ModifiedUtc, read.SourceModifiedUtc);
        Assert.Equal(StemLayout.Six, read.Layout);
        Assert.Equal(StemVocalMode.Absent, read.VocalMode);
        Assert.Equal(T1, read.SeparatedAtUtc);
        string json = Encoding.UTF8.GetString(f.Files[RecordPath(folder)]);
        Assert.Contains("\"Six\"", json);       // 列挙は名前で書く（人が読んでも分かる）
        Assert.Contains("\"Absent\"", json);
    }

    [Fact]
    public void 記録を書く_曲の大きさと日時が分からなければ_負と最小値()
    {
        var f = new SeparationFixture();
        var catalog = new StemResultCatalog(f.Deps);

        StemResultRecord written = catalog.Write(Save, SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, T1);

        Assert.Equal(-1, written.SourceLength);
        Assert.Equal(DateTime.MinValue, written.SourceModifiedUtc);
    }

    [Fact]
    public void 記録を書けなければ例外()
    {
        var f = new SeparationFixture { OpenWriteThrows = _ => true };
        var catalog = new StemResultCatalog(f.Deps);
        Assert.Throws<IOException>(() => catalog.Write(Save, SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, T1));
    }

    [Fact]
    public void 記録が無ければnull()
    {
        var f = new SeparationFixture();
        Assert.Null(new StemResultCatalog(f.Deps).Read(Save));
    }

    [Theory]
    [InlineData("{ 壊れた")]
    [InlineData("null")]
    [InlineData("{\"Layout\":\"Ten\"}")]
    public void 記録が壊れていればnull(string json)
    {
        var f = new SeparationFixture();
        f.Files[RecordPath(Save)] = Encoding.UTF8.GetBytes(json);
        Assert.Null(new StemResultCatalog(f.Deps).Read(Save));
    }

    public static TheoryData<Exception> ReadErrors => new() { new IOException("使用中"), new UnauthorizedAccessException("権限") };

    [Theory]
    [MemberData(nameof(ReadErrors))]
    public void 記録を読めなければnull(Exception error)
    {
        var f = new SeparationFixture { OpenReadThrows = error };
        f.Files[RecordPath(Save)] = [1];
        Assert.Null(new StemResultCatalog(f.Deps).Read(Save));
    }

    // ───────────── 1つの結果 ─────────────

    [Fact]
    public void パートのファイルが無いフォルダは結果ではない()
    {
        var f = new SeparationFixture();
        Assert.Null(new StemResultCatalog(f.Deps).Load(Path.Combine(Save, "空")));
    }

    [Fact]
    public void 記録がある結果は記録の曲名と日時()
    {
        var f = new SeparationFixture();
        var catalog = new StemResultCatalog(f.Deps);
        string folder = AddResult(f, "曲 (2)", StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Vocals, StemKind.Guitar, StemKind.Piano);
        catalog.Write(folder, Path.Combine("どこか", "好きな曲.flac"), StemLayout.Six, StemVocalMode.Present, T2);

        StemResultEntry entry = catalog.Load(folder)!;

        Assert.Equal(folder, entry.Folder);
        Assert.Equal("好きな曲", entry.SongName);
        Assert.Equal(T2, entry.SeparatedAtUtc);
        Assert.Equal(6, entry.StemCount);
        Assert.NotNull(entry.Record);
    }

    [Fact]
    public void 記録の曲の場所が空ならフォルダ名()
    {
        var f = new SeparationFixture();
        string folder = AddResult(f, "フォルダ名");
        f.Files[RecordPath(folder)] = Encoding.UTF8.GetBytes("{\"SeparatedAtUtc\":\"2026-12-15T01:00:00Z\"}");

        StemResultEntry entry = new StemResultCatalog(f.Deps).Load(folder)!;

        Assert.Equal("フォルダ名", entry.SongName);
        Assert.Equal(T2, entry.SeparatedAtUtc.ToUniversalTime());
    }

    [Fact]
    public void 記録の無い以前の結果はフォルダ名とフォルダの日時()
    {
        var f = new SeparationFixture();
        string folder = AddResult(f, "古い曲", StemKind.Drums, StemKind.Bass, StemKind.Other);
        f.DirectoryTimes[folder] = T1;

        StemResultEntry entry = new StemResultCatalog(f.Deps).Load(folder + Path.DirectorySeparatorChar)!;

        Assert.Equal(folder, entry.Folder);       // 末尾の区切りは取る
        Assert.Equal("古い曲", entry.SongName);
        Assert.Equal(T1, entry.SeparatedAtUtc);
        Assert.Equal(3, entry.StemCount);
        Assert.Null(entry.Record);
    }

    public static TheoryData<Exception> DirectoryTimeErrors => new() { new IOException("無い"), new UnauthorizedAccessException("権限") };

    [Theory]
    [MemberData(nameof(DirectoryTimeErrors))]
    public void フォルダの日時を読めなければ最小値(Exception error)
    {
        var f = new SeparationFixture { DirectoryTimeThrows = error };
        string folder = AddResult(f, "古い曲");
        Assert.Equal(DateTime.MinValue, new StemResultCatalog(f.Deps).Load(folder)!.SeparatedAtUtc);
    }

    // ───────────── 一覧 ─────────────

    [Fact]
    public void 保存先が無ければ空()
    {
        var f = new SeparationFixture();
        Assert.Empty(new StemResultCatalog(f.Deps).List(Save));
    }

    public static TheoryData<Exception> EnumerateErrors => new() { new IOException("読めない"), new UnauthorizedAccessException("権限") };

    [Theory]
    [MemberData(nameof(EnumerateErrors))]
    public void 保存先を読めなければ空(Exception error)
    {
        var f = new SeparationFixture();
        AddResult(f, "曲");
        f.EnumerateThrows = error;
        Assert.Empty(new StemResultCatalog(f.Deps).List(Save));
    }

    [Fact]
    public void 一覧は新しい順_同じ日時はフォルダ名順_パートの無いフォルダは除く()
    {
        var f = new SeparationFixture();
        var catalog = new StemResultCatalog(f.Deps);
        string a = AddResult(f, "A");
        string b = AddResult(f, "B");
        string c = AddResult(f, "C");
        f.Deps.CreateDirectory(Path.Combine(Save, "サンプル置き場"));     // パートのファイルが無い
        catalog.Write(a, SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, T1);
        catalog.Write(b, SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, T2);
        catalog.Write(c, SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, T1);

        IReadOnlyList<StemResultEntry> list = catalog.List(Save);

        Assert.Equal(new[] { b, a, c }, list.Select(e => e.Folder));
    }

    // ───────────── 同じ曲か ─────────────

    [Fact]
    public void 同じ曲を同じ細かさで分離した結果を探す()
    {
        var f = new SeparationFixture();
        f.Stamps[SeparationFixture.Song] = Stamp;
        var catalog = new StemResultCatalog(f.Deps);
        string old = AddResult(f, "記録なし");
        string four = AddResult(f, "曲");
        string six = AddResult(f, "曲 (2)");
        catalog.Write(four, SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, T1);
        catalog.Write(six, SeparationFixture.Song, StemLayout.Six, StemVocalMode.Auto, T2);
        IReadOnlyList<StemResultEntry> list = catalog.List(Save);

        Assert.Equal(four, catalog.FindSame(list, SeparationFixture.Song, StemLayout.Four)!.Folder);
        Assert.Equal(six, catalog.FindSame(list, SeparationFixture.Song, StemLayout.Six)!.Folder);
        Assert.True(catalog.IsSeparated(list, SeparationFixture.Song));
        Assert.Contains(list, e => e.Folder == old);   // 記録の無い結果は同じ曲かどうか分からないので対象外

        string other = Path.Combine(SeparationFixture.Root, "別の曲.mp3");
        f.Stamps[other] = Stamp with { Length = 1 };
        Assert.Null(catalog.FindSame(list, other, StemLayout.Four));
        Assert.False(catalog.IsSeparated(list, other));
    }

    [Fact]
    public void 細かさが違えば同じ曲でも見つからない()
    {
        var f = new SeparationFixture();
        f.Stamps[SeparationFixture.Song] = Stamp;
        var catalog = new StemResultCatalog(f.Deps);
        catalog.Write(AddResult(f, "曲"), SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, T1);

        Assert.Null(catalog.FindSame(catalog.List(Save), SeparationFixture.Song, StemLayout.Six));
    }

    /// <summary>
    /// 同じ曲の判定（複数条件網羅）。条件: A=大きさ・日時が分かる、B=大きさが同じ、C=日時が同じ、D=場所が同じ、E=ファイル名が同じ。
    /// 結果 = A かつ B かつ C かつ（D または E）。
    /// </summary>
    [Theory]
    [InlineData("stamp-null", false)]                // A 偽（以降は評価しない）
    [InlineData("length-diff", false)]               // A 真・B 偽
    [InlineData("time-diff", false)]                 // A 真・B 真・C 偽
    [InlineData("same-path", true)]                  // A・B・C 真・D 真
    [InlineData("same-path-case", true)]             // D 真（大文字・小文字の違いは同じ）
    [InlineData("moved", true)]                      // D 偽・E 真（別のフォルダへ移した）
    [InlineData("moved-case", true)]                 // E 真（大文字・小文字の違いは同じ）
    [InlineData("renamed", false)]                   // D 偽・E 偽
    public void 同じ曲の判定(string pattern, bool expected)
    {
        string original = Path.Combine("音楽", "Song.mp3");
        var record = new StemResultRecord { SourcePath = original, SourceLength = Stamp.Length, SourceModifiedUtc = Stamp.ModifiedUtc };
        (string path, FileStamp? stamp) = pattern switch
        {
            "stamp-null" => (original, null),
            "length-diff" => (original, Stamp with { Length = 99 }),
            "time-diff" => (original, Stamp with { ModifiedUtc = T1 }),
            "same-path" => (original, Stamp),
            "same-path-case" => (Path.Combine("音楽", "SONG.MP3"), Stamp),
            "moved" => (Path.Combine("別の場所", "Song.mp3"), Stamp),
            "moved-case" => (Path.Combine("別の場所", "song.MP3"), Stamp),
            _ => (Path.Combine("音楽", "Other.mp3"), (FileStamp?)Stamp),
        };

        Assert.Equal(expected, StemResultCatalog.IsSameSource(record, path, stamp));
    }

    // ───────────── 本物のファイルの大きさと日時 ─────────────

    [Fact]
    public void 本物のファイルの大きさと日時を読む()
    {
        string path = Path.Combine(Path.GetTempPath(), "stem-stamp-" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, new byte[10]);
        try
        {
            FileStamp stamp = FileStamp.Read(path)!;
            Assert.Equal(10, stamp.Length);
            Assert.Equal(File.GetLastWriteTimeUtc(path), stamp.ModifiedUtc);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Null(FileStamp.Read(path));                 // 無いファイル
        Assert.Null(FileStamp.Read("bad\0name"));          // 使えない名前（ArgumentException）
    }

    [Fact]
    public void 既定の部品で本物のフォルダを一覧にできる()
    {
        string root = Path.Combine(Path.GetTempPath(), "stem-catalog-" + Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(root, "曲");
        Directory.CreateDirectory(folder);
        string song = Path.Combine(root, "曲.wav");
        File.WriteAllBytes(song, new byte[5]);
        File.WriteAllBytes(Path.Combine(folder, "drums.wav"), [1]);
        try
        {
            var deps = new StemSeparationDependencies
            {
                OpenDecoder = _ => throw new NotSupportedException(),
                ModelFolder = root,
                DefaultSaveFolder = root,
            };
            var catalog = new StemResultCatalog(deps);
            Assert.Null(catalog.Load(folder)!.Record);
            Assert.NotEqual(DateTime.MinValue, catalog.Load(folder)!.SeparatedAtUtc);   // フォルダの日時

            catalog.Write(folder, song, StemLayout.Four, StemVocalMode.Auto, T1);
            IReadOnlyList<StemResultEntry> list = catalog.List(root);

            Assert.Single(list);
            Assert.Equal(5, list[0].Record!.SourceLength);
            Assert.True(catalog.IsSeparated(list, song));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
