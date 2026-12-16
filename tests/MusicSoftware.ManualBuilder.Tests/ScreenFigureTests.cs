namespace MusicSoftware.ManualBuilder.Tests;

/// <summary>画面写真の読み込みと番号の枠（テスト仕様書 2.3）。</summary>
public class ScreenFigureTests
{
    private const string Json = """{"width":200,"height":100,"targets":{"a.b":{"x":20,"y":10,"width":50,"height":30}}}""";

    [Fact]
    public void 写真と位置を読む()
    {
        using var dir = new TempDir();
        dir.WritePng("s.png", 200, 100);
        dir.Write("s.json", Json);
        ScreenShot shot = new ShotStore(dir.Path).Load("s");
        Assert.Equal("s", shot.Name);
        Assert.Equal(200, shot.Width);
        Assert.Equal(100, shot.Height);
        Assert.Equal(new TargetBounds(20, 10, 50, 30), shot.Targets["a.b"]);
    }

    [Fact]
    public void 位置のファイルがなければ枠なし()
    {
        using var dir = new TempDir();
        dir.WritePng("s.png", 10, 10);
        Assert.Empty(new ShotStore(dir.Path).Load("s").Targets);
    }

    [Fact]
    public void 写真がなければエラー()
    {
        using var dir = new TempDir();
        var ex = Assert.Throws<ManualException>(() => new ShotStore(dir.Path).Load("none"));
        Assert.StartsWith("画面写真がありません：", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void フォルダがnullは例外() => Assert.Throws<ArgumentNullException>(() => new ShotStore(null!));

    [Theory]
    [InlineData(10)]          // 短すぎる（Length < 24 が真）
    public void 短いPNGはエラー(int length) =>
        Assert.Throws<ManualException>(() => ShotStore.PngSize(new byte[length]));

    [Fact]
    public void 署名が違えばエラー()
    {
        byte[] png = TempDir.Png(1, 1);
        png[1] = 0;
        Assert.Equal("画面写真が PNG ではありません。", Assert.Throws<ManualException>(() => ShotStore.PngSize(png)).Message);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(5, 0)]
    public void 大きさが0ならエラー(int w, int h) =>
        Assert.Equal("画面写真の大きさが正しくありません。", Assert.Throws<ManualException>(() => ShotStore.PngSize(TempDir.Png(w, h))).Message);

    [Fact]
    public void 大きいPNGの幅と高さ() => Assert.Equal((70000, 3), ShotStore.PngSize(TempDir.Png(70000, 3)));

    [Fact]
    public void PNGがnullは例外() => Assert.Throws<ArgumentNullException>(() => ShotStore.PngSize(null!));

    [Fact]
    public void targetsがない位置ファイルは空() => Assert.Empty(ShotStore.ReadTargets("""{"width":1}""", "x"));

    [Theory]
    [InlineData("{ 壊れている")]                                                  // JsonException
    [InlineData("""{"targets":{"a":{"y":1,"width":1,"height":1}}}""")]           // KeyNotFoundException
    [InlineData("""{"targets":{"a":{"x":"1","y":1,"width":1,"height":1}}}""")]   // InvalidOperationException
    public void 形の違う位置ファイルはエラー(string json)
    {
        var ex = Assert.Throws<ManualException>(() => ShotStore.ReadTargets(json, "f.json"));
        Assert.StartsWith("部品の位置のファイルを読めません：f.json", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("::: screen 01_a 見出し の 文", "01_a", "見出し の 文")]
    [InlineData("  ::: screen 01_a  ", "01_a", "")]
    public void 見出しの行を読む(string line, string name, string caption) =>
        Assert.Equal((name, caption), ScreenFigure.ParseHeader(line, "a.md"));

    [Fact]
    public void 名前のない見出しはエラー() =>
        Assert.Equal("a.md：::: screen の後に写真の名前がありません。", Assert.Throws<ManualException>(() => ScreenFigure.ParseHeader("::: screen", "a.md")).Message);

    [Fact]
    public void 番号の行を読む() =>
        Assert.Equal(new ScreenMark(2, "player.add", "曲を 追加する"), ScreenFigure.ParseMark(" 2  player.add 曲を 追加する ", "a.md"));

    [Theory]
    [InlineData("1 player.add")]       // 項目が足りない
    [InlineData("x player.add 説明")]   // 番号が数でない
    [InlineData("0 player.add 説明")]   // 番号が 1 より小さい
    [InlineData("-1 player.add 説明")]  // 符号は数として読まない
    public void 形の違う番号の行はエラー(string line) =>
        Assert.Throws<ManualException>(() => ScreenFigure.ParseMark(line, "a.md"));

    private static ScreenShot Shot() =>
        new("s", new byte[] { 1, 2, 3 }, 200, 100, new Dictionary<string, TargetBounds> { ["a.b"] = new(20, 10, 50, 30) });

    [Fact]
    public void 番号の枠と凡例を描く_写っていない目印は警告()
    {
        var warnings = new List<string>();
        string html = ScreenFigure.Render(Shot(), "見出し<>", new[] { new ScreenMark(1, "a.b", "説明&"), new ScreenMark(2, "none", "なし") }, warnings);
        Assert.Contains("aspect-ratio:200/100", html, StringComparison.Ordinal);
        Assert.Contains("alt=\"見出し&lt;&gt;\"", html, StringComparison.Ordinal);
        Assert.Contains("src=\"data:image/png;base64,AQID\"", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"mark-box\" style=\"left:10%;top:10%;width:25%;height:30%\"></span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"mark-num\" style=\"left:10%;top:10%\">1</span>", html, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "class=\"mark-box\""));   // 写っていない 2 の枠は描かない
        Assert.Contains("<figcaption>見出し&lt;&gt;</figcaption>", html, StringComparison.Ordinal);
        Assert.Contains("<li><span class=\"num\">1</span>説明&amp;</li>", html, StringComparison.Ordinal);
        Assert.Contains("<li><span class=\"num\">2</span>なし</li>", html, StringComparison.Ordinal);
        Assert.Equal("写真「s」に部品「none」が写っていないため、番号 2 の枠を描けませんでした。", Assert.Single(warnings));
    }

    [Fact]
    public void 見出しも番号もなければ写真だけ()
    {
        var warnings = new List<string>();
        string html = ScreenFigure.Render(Shot(), string.Empty, Array.Empty<ScreenMark>(), warnings);
        Assert.Contains("alt=\"s\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("figcaption", html, StringComparison.Ordinal);
        Assert.DoesNotContain("legend", html, StringComparison.Ordinal);
        Assert.Empty(warnings);
    }

    [Fact]
    public void 描画の引数がnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ScreenFigure.Render(null!, "", Array.Empty<ScreenMark>(), new List<string>()));
        Assert.Throws<ArgumentNullException>(() => ScreenFigure.Render(Shot(), "", null!, new List<string>()));
        Assert.Throws<ArgumentNullException>(() => ScreenFigure.Render(Shot(), "", Array.Empty<ScreenMark>(), null!));
    }

    [Theory]
    [InlineData(50, 200, "25")]
    [InlineData(1, 3, "33.33")]
    [InlineData(300, 200, "100")]   // はみ出しは 100 に収める
    [InlineData(-5, 200, "0")]      // 負は 0 に収める
    public void 割合(double value, int size, string expected) => Assert.Equal(expected, ScreenFigure.Pct(value, size));
}
