namespace MusicSoftware.ManualBuilder.Tests;

/// <summary>版ごとの機能の一覧表（テスト仕様書 2.8）。</summary>
public class VersionMatrixTests
{
    private const string Sample = """
        # 説明の行
        版: 0.1.0 0.2.0 0.3.0 0.11.0 0.12.0
        Mac版の最初の版: 0.11.0

        [全体]
        更新 | 0.1.0 | 0.11.0
        書き出し | 0.1.0△ 0.2.0 | 0.11.0△ | WAV だけの版あり | MP3 なし
        タブ | 0.1.0 0.3.0✕ | -
        新機能 | 0.12.0 | 0.12.0 | | Mac も同じ
        """;

    private static readonly string[] Versions = ["0.1.0", "0.2.0", "0.3.0"];

    private static MatrixData Data() => VersionMatrix.Parse(Sample, "x.txt");

    // ---- 読む ----
    [Fact]
    public void 一覧ファイルを読む()
    {
        MatrixData data = Data();
        Assert.Equal(["0.1.0", "0.2.0", "0.3.0", "0.11.0", "0.12.0"], data.Versions);
        Assert.Equal(3, data.MacFirstIndex);
        MatrixSection section = Assert.Single(data.Sections);
        Assert.Equal("全体", section.Title);
        Assert.Equal(4, section.Features.Count);

        MatrixFeature write = section.Features[1];
        Assert.Equal("書き出し", write.Name);
        Assert.Equal([new FeatureChange(0, FeatureState.Partial), new FeatureChange(1, FeatureState.Yes)], write.Windows);
        Assert.Equal([new FeatureChange(3, FeatureState.Partial)], write.Mac);
        Assert.Equal("WAV だけの版あり", write.WindowsNote);
        Assert.Equal("MP3 なし", write.MacNote);

        MatrixFeature tab = section.Features[2];
        Assert.Equal([new FeatureChange(0, FeatureState.Yes), new FeatureChange(2, FeatureState.No)], tab.Windows);
        Assert.Empty(tab.Mac);                                       // 「-」はどの版でも使えない
        Assert.Equal(string.Empty, tab.WindowsNote);                 // 補足の省略（3 列）
        Assert.Equal(string.Empty, section.Features[3].WindowsNote); // 4 列目が空
    }

    [Fact]
    public void Mac版の最初の版を省略すると最初の版()
    {
        MatrixData data = VersionMatrix.Parse("版: 0.1.0 0.2.0\n[表]\nA | 0.1.0 | 0.1.0", "x");
        Assert.Equal(0, data.MacFirstIndex);
    }

    [Fact]
    public void OS_ごとの変化と補足を返す()
    {
        MatrixFeature f = Data().Sections[0].Features[1];
        Assert.Same(f.Windows, f.ChangesFor(TargetPlatform.Windows));
        Assert.Same(f.Mac, f.ChangesFor(TargetPlatform.Mac));
        Assert.Equal("WAV だけの版あり", f.NoteFor(TargetPlatform.Windows));
        Assert.Equal("MP3 なし", f.NoteFor(TargetPlatform.Mac));
    }

    // 機能の行の前に必要な行（版 null か × 表 0 か の複数条件）
    [Theory]
    [InlineData("A | 0.1.0 | 0.1.0")]                   // 版 なし（表もなし）
    [InlineData("[表]\nA | 0.1.0 | 0.1.0")]             // 版 なし・表あり
    [InlineData("版: 0.1.0\nA | 0.1.0 | 0.1.0")]        // 版 あり・表なし
    public void 機能の行より前に版と表が必要(string text)
    {
        var ex = Assert.Throws<ManualException>(() => VersionMatrix.Parse(text, "x.txt"));
        Assert.Contains("機能の行より前", ex.Message, StringComparison.Ordinal);
    }

