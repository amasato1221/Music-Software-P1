namespace MusicSoftware.ManualBuilder.Tests;

/// <summary>原稿から説明書の HTML を作る（テスト仕様書 2.4）。</summary>
public class ManualDocumentTests
{
    private static readonly DateOnly Today = new(2026, 12, 12);

    /// <summary>原稿 2 つ（差し込み・書き分け・写真あり）と写真 1 枚のフォルダを作る。</summary>
    private static (ManualOptions Options, TempDir Dir) Prepare(TargetPlatform platform, bool icon = false)
    {
        var dir = new TempDir();
        dir.Write("guide/01_x.md", "\n# 差し込む章の見出し\n<!-- mode: x -->\n差し込んだ本文\n");
        dir.Write("manual/README.md", "# 原稿の説明（説明書には入れない）");
        dir.Write("manual/00_a.md", "# はじめに\n\n{{OS}} 版の説明\n\n## できること\n\n::: windows\nWindows だけ\n:::\n::: mac\nMac だけ\n:::\n");
        dir.Write("manual/10_b.md", "# プレイヤー\n\n::: screen s 画面\n1 a.b 部品\n\n2 none 写っていない\n:::\n\n::: include ../guide/01_x.md\n\n### 小見出し\n");
        dir.WritePng("img/s.png", 200, 100);
        dir.Write("img/s.json", """{"targets":{"a.b":{"x":20,"y":10,"width":50,"height":30}}}""");
        string? iconPath = icon ? dir.Write("icon.svg", "<svg id=\"icon\"></svg>") : null;
        var options = new ManualOptions
        {
            Platform = platform,
            SourceDir = Path.Combine(dir.Path, "manual"),
            ImagesDir = Path.Combine(dir.Path, "img"),
            Version = "0.14.0",
            IconPath = iconPath,
            HtmlPath = "x.html",
        };
        return (options, dir);
    }

