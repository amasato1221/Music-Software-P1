using System.Text.RegularExpressions;

namespace MusicSoftware.Core.Diagnostics;

/// <summary>
/// 作成者へ送る前に、文章から個人を特定できる情報を伏せる。
/// <list type="bullet">
/// <item>Windows のファイルの場所（C:\… や \\サーバー\…）は拡張子だけ残して「…\*.mp3」の形にする。拡張子がなければ「（パス）」</item>
/// <item>Mac のファイルの場所（/Users/… や ~/…、file:///…）は拡張子だけ残して「…/*.mp3」の形にする。拡張子がなければ「（パス）」。
/// 英数字や「/」「.」などの直後の「/」（https://… の URL、A/B、2026/12/11 など）は場所とみなさない</item>
/// <item>OS のユーザー名は「（ユーザー）」、PC 名は「（PC）」にする（大文字小文字は区別しない）</item>
/// </list>
/// </summary>
public sealed class PrivacyScrubber
{
    /// <summary>ユーザー名の置き換え後</summary>
    public const string UserMask = "（ユーザー）";

    /// <summary>PC 名の置き換え後</summary>
    public const string MachineMask = "（PC）";

    /// <summary>拡張子のないパスの置き換え後</summary>
    public const string PathMask = "（パス）";

    /// <summary>短すぎる名前は普通の単語まで消してしまうので伏せない（この文字数未満）</summary>
    public const int MinNameLength = 2;

    // ドライブ名か \\ で始まり、拡張子（後ろに英数字や \ が続かない）で終わる最短の部分
    private static readonly Regex PathWithExtension = new(
        @"(?:[A-Za-z]:\\|\\\\)[^""<>|\r\n]*?\.(?<ext>[A-Za-z0-9]{1,5})(?![A-Za-z0-9\\])",
        RegexOptions.CultureInvariant);

    // 上で拾えなかった残りのパス（空白の手前まで）
    private static readonly Regex PathWithoutExtension = new(
        @"(?:[A-Za-z]:\\|\\\\)[^\s""<>|]*",
        RegexOptions.CultureInvariant);

    // Mac（Unix）のパスの始まり。file:// は付いていてもよい。
    // 「~/」か、空白・「/」・「*」以外が続く「/」。ただし英数字や / . _ ~ % - … の直後は除く
    // （URL の //、A/B、日付の 2026/12/11、伏せた後の「…/*.mp3」を誤って拾わないため）
    private const string UnixPathStart = @"(?<![A-Za-z0-9/._~%\-…])(?:file://)?(?:~/|/(?=[^\s/*]))";

    // Mac のパスで、拡張子（後ろに英数字や / が続かない）で終わる最短の部分
    private static readonly Regex UnixPathWithExtension = new(
        UnixPathStart + @"[^""<>|\r\n]*?\.(?<ext>[A-Za-z0-9]{1,5})(?![A-Za-z0-9/])",
        RegexOptions.CultureInvariant);

    // 上で拾えなかった残りの Mac のパス（空白の手前まで）
    private static readonly Regex UnixPathWithoutExtension = new(
        UnixPathStart + @"[^\s""<>|]*",
        RegexOptions.CultureInvariant);

    private readonly string? _userName;
    private readonly string? _machineName;

    /// <summary>作成する。</summary>
    /// <param name="userName">OS のユーザー名（不明なら null）</param>
    /// <param name="machineName">PC 名（不明なら null）</param>
    public PrivacyScrubber(string? userName, string? machineName)
    {
        _userName = userName;
        _machineName = machineName;
    }

    /// <summary>伏せた文章を返す。null なら null。</summary>
    public string? Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        string result = PathWithExtension.Replace(text, m => @"…\*." + m.Groups["ext"].Value);
        result = UnixPathWithExtension.Replace(result, m => "…/*." + m.Groups["ext"].Value);
        result = PathWithoutExtension.Replace(result, PathMask);
        result = UnixPathWithoutExtension.Replace(result, PathMask);
        // PC 名にユーザー名が含まれることが多い（例 TARO-PC）ので、PC 名を先に伏せる
        result = ReplaceName(result, _machineName, MachineMask);
        result = ReplaceName(result, _userName, UserMask);
        return result;
    }

    private static string ReplaceName(string text, string? name, string mask)
    {
        if (name is null || name.Trim().Length < MinNameLength)
        {
            return text;
        }

        return Regex.Replace(text, Regex.Escape(name.Trim()), mask, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
