using System.Text;
using System.Text.RegularExpressions;

namespace MusicSoftware.ManualBuilder;

/// <summary>
/// 原稿の OS ごとの書き分けを解く。
/// <list type="bullet">
/// <item><c>::: windows</c> ～ <c>:::</c>：Windows 版だけに残す。<c>::: mac</c> ～ <c>:::</c>：Mac 版だけに残す（入れ子は不可）。</item>
/// <item>中の <c>::: screen</c> ～ <c>:::</c> は写真の指定なので、閉じの <c>:::</c> を数えて区別する。</item>
/// <item><c>{{Ctrl}}</c>（Ctrl／⌘）、<c>{{Alt}}</c>（Alt／option）、<c>{{OS}}</c>（Windows／Mac）、<c>{{版}}</c>（表紙と同じ版）を置き換える。</item>
/// </list>
/// </summary>
public static partial class PlatformText
{
    /// <summary>書き分けを解いた原稿を返す。閉じ忘れ・入れ子・知らない置き換えは <see cref="ManualException"/>。</summary>
    /// <param name="markdown">原稿</param>
    /// <param name="platform">対象の OS</param>
    /// <param name="version">版</param>
    /// <param name="source">エラーに出すファイル名</param>
    public static string Apply(string markdown, TargetPlatform platform, string version, string source)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var output = new StringBuilder();
        string? block = null;       // 今いる OS の区切り（windows / mac）
        int innerDepth = 0;         // 区切りの中の screen の深さ
        int lineNo = 0;
        foreach (string line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNo++;
            string trimmed = line.Trim();
            if (trimmed is "::: windows" or "::: mac")
            {
                if (block is not null)
                {
                    throw new ManualException($"{source} {lineNo} 行目：OS の区切り（{trimmed}）の中に、もう一つ区切りがあります。");
                }

                block = trimmed[4..];
                continue;
            }

            if (block is not null)
            {
                if (trimmed == ":::" && innerDepth == 0)
                {
                    block = null;
                    continue;
                }

                if (trimmed.StartsWith("::: screen", StringComparison.Ordinal))
                {
                    innerDepth++;
                }
                else if (trimmed == ":::")
                {
                    innerDepth--;
                }

                if (block != Name(platform))
                {
                    continue;
                }
            }

            output.Append(ReplaceTokens(line, platform, version, source, lineNo)).Append('\n');
        }

        if (block is not null)
        {
            throw new ManualException($"{source}：OS の区切り（::: {block}）が閉じられていません。");
        }

        return output.ToString();
    }

    /// <summary>区切りの名前（windows / mac）。</summary>
    public static string Name(TargetPlatform platform) => platform == TargetPlatform.Mac ? "mac" : "windows";

    /// <summary>表示名（Windows / Mac）。</summary>
    public static string DisplayName(TargetPlatform platform) => platform == TargetPlatform.Mac ? "Mac" : "Windows";

    private static string ReplaceTokens(string line, TargetPlatform platform, string version, string source, int lineNo)
    {
        bool mac = platform == TargetPlatform.Mac;
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Ctrl"] = mac ? "⌘" : "Ctrl",
            ["Alt"] = mac ? "option" : "Alt",
            ["OS"] = DisplayName(platform),
            ["版"] = version,
        };
        return TokenPattern().Replace(line, m => tokens.TryGetValue(m.Groups[1].Value, out string? value)
            ? value
            : throw new ManualException($"{source} {lineNo} 行目：知らない置き換え {{{{{m.Groups[1].Value}}}}} です。"));
    }

    [GeneratedRegex(@"\{\{([^{}]+)\}\}")]
    private static partial Regex TokenPattern();
}