    [Fact]
    public void 表紙_目次_本文を作る_Windows版()
    {
        (ManualOptions options, TempDir dir) = Prepare(TargetPlatform.Windows, icon: true);
        using (dir)
        {
            ManualResult result = ManualDocument.Build(options, Today);
            string html = result.Html;
            Assert.StartsWith("<!DOCTYPE html>", html, StringComparison.Ordinal);
            Assert.Contains("<title>Music Software P1 説明書（Windows 版）</title>", html, StringComparison.Ordinal);
            Assert.Contains("<body class=\"windows\">", html, StringComparison.Ordinal);
            Assert.Contains("<div class=\"cover-icon\"><svg id=\"icon\"></svg></div>", html, StringComparison.Ordinal);
            Assert.Contains("説明書（Windows 版）", html, StringComparison.Ordinal);
            Assert.Contains("版 0.14.0<br />作成日 2026年12月12日", html, StringComparison.Ordinal);
            Assert.Contains("@page", html, StringComparison.Ordinal);                     // 見た目（css）を埋め込む

            // 目次：h1・h2 だけ。名前の順（00 → 10）。README は入れない
            Assert.Contains("<li class=\"toc-1\"><a href=\"#sec-1\">はじめに</a></li>", html, StringComparison.Ordinal);
            Assert.Contains("<li class=\"toc-2\"><a href=\"#sec-2\">できること</a></li>", html, StringComparison.Ordinal);
            Assert.Contains("<li class=\"toc-1\"><a href=\"#sec-3\">プレイヤー</a></li>", html, StringComparison.Ordinal);
            Assert.DoesNotContain("小見出し</a>", html, StringComparison.Ordinal);
            Assert.DoesNotContain("原稿の説明", html, StringComparison.Ordinal);
            Assert.Contains("<h1 id=\"sec-1\">はじめに</h1>", html, StringComparison.Ordinal);
            Assert.Contains("<h3>小見出し</h3>", html, StringComparison.Ordinal);

            // 書き分けと置き換え
            Assert.Contains("Windows 版の説明", html, StringComparison.Ordinal);
            Assert.Contains("Windows だけ", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Mac だけ", html, StringComparison.Ordinal);

            // 写真（番号の枠）と差し込み（先頭の見出しは除く）
            Assert.Contains("<figure class=\"shot\">", html, StringComparison.Ordinal);
            Assert.Contains("<figcaption>画面</figcaption>", html, StringComparison.Ordinal);
            Assert.Contains("差し込んだ本文", html, StringComparison.Ordinal);
            Assert.DoesNotContain("差し込む章の見出し", html, StringComparison.Ordinal);
            Assert.True(html.IndexOf("<figure", StringComparison.Ordinal) < html.IndexOf("差し込んだ本文", StringComparison.Ordinal));
            Assert.Single(result.Warnings);
        }
    }

    [Fact]
    public void Mac版_アイコンなし()
    {
        (ManualOptions options, TempDir dir) = Prepare(TargetPlatform.Mac);
        using (dir)
        {
            string html = ManualDocument.Build(options, Today).Html;
            Assert.Contains("<body class=\"mac\">", html, StringComparison.Ordinal);
            Assert.Contains("Mac だけ", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Windows だけ", html, StringComparison.Ordinal);
            Assert.DoesNotContain("<div class=\"cover-icon\">", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void アイコンが見つからなければエラー()
    {
        (ManualOptions options, TempDir dir) = Prepare(TargetPlatform.Mac);
        using (dir)
        {
            var ex = Assert.Throws<ManualException>(() => ManualDocument.Build(options with { IconPath = "none.svg" }, Today));
            Assert.Equal("表紙のアイコンがありません：none.svg", ex.Message);
        }
    }

    [Fact]
    public void 原稿のフォルダがなければエラー() =>
        Assert.Equal("原稿のフォルダがありません：/none/dir",
            Assert.Throws<ManualException>(() => ManualDocument.Build(new ManualOptions { SourceDir = "/none/dir", ImagesDir = "i" }, Today)).Message);

    [Fact]
    public void 原稿がREADMEだけならエラー()
    {
        using var dir = new TempDir();
        dir.Write("readme.md", "x");    // 大文字小文字は区別しない
        var ex = Assert.Throws<ManualException>(() => ManualDocument.Build(new ManualOptions { SourceDir = dir.Path, ImagesDir = dir.Path }, Today));
        Assert.StartsWith("原稿（*.md）がありません：", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 引数がnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ManualDocument.Build(null!, Today));
        Assert.Throws<ArgumentNullException>(() => ManualDocument.ExpandIncludes(null!, ".", "a"));
        Assert.Throws<ArgumentNullException>(() => ManualDocument.ExpandScreens(null!, new ShotStore("."), new List<string>(), "a"));
        Assert.Throws<ArgumentNullException>(() => ManualDocument.ExpandScreens("", null!, new List<string>(), "a"));
    }

    [Fact]
    public void 差し込むファイルがなければエラー()
    {
        using var dir = new TempDir();
        var ex = Assert.Throws<ManualException>(() => ManualDocument.ExpandIncludes("::: include ../none.md", dir.Path, "a.md"));
        Assert.Equal("a.md：差し込むファイルがありません：../none.md", ex.Message);
    }

    [Theory]
    [InlineData("\n\n# 見出し\n本文", "本文")]          // 前の空行と見出しを除く
    [InlineData("本文\n# 見出し", "本文\n# 見出し")]     // 先頭が見出しでなければそのまま
    [InlineData("## 節\n本文", "## 節\n本文")]          // 「##」は章の見出しではない
    [InlineData("\n\n", "\n\n")]                         // 空
    public void 先頭の見出しを除く(string text, string expected) => Assert.Equal(expected, ManualDocument.DropFirstTitle(text));

    [Theory]
    [InlineData("::: note\nx\n", "a.md：知らない指定、または対応する始まりのない「:::」です：::: note")]
    [InlineData("x\n:::\n", "a.md：知らない指定、または対応する始まりのない「:::」です：:::")]
    [InlineData("::: screen s\n1 a b\n", "a.md：::: screen s が閉じられていません。")]
    public void 写真の指定の誤りはエラー(string text, string message)
    {
        using var dir = new TempDir();
        var ex = Assert.Throws<ManualException>(() => ManualDocument.ExpandScreens(text, new ShotStore(dir.Path), new List<string>(), "a.md"));
        Assert.Equal(message, ex.Message);
    }

    [Fact]
    public void 見出しに番号を付ける()
    {
        (string html, IReadOnlyList<TocEntry> toc) = ManualDocument.AddHeadingIds("<h1>A</h1><h2>B <em>b</em></h2><h3>C</h3>");
        Assert.Equal("<h1 id=\"sec-1\">A</h1><h2 id=\"sec-2\">B <em>b</em></h2><h3>C</h3>", html);
        Assert.Equal(new[] { new TocEntry(1, "sec-1", "A"), new TocEntry(2, "sec-2", "B <em>b</em>") }, toc);
    }

    [Fact]
    public void 版ごとの機能の一覧表を入れて目次に載せる()
    {
        using var dir = new TempDir();
        dir.Write("manual/35_v.md", "# 版ごとの機能\n\n::: mac\nMac の説明\n:::\n\n::: versions 版.txt\n");
        dir.Write("manual/版.txt", "版: 0.1.0 0.2.0\nMac版の最初の版: 0.2.0\n[全体]\nA | 0.1.0 | 0.2.0\n");
        var options = new ManualOptions { Platform = TargetPlatform.Mac, SourceDir = Path.Combine(dir.Path, "manual"), ImagesDir = dir.Path, Version = "0.2.0", HtmlPath = "x.html" };
        string html = ManualDocument.Build(options, Today).Html;
        Assert.Contains("<li class=\"toc-2\"><a href=\"#sec-2\">全体</a></li>", html, StringComparison.Ordinal);
        Assert.Contains("<div class=\"matrix-page\"><h2 id=\"sec-2\">全体</h2>", html, StringComparison.Ordinal);
        Assert.Contains("— Mac 版はまだありません", html, StringComparison.Ordinal);
        Assert.Contains("0.2.0<small>この版</small>", html, StringComparison.Ordinal);
        Assert.Contains("Mac の説明", html, StringComparison.Ordinal);
        Assert.DoesNotContain("版: 0.1.0", html, StringComparison.Ordinal);   // 一覧ファイル（.txt）は章として読まない
    }
}
