namespace MusicSoftware.ManualBuilder.Tests;

/// <summary>コマンドラインの処理（テスト仕様書 2.6）。</summary>
public class ManualCliTests
{
    private static readonly DateOnly Today = new(2026, 12, 12);

    private static TempDir Prepare()
    {
        var dir = new TempDir();
        dir.Write("manual/00_a.md", "# はじめに\n\n::: screen s\n1 none 写っていない\n:::\n");
        dir.WritePng("img/s.png", 10, 10);
        dir.Write("chrome", "偽物");
        return dir;
    }

    private static int Run(TempDir dir, FakeRunner runner, out string stdout, out string stderr, params string[] extra)
    {
        var args = new List<string> { "--platform", "windows", "--source", Path.Combine(dir.Path, "manual"), "--images", Path.Combine(dir.Path, "img") };
        args.AddRange(extra);
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = ManualCli.Run(args, output, error, runner, HostOs.Linux, _ => null, Today);
        stdout = output.ToString();
        stderr = error.ToString();
        return code;
    }

    [Fact]
    public void HTMLだけ作る_警告を出す()
    {
        using TempDir dir = Prepare();
        string html = Path.Combine(dir.Path, "out", "a.html");
        var runner = new FakeRunner();
        Assert.Equal(0, Run(dir, runner, out string stdout, out string stderr, "--html", html));
        Assert.True(File.Exists(html));
        Assert.Contains("HTML を作りました", stdout, StringComparison.Ordinal);
        Assert.StartsWith("警告：写真「s」に部品「none」", stderr, StringComparison.Ordinal);
        Assert.Null(runner.File);   // PDF は作らない
    }

    [Fact]
    public void PDFだけ作る_一時HTMLは消す()
    {
        using TempDir dir = Prepare();
        string pdf = Path.Combine(dir.Path, "a.pdf");
        var runner = new FakeRunner();
        Assert.Equal(0, Run(dir, runner, out string stdout, out _, "--pdf", pdf, "--chrome", Path.Combine(dir.Path, "chrome")));
        Assert.True(File.Exists(pdf));
        Assert.Contains("PDF を作りました", stdout, StringComparison.Ordinal);
        string tempHtml = new Uri(runner.Arguments[^1]).LocalPath;
        Assert.False(File.Exists(tempHtml));
    }

    [Fact]
    public void HTMLとPDFを作る_HTMLは残す()
    {
        using TempDir dir = Prepare();
        string html = Path.Combine(dir.Path, "a.html");
        var runner = new FakeRunner();
        Assert.Equal(0, Run(dir, runner, out _, out _, "--html", html, "--pdf", Path.Combine(dir.Path, "a.pdf"), "--chrome", Path.Combine(dir.Path, "chrome")));
        Assert.True(File.Exists(html));
    }

    [Fact]
    public void Chromeが見つからなければ失敗_一時HTMLは消す()
    {
        using TempDir dir = Prepare();
        int before = Directory.GetFiles(Path.GetTempPath(), "manual-*.html").Length;
        Assert.Equal(1, Run(dir, new FakeRunner(), out _, out string stderr, "--pdf", Path.Combine(dir.Path, "a.pdf"), "--chrome", "/none/chrome"));
        Assert.Contains("エラー：指定の Chrome がありません", stderr, StringComparison.Ordinal);
        Assert.Equal(before, Directory.GetFiles(Path.GetTempPath(), "manual-*.html").Length);
    }

    [Fact]
    public void 引数の誤りは失敗()
    {
        using TempDir dir = Prepare();
        Assert.Equal(1, Run(dir, new FakeRunner(), out _, out string stderr));
        Assert.Equal("エラー：--html か --pdf のどちらかを指定してください。" + Environment.NewLine, stderr);
    }

    [Fact]
    public void 出力先がnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ManualCli.Run(Array.Empty<string>(), null!, TextWriter.Null, new FakeRunner(), HostOs.Linux, _ => null, Today));
        Assert.Throws<ArgumentNullException>(() => ManualCli.Run(Array.Empty<string>(), TextWriter.Null, null!, new FakeRunner(), HostOs.Linux, _ => null, Today));
    }
}