    // 表の見出しの判定（[ で始まる × ] で終わる × 3 文字以上）
    [Theory]
    [InlineData("[]")]        // 2 文字
    [InlineData("[表")]       // ] で終わらない
    [InlineData("表]")]       // [ で始まらない
    [InlineData("ただの文")]  // | も無い
    public void 読めない行はエラー(string line)
    {
        var ex = Assert.Throws<ManualException>(() => VersionMatrix.Parse($"版: 0.1.0\n{line}", "x.txt"));
        Assert.Contains("x.txt 2 行目：読めない行", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("# だけ", "「版:」の行と")]                               // 版も表もない
    [InlineData("版: 0.1.0", "「版:」の行と")]                            // 表がない
    [InlineData("版: 0.1.0\nMac版の最初の版: 0.9.0\n[表]\nA | 0.1.0 | -", "一覧にありません：0.9.0")]
    [InlineData("版: 0.1.0\n[空の表]\n[表]\nA | 0.1.0 | -", "表「空の表」に機能がありません")]
    [InlineData("版: 0.1.0 0.2.0\nMac版の最初の版: 0.2.0\n[表]\nA | 0.1.0 | 0.1.0", "「A」の Mac 版の版が、Mac 版の最初の版（0.2.0）より前")]
    public void ファイル全体の誤りはエラー(string text, string message)
    {
        var ex = Assert.Throws<ManualException>(() => VersionMatrix.Parse(text, "x.txt"));
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Mac版の最初の版以降なら良い()
    {
        MatrixData data = VersionMatrix.Parse("版: 0.1.0 0.2.0\nMac版の最初の版: 0.2.0\n[表]\nA | 0.1.0 | 0.2.0\nB | 0.1.0 | -", "x");
        Assert.Equal(1, data.MacFirstIndex);
    }

    // ---- 版の一覧 ----
    [Theory]
    [InlineData("  ", "版がありません")]
    [InlineData("0.1.0 x", "版の書き方が違います：x")]
    [InlineData("0.2.0 0.1.0", "古い順に")]
    [InlineData("0.1.0 0.1.0", "古い順に")]
    public void 版の一覧の誤り(string text, string message)
    {
        var ex = Assert.Throws<ManualException>(() => VersionMatrix.ParseVersions(text, "w"));
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 版の一覧を読む()
    {
        Assert.Equal(["0.9.2", "0.10.0"], VersionMatrix.ParseVersions(" 0.9.2  0.10.0 ", "w"));  // 数字として比べる
    }

    // ---- 機能の行 ----
    [Theory]
    [InlineData("A | 0.1.0")]                          // 2 列
    [InlineData("A | 0.1.0 | - | a | b | c")]          // 6 列
    [InlineData(" | 0.1.0 | -")]                       // 名前が空
    public void 機能の行の形の誤り(string line)
    {
        var ex = Assert.Throws<ManualException>(() => VersionMatrix.ParseFeature(line, Versions, "w"));
        Assert.Contains("機能の行は", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 機能の行を5列で読む()
    {
        MatrixFeature f = VersionMatrix.ParseFeature("A | 0.2.0 | - | 窓 | 林檎", Versions, "w");
        Assert.Equal(("A", "窓", "林檎"), (f.Name, f.WindowsNote, f.MacNote));
    }

    // ---- OS の欄 ----
    [Theory]
    [InlineData("", "欄が空")]
    [InlineData("0.4.0", "無い版です：0.4.0")]
    [InlineData("◯", "無い版です：◯")]
    [InlineData("0.2.0 0.1.0", "古い順に")]
    [InlineData("0.2.0 0.2.0✕", "古い順に")]
    public void OS_の欄の誤り(string cell, string message)
    {
        var ex = Assert.Throws<ManualException>(() => VersionMatrix.ParseChanges(cell, Versions, "w"));
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OS_の欄を読む_記号あり_なし()
    {
        Assert.Equal(
            [new FeatureChange(0, FeatureState.Partial), new FeatureChange(1, FeatureState.Yes), new FeatureChange(2, FeatureState.No)],
            VersionMatrix.ParseChanges("0.1.0△  0.2.0◯ 0.3.0✕", Versions, "w"));
        Assert.Equal([new FeatureChange(1, FeatureState.Yes)], VersionMatrix.ParseChanges("0.2.0", Versions, "w"));
        Assert.Empty(VersionMatrix.ParseChanges("-", Versions, "w"));
    }

    // ---- 状態 ----
    [Fact]
    public void その版での状態()
    {
        var changes = new[] { new FeatureChange(1, FeatureState.Partial), new FeatureChange(3, FeatureState.No) };
        Assert.Equal(FeatureState.No, VersionMatrix.StateAt(changes, 0));       // 最初の変化より前
        Assert.Equal(FeatureState.Partial, VersionMatrix.StateAt(changes, 1));
        Assert.Equal(FeatureState.Partial, VersionMatrix.StateAt(changes, 2));
        Assert.Equal(FeatureState.No, VersionMatrix.StateAt(changes, 3));       // なくなった
        Assert.Equal(FeatureState.No, VersionMatrix.StateAt([], 3));            // 変化なし
    }

    [Theory]
    [InlineData("0.14.0", "0.14.0")]
    [InlineData("0.14.0-beta.2", "0.14.0")]
    [InlineData("開発中", "開発中")]
    public void 版の本体(string version, string expected)
    {
        Assert.Equal(expected, VersionMatrix.BaseVersion(version));
    }

    [Theory]
    [InlineData("開発中", new[] { 0, 1, 2 })]          // 数字でない → 全部
    [InlineData("0.2.0", new[] { 0, 1 })]              // それより新しい版は載せない
    [InlineData("0.2.0-beta.1", new[] { 0, 1 })]       // 開発者版は本体の版まで
    [InlineData("0.0.1", new[] { 0, 1, 2 })]           // 1 つも無い → 全部
    [InlineData("1.0.0", new[] { 0, 1, 2 })]
    public void 表に載せる版(string current, int[] expected)
    {
        Assert.Equal(expected, VersionMatrix.VisibleVersions(Versions, current));
    }

    // ---- 表の HTML ----
    [Fact]
    public void Windows版の表()
    {
        string html = VersionMatrix.Render(Data(), TargetPlatform.Windows, "0.11.0");
        Assert.StartsWith("<div class=\"matrix-page\"><h2>全体</h2><p class=\"matrix-legend\">", html, StringComparison.Ordinal);

        // 見出し：補足のある機能に ※
        Assert.Contains("<th class=\"feat\"><span>更新</span></th>", html, StringComparison.Ordinal);
        Assert.Contains("<th class=\"feat\"><span>書き出し※</span></th>", html, StringComparison.Ordinal);
        Assert.Contains("<th class=\"feat\"><span>新機能</span></th>", html, StringComparison.Ordinal);   // Mac の補足だけ → Windows には付けない

        // 0.12.0 は説明書の版より新しいので載せない。0.11.0 は「この版」
        Assert.DoesNotContain("0.12.0", html, StringComparison.Ordinal);
        Assert.Contains("<tr class=\"current\"><th class=\"ver\">0.11.0<small>この版</small></th>", html, StringComparison.Ordinal);

        // 0.1.0：更新◯（新）、書き出し△（新）、タブ◯（新）、新機能✕（変わらず）
        Assert.Contains(
            "<tr><th class=\"ver\">0.1.0</th><td class=\"yes changed\" title=\"使える\">◯</td><td class=\"part changed\" title=\"一部だけ・制限あり\">△</td>"
            + "<td class=\"yes changed\" title=\"使える\">◯</td><td class=\"no\" title=\"使えない\">✕</td></tr>",
            html,
            StringComparison.Ordinal);

        // 0.3.0：タブがなくなった（✕ に色）
        Assert.Contains(
            "<tr><th class=\"ver\">0.3.0</th><td class=\"yes\" title=\"使える\">◯</td><td class=\"yes\" title=\"使える\">◯</td>"
            + "<td class=\"no changed\" title=\"使えない\">✕</td>",
            html,
            StringComparison.Ordinal);

        Assert.Contains("<ul class=\"matrix-notes\"><li>※ 書き出し：WAV だけの版あり</li></ul>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Mac 版はまだ", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Mac版の表()
    {
        string html = VersionMatrix.Render(Data(), TargetPlatform.Mac, "開発中");

        // Mac 版が無い版はまとめて 1 マス
        Assert.Contains("<tr><th class=\"ver\">0.3.0</th><td class=\"none\" colspan=\"4\">— Mac 版はまだありません</td></tr>", html, StringComparison.Ordinal);

        // 最初の Mac 版：前の版は「使えない」とみなして色を付ける
        Assert.Contains(
            "<tr><th class=\"ver\">0.11.0</th><td class=\"yes changed\" title=\"使える\">◯</td><td class=\"part changed\" title=\"一部だけ・制限あり\">△</td>"
            + "<td class=\"no\" title=\"使えない\">✕</td><td class=\"no\" title=\"使えない\">✕</td></tr>",
            html,
            StringComparison.Ordinal);

        // 版が数字でない → 全部載せて「この版」は無い
        Assert.Contains("<tr><th class=\"ver\">0.12.0</th><td class=\"yes\" title=\"使える\">◯</td>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("この版", html, StringComparison.Ordinal);

        Assert.Contains("<th class=\"feat\"><span>新機能※</span></th>", html, StringComparison.Ordinal);
        Assert.Contains("<li>※ 書き出し：MP3 なし</li><li>※ 新機能：Mac も同じ</li>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void 補足が無い表には注を出さない_名前は文字を逃がす()
    {
        MatrixData data = VersionMatrix.Parse("版: 0.1.0\n[A&B]\n<x> | 0.1.0 | 0.1.0", "x");
        string html = VersionMatrix.Render(data, TargetPlatform.Windows, "0.1.0");
        Assert.Contains("<h2>A&amp;B</h2>", html, StringComparison.Ordinal);
        Assert.Contains("<span>&lt;x&gt;</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("matrix-notes\"", html, StringComparison.Ordinal);
    }

    // ---- 原稿の置き換え ----
    [Fact]
    public void 原稿の指定を表に置き換える()
    {
        using var dir = new TempDir();
        dir.Write("data/f.txt", Sample);
        string md = "# 章\n本文\n  ::: versions data/f.txt  \n後ろ\n";
        string result = VersionMatrix.Expand(md, dir.Path, TargetPlatform.Mac, "0.12.0", "a.md");
        Assert.StartsWith("# 章\n本文\n\n<div class=\"matrix-page\">", result, StringComparison.Ordinal);
        Assert.Contains("</div>\n\n後ろ\n", result, StringComparison.Ordinal);
        Assert.DoesNotContain(":::", result, StringComparison.Ordinal);
    }

    [Fact]
    public void 指定が無ければそのまま()
    {
        Assert.Equal("a\r\nb".ReplaceLineEndings("\n") + "\n", VersionMatrix.Expand("a\r\nb", "/", TargetPlatform.Windows, "0.1.0", "a.md"));
    }

    [Theory]
    [InlineData("::: versions")]                // ファイル名なし
    [InlineData("::: versions none.txt")]       // ファイルが無い
    public void 一覧ファイルが無ければエラー(string line)
    {
        using var dir = new TempDir();
        var ex = Assert.Throws<ManualException>(() => VersionMatrix.Expand(line, dir.Path, TargetPlatform.Windows, "0.1.0", "a.md"));
        Assert.Contains("a.md：機能と版の一覧ファイルがありません", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 一覧ファイルの誤りはファイル名つき()
    {
        using var dir = new TempDir();
        dir.Write("f.txt", "版: 0.1.0\n[表]\nA | 9.9.9 | -");
        var ex = Assert.Throws<ManualException>(() => VersionMatrix.Expand("::: versions f.txt", dir.Path, TargetPlatform.Windows, "0.1.0", "a.md"));
        Assert.Contains("f.txt 3 行目", ex.Message, StringComparison.Ordinal);
    }

    // ---- 本物の一覧ファイル（docs/説明書/版ごとの機能.txt）が読めること ----
    [Fact]
    public void 本物の一覧ファイルが読める()
    {
        string path = Path.Combine(RepoRoot(), "docs", "説明書", "版ごとの機能.txt");
        MatrixData data = VersionMatrix.Parse(File.ReadAllText(path), "版ごとの機能.txt");
        Assert.Equal("0.11.0", data.Versions[data.MacFirstIndex]);
        Assert.All(data.Sections, s => Assert.InRange(s.Features.Count, 1, 15));   // 横向き 1 ページに収まる数
    }

    private static string RepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "MusicSoftware.slnx")))
        {
            dir = Path.GetDirectoryName(dir)!;
        }

        return dir;
    }
}
