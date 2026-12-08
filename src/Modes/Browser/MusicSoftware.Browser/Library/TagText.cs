using System.Text.RegularExpressions;

namespace MusicSoftware.Browser.Library;

/// <summary>
/// タグの入力文字列の読み取りと表示。区切りは「,」「、」「，」と空白（半角・全角）。
/// </summary>
public static partial class TagText
{
    /// <summary>タグ1つの最大文字数（超えた分は切る）</summary>
    public const int MaxTagLength = 20;

    /// <summary>1つの素材に付けられるタグの最大数（超えた分は捨てる）</summary>
    public const int MaxTags = 20;

    /// <summary>入力を読み取る。先頭の「#」は外し、大文字・小文字だけ違う重複はまとめる（先に書いた方を残す）。</summary>
    public static IReadOnlyList<string> Parse(string? text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        foreach (string part in Separator().Split(text))
        {
            string tag = part.TrimStart('#', '＃');
            if (tag.Length == 0)
            {
                continue;
            }

            if (tag.Length > MaxTagLength)
            {
                tag = tag[..MaxTagLength];
            }

            if (result.Contains(tag, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (result.Count >= MaxTags)
            {
                break;
            }

            result.Add(tag);
        }

        return result;
    }

    /// <summary>表示用の文字列にする（「, 」でつなぐ）。</summary>
    public static string Format(IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        return string.Join(", ", tags);
    }

    [GeneratedRegex(@"[,、，\s　]+")]
    private static partial Regex Separator();
}
