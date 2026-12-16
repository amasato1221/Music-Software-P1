namespace MusicSoftware.ManualBuilder.Tests;

/// <summary>引数の読み取り（テスト仕様書 2.1、MB-01〜）。</summary>
public class ManualOptionsTests
{
    [Fact]
    public void すべての指定を読む_windows()
    {
        ManualOptions o = ManualOptions.Parse(new[]
        {
            "--platform", "windows", "--source", "src", "--images", "img", "--version", "0.14.0",
            "--icon", "i.svg", "--html", "a.html", "--pdf", "a.pdf", "--chrome", "c",
        });
        Assert.Equal(TargetPlatform.Windows, o.Platform);
        Assert.Equal("src", o.SourceDir);
        Assert.Equal("img", o.ImagesDir);
        Assert.Equal("0.14.0", o.Version);
        Assert.Equal("i.svg", o.IconPath);
        Assert.Equal("a.html", o.HtmlPath);
        Assert.Equal("a.pdf", o.PdfPath);
        Assert.Equal("c", o.ChromePath);
    }

    [Fact]
    public void 省略した指定は既定値_mac_PDFだけ()
    {
        ManualOptions o = ManualOptions.Parse(new[] { "--platform", "mac", "--source", "s", "--images", "i", "--pdf", "a.pdf" });
        Assert.Equal(TargetPlatform.Mac, o.Platform);
        Assert.Equal("開発中", o.Version);
        Assert.Null(o.IconPath);
        Assert.Null(o.HtmlPath);
        Assert.Null(o.ChromePath);
    }

    [Fact]
    public void HTMLだけでもよい()
    {
        ManualOptions o = ManualOptions.Parse(new[] { "--platform", "mac", "--source", "s", "--images", "i", "--html", "a.html" });
        Assert.Equal("a.html", o.HtmlPath);
        Assert.Null(o.PdfPath);
    }

    [Theory]
    [InlineData("知らない指定です：--foo", "--foo", "x")]                                   // 知らない指定
    [InlineData("--source の値がありません。", "--platform", "mac", "--source")]             // 最後に値がない
    [InlineData("--source の値がありません。", "--source", "--images", "i")]                 // 値の代わりに次の指定
    [InlineData("--platform を指定してください。", "--source", "s", "--images", "i", "--pdf", "p")]
    [InlineData("--platform は windows か mac です：linux", "--platform", "linux", "--source", "s", "--images", "i", "--pdf", "p")]
    [InlineData("--source を指定してください。", "--platform", "mac", "--images", "i", "--pdf", "p")]
    [InlineData("--images を指定してください。", "--platform", "mac", "--source", "s", "--pdf", "p")]
    [InlineData("--html か --pdf のどちらかを指定してください。", "--platform", "mac", "--source", "s", "--images", "i")]
    public void 誤りはエラー(string message, params string[] args)
    {
        var ex = Assert.Throws<ManualException>(() => ManualOptions.Parse(args));
        Assert.Equal(message, ex.Message);
    }

    [Fact]
    public void nullは例外() => Assert.Throws<ArgumentNullException>(() => ManualOptions.Parse(null!));
}
