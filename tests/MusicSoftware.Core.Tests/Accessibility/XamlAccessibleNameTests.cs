using System.Text.RegularExpressions;

namespace MusicSoftware.Core.Tests.Accessibility;

/// <summary>
/// 画面定義（WPF の .xaml と Mac 用の .axaml）に、読み上げ用の名前（AutomationProperties.Name）の付け忘れがないかを確かめる（Issue #126）。
/// 対象は「記号や1文字だけのボタン」と「つまみ（KnobControl）」。判定の組み合わせは docs/tests/読み上げ_テスト仕様書.md の MCC 表を参照。
/// </summary>
public class XamlAccessibleNameTests
{
    private static readonly Regex Element = new(
        @"<(?:\w+:)?(?<tag>Button|ToggleButton|RepeatButton|KnobControl)\b(?<attrs>[^>]*?)/?>",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex ContentAttribute = new(@"\bContent=""(?<v>[^""]*)""", RegexOptions.Compiled);

    // ---- 判定の決まり ----

    [Theory]
    [InlineData("⏮", true)] // 記号だけ（文字・数字が0個）
    [InlineData("▶ / ⏸", true)] // 記号と空白だけ
    [InlineData("S", true)] // 英字1文字
    [InlineData("×2", true)] // 記号＋数字1文字
    [InlineData("½", true)] // 分数の記号（数字としては数えない）
    [InlineData("OK", false)] // 英字2文字
    [InlineData("曲", false)] // 英数字以外の1文字（漢字は読み上げで意味が通じる）
    [InlineData("保存", false)] // ふつうの文字
    [InlineData("⏺ 録音", false)] // 記号＋文字
    [InlineData("{Binding Label}", false)] // 画面で決まる表示（文字の場合がある）
    [InlineData("", false)] // 空
    public void 記号だけの表示か(string content, bool expected) =>
        Assert.Equal(expected, AccessibleNameRule.IsSymbolOnly(content));

    /// <summary>
    /// 複数条件網羅（MCC）：名前あり × 種類（つまみ／ボタン／その他） × 表示（記号だけ／文字／なし）。
    /// </summary>
    [Theory]
    [InlineData(true, "KnobControl", null, false)]
    [InlineData(true, "Button", "⏮", false)]
    [InlineData(true, "Button", "保存", false)]
    [InlineData(true, "Button", null, false)]
    [InlineData(false, "KnobControl", null, true)]
    [InlineData(false, "Button", "⏮", true)]
    [InlineData(false, "ToggleButton", "M", true)]
    [InlineData(false, "RepeatButton", "−", true)]
    [InlineData(false, "Button", "保存", false)]
    [InlineData(false, "Button", null, false)] // 中身が子要素・スタイルで決まる
    [InlineData(false, "CheckBox", "⏮", false)] // ボタン以外は対象外
    public void 名前が必要か(bool hasName, string tag, string? content, bool expected) =>
        Assert.Equal(expected, AccessibleNameRule.NeedsName(tag, content, hasName));

    [Fact]
    public void 要素の属性から判定する()
    {
        Assert.Equal(
            [(1, "Button ⏹")],
            AccessibleNameRule.FindMissing("""
                <Button Content="⏹" ToolTip="停止" />
                <Button Content="⏮" AutomationProperties.Name="先頭へ" />
                <c:KnobControl AutomationProperties.Name="{Binding Name}"
                               Value="{Binding Value}" />
                <Button Content="保存" />
                """).Select(m => (m.Line, m.Description)));
        Assert.Equal(
            [(2, "KnobControl")],
            AccessibleNameRule.FindMissing("<Grid>\n<w:KnobControl Value=\"{Binding Pan}\" />\n</Grid>").Select(m => (m.Line, m.Description)));
    }

    // ---- 実際の画面定義 ----

    [Fact]
    public void すべての画面定義で記号ボタンとつまみに読み上げ用の名前がある()
    {
        string src = Path.Combine(FindRepositoryRoot(), "src");
        string[] files = Directory.EnumerateFiles(src, "*.xaml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(src, "*.axaml", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();
        Assert.True(files.Length > 40, $"画面定義が見つからない（{files.Length} 件）");

        string[] missing = files
            .SelectMany(f => AccessibleNameRule.FindMissing(File.ReadAllText(f))
                .Select(m => $"{Path.GetRelativePath(src, f)}:{m.Line} {m.Description}"))
            .ToArray();
        Assert.True(missing.Length == 0, "読み上げ用の名前がない:\n" + string.Join("\n", missing));
    }

    private static string FindRepositoryRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "MusicSoftware.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        return dir!;
    }

    /// <summary>付け忘れの判定（テスト用）</summary>
    internal static class AccessibleNameRule
    {
        /// <summary>付け忘れ1件</summary>
        internal sealed record Missing(int Line, string Description);

        /// <summary>表示が記号だけ（英数字は1文字まで、ほかの文字は0文字）か。画面で決まる表示（{...}）と空は対象外。</summary>
        public static bool IsSymbolOnly(string content)
        {
            if (content.Length == 0 || content.StartsWith('{'))
            {
                return false;
            }

            char[] letters = content.Where(char.IsLetterOrDigit).ToArray();
            return letters.Length == 0 || (letters.Length == 1 && char.IsAscii(letters[0]));
        }

        /// <summary>読み上げ用の名前が必要なのに付いていないか。</summary>
        public static bool NeedsName(string tag, string? content, bool hasName)
        {
            if (hasName)
            {
                return false;
            }

            if (tag == "KnobControl")
            {
                return true;
            }

            bool isButton = tag is "Button" or "ToggleButton" or "RepeatButton";
            return isButton && content is not null && IsSymbolOnly(content);
        }

        /// <summary>画面定義の文字列から付け忘れを探す。</summary>
        public static IEnumerable<Missing> FindMissing(string xaml)
        {
            foreach (Match m in Element.Matches(xaml))
            {
                string tag = m.Groups["tag"].Value;
                string attrs = m.Groups["attrs"].Value;
                Match content = ContentAttribute.Match(attrs);
                string? value = content.Success ? content.Groups["v"].Value : null;
                if (NeedsName(tag, value, attrs.Contains("AutomationProperties.Name=", StringComparison.Ordinal)))
                {
                    int line = xaml.AsSpan(0, m.Index).Count('\n') + 1;
                    yield return new Missing(line, value is null ? tag : $"{tag} {value}");
                }
            }
        }
    }
}
