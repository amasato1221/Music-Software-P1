namespace MusicSoftware.ManualBuilder.Tests;

/// <summary>Chrome の探し方と PDF の印刷（テスト仕様書 2.5）。</summary>
public class ChromePdfPrinterTests
{
    private static readonly Func<string, string?> NoEnv = _ => null;

    [Fact]
    public void 指定があればそれを使う() =>
        Assert.Equal("c", ChromePdfPrinter.Find("c", HostOs.Linux, p => p == "c", NoEnv));

    [Fact]
    public void 指定の場所になければエラー() =>
        Assert.Equal("指定の Chrome がありません：c", Assert.Throws<ManualException>(() => ChromePdfPrinter.Find("c", HostOs.Linux, _ => false, NoEnv)).Message);

    [Theory]
    [InlineData(null, false, "/usr/bin/chromium")]           // 環境変数なし → 決まった場所
    [InlineData("", false, "/usr/bin/chromium")]             // 空 → 決まった場所
    [InlineData("/env/chrome", false, "/usr/bin/chromium")]  // あるがファイルがない → 決まった場所
    [InlineData("/env/chrome", true, "/env/chrome")]         // あってファイルもある → それ
    public void 環境変数CHROME_PATH(string? env, bool envExists, string expected)
    {
        string found = ChromePdfPrinter.Find(null, HostOs.Linux, p => p == "/usr/bin/chromium" || (envExists && p == env), k => k == "CHROME_PATH" ? env : null);
        Assert.Equal(expected, found);
    }

    [Fact]
    public void 見つからなければエラー() =>
        Assert.StartsWith("PDF にするための Chrome", Assert.Throws<ManualException>(() => ChromePdfPrinter.Find(null, HostOs.MacOS, _ => false, NoEnv)).Message, StringComparison.Ordinal);

    [Fact]
    public void 引数がnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ChromePdfPrinter.Find(null, HostOs.Linux, null!, NoEnv));
        Assert.Throws<ArgumentNullException>(() => ChromePdfPrinter.Find(null, HostOs.Linux, _ => true, null!));
        Assert.Throws<ArgumentNullException>(() => ChromePdfPrinter.Candidates(HostOs.Linux, null!).ToList());
        Assert.Throws<ArgumentNullException>(() => new ChromePdfPrinter(null!));
    }

    [Fact]
    public void Windowsの候補_Chromeの次にEdge_ない環境変数は飛ばす()
    {
        var env = new Dictionary<string, string?> { ["ProgramFiles"] = @"C:\PF", ["LOCALAPPDATA"] = @"C:\L" };
        string[] list = ChromePdfPrinter.Candidates(HostOs.Windows, k => env.GetValueOrDefault(k)).ToArray();
        Assert.Equal(
            new[]
            {
                Path.Combine(@"C:\PF", "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(@"C:\L", "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(@"C:\PF", "Microsoft", "Edge", "Application", "msedge.exe"),
            },
            list);
    }

    [Fact]
    public void Linuxの候補() =>
        Assert.Equal(new[] { "/usr/bin/google-chrome", "/usr/bin/chromium", "/usr/bin/chromium-browser" }, ChromePdfPrinter.Candidates(HostOs.Linux, NoEnv));

    [Fact]
    public void Macの候補() =>
        Assert.Equal("/Applications/Google Chrome.app/Contents/MacOS/Google Chrome", ChromePdfPrinter.Candidates(HostOs.MacOS, NoEnv).First());

    [Fact]
    public void 決まった場所から見つける_Mac() =>
        Assert.Equal("/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
            ChromePdfPrinter.Find(null, HostOs.MacOS, p => p.Contains("Edge", StringComparison.Ordinal), NoEnv));

    [Theory]
    [InlineData(HostOs.Linux, true)]
    [InlineData(HostOs.Windows, false)]
    [InlineData(HostOs.MacOS, false)]
    public void 引数_LinuxだけサンドボックスなしCode(HostOs os, bool noSandbox)
    {
        IReadOnlyList<string> args = ChromePdfPrinter.Arguments("a.html", "/o/a.pdf", "/p", os);
        Assert.Equal(noSandbox, args.Contains("--no-sandbox"));
        Assert.Contains("--headless=new", args);
        Assert.Contains("--no-pdf-header-footer", args);
        Assert.Contains("--print-to-pdf=/o/a.pdf", args);
        Assert.Contains("--user-data-dir=/p", args);
        Assert.Equal(new Uri(Path.GetFullPath("a.html")).AbsoluteUri, args[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 印刷できる_一時プロファイルは消す(bool createProfile)
    {
        using var dir = new TempDir();
        string pdf = Path.Combine(dir.Path, "out", "a.pdf");
        var runner = new FakeRunner { CreateProfile = createProfile };
        new ChromePdfPrinter(runner).Print("chrome", "a.html", pdf, HostOs.Linux);
        Assert.Equal("chrome", runner.File);
        Assert.True(File.Exists(pdf));
        Assert.False(Directory.Exists(runner.ProfileDir));
    }

    [Theory]
    [InlineData(1, "%PDF")]     // 終了コードが 0 でない
    [InlineData(0, null)]       // PDF ができていない
    [InlineData(0, "")]         // 空の PDF
    public void 印刷の失敗はエラー(int code, string? content)
    {
        using var dir = new TempDir();
        string pdf = dir.Write("a.pdf", "古い PDF");    // 前の PDF は先に消す（残っていても成功にしない）
        var runner = new FakeRunner { ExitCode = code, PdfContent = content };
        var ex = Assert.Throws<ManualException>(() => new ChromePdfPrinter(runner).Print("chrome", "a.html", pdf, HostOs.Windows));
        Assert.StartsWith($"PDF を作れませんでした（Chrome の終了コード {code}）", ex.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(runner.ProfileDir));
    }
}
