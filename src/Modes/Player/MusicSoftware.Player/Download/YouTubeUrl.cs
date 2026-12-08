using System.Text.RegularExpressions;

namespace MusicSoftware.Player.Download;

/// <summary>
/// YouTube のリンクを確かめ、動画1本だけを指す形（https://www.youtube.com/watch?v=ID）にそろえる。
/// 再生リストの指定（list=）や再生位置（t=）は捨てる。
/// </summary>
public static partial class YouTubeUrl
{
    /// <summary>そろえたリンクの先頭</summary>
    public const string WatchPrefix = "https://www.youtube.com/watch?v=";

    /// <summary>youtube.com 系のホスト名</summary>
    private static readonly string[] YouTubeHosts = ["youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com"];

    /// <summary>youtu.be 系のホスト名</summary>
    private static readonly string[] ShortHosts = ["youtu.be", "www.youtu.be"];

    /// <summary>パスの2つ目が動画 ID になる区分</summary>
    private static readonly string[] IdSections = ["shorts", "live", "embed", "v"];

    /// <summary>
    /// 文字列を YouTube の動画リンクとして読む。
    /// </summary>
    /// <param name="text">利用者が貼り付けた文字列</param>
    /// <param name="videoId">動画 ID（11文字）</param>
    /// <param name="normalizedUrl">そろえたリンク</param>
    /// <returns>動画1本のリンクとして読めたら true</returns>
    public static bool TryNormalize(string? text, out string videoId, out string normalizedUrl)
    {
        videoId = string.Empty;
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string trimmed = text.Trim();
        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = "https://" + trimmed;   // 「youtu.be/xxxx」のように頭を省いた貼り付けも受け付ける
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return false;
        }

        string host = uri.Host.ToLowerInvariant();
        string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? id;
        if (ShortHosts.Contains(host))
        {
            id = segments.Length == 1 ? segments[0] : null;
        }
        else if (YouTubeHosts.Contains(host))
        {
            id = IdFromYouTubePath(segments, uri.Query);
        }
        else
        {
            id = null;
        }

        if (id is null || !IdPattern().IsMatch(id))
        {
            return false;
        }

        videoId = id;
        normalizedUrl = WatchPrefix + id;
        return true;
    }

    /// <summary>youtube.com のパスと問い合わせ部分から動画 ID を取り出す。</summary>
    private static string? IdFromYouTubePath(string[] segments, string query)
    {
        if (segments.Length == 1 && segments[0] == "watch")
        {
            return QueryValue(query, "v");
        }

        return segments.Length == 2 && IdSections.Contains(segments[0]) ? segments[1] : null;
    }

    /// <summary>問い合わせ部分（?a=1&amp;b=2）から値を1つ取り出す。</summary>
    private static string? QueryValue(string query, string key)
    {
        foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0 && pair[..eq] == key)
            {
                return Uri.UnescapeDataString(pair[(eq + 1)..]);
            }
        }

        return null;
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
    private static partial Regex IdPattern();
}
