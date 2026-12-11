using System.Text.RegularExpressions;

namespace MusicSoftware.Core.Help;

/// <summary>使い方の手引きの1ページ（docs/使い方/ の Markdown 1ファイル）。</summary>
/// <param name="Title">見出し（ファイルの「# 」の行）</param>
/// <param name="ModeId">このページが説明するモードのID（「&lt;!-- mode: player --&gt;」の行。全体の説明なら null）</param>
/// <param name="Body">画面に出す本文（見出しは■・【】、箇条書きは「・」に置き換え、太字・コード・リンクの記号は外す）</param>
public sealed record UserGuidePage(string Title, string? ModeId, string Body);

/// <summary>
/// 使い方の手引き（docs/使い方/*.md）を画面向けに読み取る。書き方は次のとおり。
/// <code>
/// # プレイヤー
/// &lt;!-- mode: player --&gt;
/// ## まずやること
/// - 「＋ 曲」で曲を追加します
/// </code>
/// 「# 」の行がないファイルは読み飛ばす。
/// </summary>
public static class UserGuideParser
{
    private static readonly Regex ModeLine = new(@"^<!--\s*mode:\s*(?<id>[A-Za-z0-9_\-]+)\s*-->$", RegexOptions.CultureInvariant);

    private static readonly Regex Bullet = new(@"^(?<indent>\s*)[-*]\s+", RegexOptions.CultureInvariant);

    private static readonly Regex Image = new(@"^!\[[^\]]*\]\([^)]*\)$", RegexOptions.CultureInvariant);

    private static readonly Regex Link = new(@"\[(?<text>[^\]]+)\]\([^)]*\)", RegexOptions.CultureInvariant);

    /// <summary>複数のファイルを読み取る（渡した順のまま）。読めないものは飛ばす。</summary>
    public static IReadOnlyList<UserGuidePage> Parse(IEnumerable<string?> markdowns)
    {
        ArgumentNullException.ThrowIfNull(markdowns);
        return markdowns.Select(ParsePage).OfType<UserGuidePage>().ToList();
    }

    /// <summary>1ファイルを読み取る。空、または「# 」の見出しがなければ null。</summary>
    public static UserGuidePage? ParsePage(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return null;
        }

        string? title = null;
        string? modeId = null;
        var body = new List<string>();
        foreach (string raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (title is null)
            {
                // 見出しより前（空行など）は読み飛ばす
                if (line.StartsWith("# ", StringComparison.Ordinal))
                {
                    title = line[2..].Trim();
                }

                continue;
            }

            Match mode = ModeLine.Match(line.Trim());
            if (mode.Success && modeId is null)
            {
                modeId = mode.Groups["id"].Value;
                continue;
            }

            if (!Image.IsMatch(line.Trim()))
            {
                body.Add(ToDisplay(line));
            }
        }

        return title is null ? null : new UserGuidePage(title, modeId, JoinTrimmed(body));
    }

    /// <summary>
    /// 最初に見せるページの位置。そのモードのページがあればそこ、なければ先頭（0）。ページがなければ -1。
    /// </summary>
    public static int IndexFor(IReadOnlyList<UserGuidePage> pages, string? modeId)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            return -1;
        }

        for (int i = 0; i < pages.Count; i++)
        {
            if (modeId is not null && pages[i].ModeId == modeId)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>1行を画面向けに置き換える。</summary>
    internal static string ToDisplay(string line)
    {
        string text;
        if (line.StartsWith("### ", StringComparison.Ordinal))
        {
            text = $"【{line[4..].Trim()}】";
        }
        else if (line.StartsWith("## ", StringComparison.Ordinal))
        {
            text = $"■ {line[3..].Trim()}";
        }
        else
        {
            Match m = Bullet.Match(line);
            text = m.Success ? $"{m.Groups["indent"].Value}・{line[m.Length..]}" : line;
        }

        text = Link.Replace(text, "${text}");
        return text.Replace("**", string.Empty, StringComparison.Ordinal).Replace("`", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>前後の空行を除いてつなぐ。</summary>
    private static string JoinTrimmed(List<string> lines) => string.Join('\n', lines).Trim('\n');
}
