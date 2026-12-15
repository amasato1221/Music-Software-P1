using System.Reflection;
using System.Text;
using System.Xml.Linq;
using MusicSoftware.Core.Help;

namespace MusicSoftware.Core.Tests;

/// <summary>ライセンス一覧の読み取り（ThirdPartyNotices、Issue #177）のテスト。</summary>
public class ThirdPartyNoticesTests
{
    [Fact]
    public void Read_埋め込んだ一覧を読む()
    {
        var assembly = new FakeAssembly(() => new MemoryStream(Encoding.UTF8.GetBytes("# ライセンス一覧\n- A")));
        Assert.Equal("# ライセンス一覧\n- A", ThirdPartyNotices.Read(assembly));
        Assert.Equal(ThirdPartyNotices.ResourceName, assembly.RequestedName);
    }

    [Fact]
    public void Read_埋め込まれていなければnull()
    {
        Assert.Null(ThirdPartyNotices.Read(new FakeAssembly(() => null)));
    }

    public static TheoryData<Exception> ReadableErrors => new()
    {
        new IOException("読めない"),
        new FileLoadException("読み込めない"),
        new BadImageFormatException("壊れている"),
    };

    [Theory]
    [MemberData(nameof(ReadableErrors))]
    public void Read_読めない例外はnull(Exception error)
    {
        Assert.Null(ThirdPartyNotices.Read(new FakeAssembly(() => throw error)));
    }

    [Fact]
    public void Read_ほかの例外はそのまま投げる()
    {
        Assert.Throws<InvalidOperationException>(() => ThirdPartyNotices.Read(new FakeAssembly(() => throw new InvalidOperationException())));
    }

    [Fact]
    public void Read_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ThirdPartyNotices.Read(null!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    [InlineData("見出しのない文\n- 箇条書き")]
    [InlineData("<!--\n# コメントの中の見出し\n-->\n本文だけ")]
    public void ToPage_読めないときは読めなかった旨のページ(string? markdown)
    {
        UserGuidePage page = ThirdPartyNotices.ToPage(markdown);
        Assert.Equal(ThirdPartyNotices.Title, page.Title);
        Assert.Equal(ThirdPartyNotices.MissingBody, page.Body);
        Assert.Null(page.ModeId);
    }

    [Fact]
    public void ToPage_書き方の決まりのコメントを外して見出しと箇条書きを置き換える()
    {
        const string md = "# ライセンス一覧\n\n前書き\n\n<!--\n  決まり1\n  決まり2\n-->\n\n## 部品\n\n- **NAudio**：MIT License。<!-- 1行のコメント -->パッケージ `NAudio`\n";
        UserGuidePage page = ThirdPartyNotices.ToPage(md);
        Assert.Equal("ライセンス一覧", page.Title);
        Assert.Equal("前書き\n\n\n\n■ 部品\n\n・NAudio：MIT License。パッケージ NAudio", page.Body);
    }

    [Fact]
    public void CodeSpans_囲んだ文字を出てくる順に重なりなく返し_コメントの中は数えない()
    {
        const string md = "<!-- `コメント` -->\n`B` と ` A ` と `B`\n`途中で\n改行` ``";
        Assert.Equal(new[] { "B", "A" }, ThirdPartyNotices.CodeSpans(md));
        Assert.Empty(ThirdPartyNotices.CodeSpans("囲みなし"));
        Assert.Throws<ArgumentNullException>(() => ThirdPartyNotices.CodeSpans(null!));
    }

    // 判定「item == path || (isFolder && path.StartsWith(item))」の複数条件の組み合わせ
    [Theory]
    [InlineData("a/b.wav", "a/b.wav", true)] // 同じパス（ファイル）：T・F・-
    [InlineData("a/", "a/", true)] // 同じパス（フォルダ）：T・T・-
    [InlineData("a/x/b.wav", "a/", true)] // フォルダの中：F・T・T
    [InlineData("b/c.wav", "a/", false)] // フォルダの外：F・T・F
    [InlineData("a/b.wav.bak", "a/b.wav", false)] // フォルダではない（/ で終わらない）：F・F・-
    [InlineData("a\\x\\b.wav", "a/", true)] // パスの \ を / とみなす
    [InlineData("a/x/b.wav", "a\\", true)] // 一覧の \ を / とみなす
    [InlineData("A/b.wav", "a/", false)] // 大文字・小文字は区別する
    public void IsListedPath_同じパスかフォルダの中なら載っている(string path, string listed, bool expected)
    {
        Assert.Equal(expected, ThirdPartyNotices.IsListedPath(path, new[] { listed }));
    }

    [Fact]
    public void IsListedPath_どれか1つに当てはまればよく_空なら載っていない()
    {
        Assert.True(ThirdPartyNotices.IsListedPath("c/d.otf", new[] { "a/", "NAudio", "c/" }));
        Assert.False(ThirdPartyNotices.IsListedPath("c/d.otf", Array.Empty<string>()));
        Assert.Throws<ArgumentNullException>(() => ThirdPartyNotices.IsListedPath(null!, Array.Empty<string>()));
        Assert.Throws<ArgumentNullException>(() => ThirdPartyNotices.IsListedPath("a", null!));
    }

    /// <summary>埋め込みリソースの読み出しだけを差し替えた Assembly。</summary>
    private sealed class FakeAssembly(Func<Stream?> open) : Assembly
    {
        public string? RequestedName { get; private set; }

        public override Stream? GetManifestResourceStream(string name)
        {
            RequestedName = name;
            return open();
        }
    }
}

/// <summary>
/// リポジトリの THIRD-PARTY-NOTICES.md が実際の同梱物と合っているか（Issue #177 の改善案3）。
/// 部品・音・フォント・モデルを足したのに一覧を直し忘れると、ここが失敗する。
/// </summary>
public class ThirdPartyNoticesRepositoryTests
{
    /// <summary>同梱物として調べるファイルの種類（音・フォント・AI モデル）</summary>
    private static readonly string[] AssetExtensions = [".sf2", ".sf3", ".otf", ".ttf", ".onnx", ".wav", ".flac", ".ogg", ".mp3", ".aif", ".aiff", ".mid"];

