using System.Text;
using System.Text.RegularExpressions;

namespace MusicSoftware.Core.Changelog;

/// <summary>
/// CHANGELOG.md を読み取る。書き方は次のとおり（新しい版を上に書く）。
/// <code>
/// ## 0.2.0 - 2026-12-10
/// ### 追加
/// - 〇〇ができるようになりました
/// </code>
/// 「## バージョン」の行から次の「## 」の行までを1つの版とする。日付は省略してよい。
/// バージョンとして読めない「## 」の見出しの部分は読み飛ばす。
/// </summary>
public static class ChangelogParser
{
    private static readonly Regex VersionHeading = new(@"^##\s+v?(?<ver>\d+\.\d+\.\d+)(?:\s+-\s+(?<date>\S+))?\s*$", RegexOptions.CultureInvariant);

    private static readonly Regex Bullet = new(@"^(?<indent>\s*)[-*]\s+", RegexOptions.CultureInvariant);

    /// <summary>全体を読み取る。null や空なら空の一覧。並びはファイルの順のまま。</summary>
    public static IReadOnlyList<ChangelogEntry> Parse(string? markdown)
    {
        var result = new List<ChangelogEntry>();
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return result;
        }

        string? version = null;
        string? date = null;
        var body = new List<string>();

        void Flush()
        {
            if (version is not null)
            {
                result.Add(new ChangelogEntry(version, date, JoinTrimmed(body)));
            }

            body.Clear();
        }

        foreach (string raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                Match m = VersionHeading.Match(line);
                version = m.Success ? m.Groups["ver"].Value : null;
                date = m.Success && m.Groups["date"].Success ? m.Groups["date"].Value : null;
                continue;
            }

            if (version is not null)
            {
                body.Add(ToDisplay(line));
            }
        }

        Flush();
        return result;
    }

    /// <summary>指定したバージョンの項目を探す。なければ null。</summary>
    public static ChangelogEntry? Find(IEnumerable<ChangelogEntry> entries, string version)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries.FirstOrDefault(e => e.Version == version);
    }

    /// <summary>
    /// 1つの版の本文（更新パッケージに入っている更新内容など）を画面向けにする。null なら null。
    /// </summary>
    public static string? FormatForDisplay(string? markdown)
    {
        if (markdown is null)
        {
            return null;
        }

        return string.Join('\n', markdown.Replace("\r\n", "\n").Split('\n').Select(l => ToDisplay(l.TrimEnd()))).Trim();
    }

    /// <summary>1行を画面向けに置き換える。</summary>
    internal static string ToDisplay(string line)
    {
        if (line.StartsWith("### ", StringComparison.Ordinal))
        {
            return $"【{line[4..].Trim()}】";
        }

        Match m = Bullet.Match(line);
        return m.Success ? $"{m.Groups["indent"].Value}・{line[m.Length..]}" : line;
    }

    /// <summary>前後の空行を除いて改行でつなぐ。</summary>
    private static string JoinTrimmed(List<string> lines)
    {
        int start = 0;
        int end = lines.Count;
        while (start < end && lines[start].Length == 0)
        {
            start++;
        }

        while (end > start && lines[end - 1].Length == 0)
        {
            end--;
        }

        var sb = new StringBuilder();
        for (int i = start; i < end; i++)
        {
            if (i > start)
            {
                sb.Append('\n');
            }

            sb.Append(lines[i]);
        }

        return sb.ToString();
    }
}