    private static readonly string Root = FindRepoRoot();

    private static readonly IReadOnlyList<string> Listed = ThirdPartyNotices.CodeSpans(File.ReadAllText(Path.Combine(Root, ThirdPartyNotices.ResourceName)));

    [Fact]
    public void アプリが参照しているNuGetの部品はすべて一覧に載っている()
    {
        string[] packages = SourceProjects()
            .SelectMany(p => XDocument.Load(p).Descendants("PackageReference"))
            .Select(e => (string?)e.Attribute("Include"))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        // 探し方が壊れて 0 件になっていないこと
        Assert.Contains("NAudio", packages);
        string[] missing = packages.Where(p => !Listed.Contains(p)).ToArray();
        Assert.True(missing.Length == 0, "THIRD-PARTY-NOTICES.md に載っていない部品があります（`パッケージ名` で書き足してください）:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void 一覧のパッケージ名は版の一元管理に実在する()
    {
        var known = XDocument.Load(Path.Combine(Root, "Directory.Packages.props"))
            .Descendants("PackageVersion")
            .Select(e => (string?)e.Attribute("Include"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        string[] unknownNames = Listed.Where(s => !s.Contains('/', StringComparison.Ordinal) && !IsFileName(s) && !known.Contains(s)).ToArray();
        Assert.True(unknownNames.Length == 0, "Directory.Packages.props に無いパッケージ名が一覧にあります（外した部品は一覧からも消してください）:\n" + string.Join("\n", unknownNames));
    }

    [Fact]
    public void 同梱する音とフォントとモデルはすべて一覧の置き場所に入っている()
    {
        string src = Path.Combine(Root, "src");
        string[] assets = Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories)
            .Where(f => AssetExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Select(f => Path.GetRelativePath(Root, f).Replace('\\', '/'))
            .Where(f => !f.Contains("/bin/", StringComparison.Ordinal) && !f.Contains("/obj/", StringComparison.Ordinal))
            .ToArray();

        // 探し方が壊れて 0 件になっていないこと（音源・フォント・ドラム・モデルがある）
        Assert.True(assets.Length >= 4, $"同梱物が {assets.Length} 件しか見つかりません");
        string[] missing = assets.Where(a => !ThirdPartyNotices.IsListedPath(a, Listed)).ToArray();
        Assert.True(missing.Length == 0, "THIRD-PARTY-NOTICES.md に置き場所が載っていない同梱物があります:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void 一覧の置き場所はリポジトリに実在する()
    {
        string[] paths = Listed.Where(s => s.Contains('/', StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(paths);
        string[] missing = paths.Where(p => !File.Exists(Path.Combine(Root, p)) && !Directory.Exists(Path.Combine(Root, p))).ToArray();
        Assert.True(missing.Length == 0, "一覧に書いた置き場所がリポジトリにありません:\n" + string.Join("\n", missing));
    }

    [Theory]
    [InlineData("src/MusicSoftware.App/MusicSoftware.App.csproj")]
    [InlineData("src/MusicSoftware.App.Avalonia/MusicSoftware.App.Avalonia.csproj")]
    public void WPF版とMac版のアプリに一覧を同じ名前で埋め込む(string project)
    {
        bool embedded = XDocument.Load(Path.Combine(Root, project))
            .Descendants("EmbeddedResource")
            .Any(e => (string?)e.Attribute("LogicalName") == ThirdPartyNotices.ResourceName
                && ((string?)e.Attribute("Include"))?.Replace('\\', '/') == "../../" + ThirdPartyNotices.ResourceName);
        Assert.True(embedded, $"{project} に {ThirdPartyNotices.ResourceName} の埋め込みがありません");
    }

    [Fact]
    public void リポジトリの一覧は画面向けに読める()
    {
        UserGuidePage page = ThirdPartyNotices.ToPage(File.ReadAllText(Path.Combine(Root, ThirdPartyNotices.ResourceName)));
        Assert.Equal(ThirdPartyNotices.Title, page.Title);
        Assert.DoesNotContain("<!--", page.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("`", page.Body, StringComparison.Ordinal);
        foreach (string name in new[] { "GeneralUser GS", "Bravura", "Basic Pitch", "HTDemucs", "yt-dlp", "FFmpeg", "Deno", "TagLib#" })
        {
            Assert.Contains(name, page.Body, StringComparison.Ordinal);
        }
    }

    /// <summary>一覧に書いたファイル名（nmp.onnx など。パッケージ名ではない）。</summary>
    private static bool IsFileName(string span) => AssetExtensions.Contains(Path.GetExtension(span).ToLowerInvariant());

    /// <summary>アプリに入るプロジェクト（src の下。テスト・道具は除く）。</summary>
    private static IEnumerable<string> SourceProjects() =>
        Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories);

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
