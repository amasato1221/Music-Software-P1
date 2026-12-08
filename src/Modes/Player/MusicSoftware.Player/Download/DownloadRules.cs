using System.Text.RegularExpressions;

namespace MusicSoftware.Player.Download;

/// <summary>取り込みの細かい決まり（更新の間隔、中止したときに消すファイル）。</summary>
public static partial class DownloadRules
{
    /// <summary>yt-dlp の自動更新を確かめる間隔</summary>
    public static readonly TimeSpan UpdateInterval = TimeSpan.FromDays(1);

    /// <summary>
    /// yt-dlp の更新を確かめる時期か。一度も確かめていない、前回から1日以上たった、
    /// または時計が戻された（前回が未来）ときに true。
    /// </summary>
    public static bool ShouldCheckUpdate(DateTimeOffset? lastCheck, DateTimeOffset now) =>
        lastCheck is null || now - lastCheck.Value >= UpdateInterval || lastCheck.Value > now;

    /// <summary>
    /// 中止したときに残る作りかけのファイルか。ファイル名に「[動画ID]」があり、
    /// .part / .ytdl / .temp で終わるか、映像と音声を分けて取った途中のファイル（.f137.mp4 など）のとき true。
    /// </summary>
    public static bool IsLeftover(string fileName, string videoId)
    {
        if (string.IsNullOrEmpty(fileName) || string.IsNullOrEmpty(videoId)
            || !fileName.Contains($"[{videoId}]", StringComparison.Ordinal))
        {
            return false;
        }

        return fileName.EndsWith(".part", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".ytdl", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".temp", StringComparison.OrdinalIgnoreCase)
            || FormatPiece().IsMatch(fileName);
    }

    [GeneratedRegex(@"\]\.f[0-9A-Za-z-]+\.[0-9A-Za-z]+$")]
    private static partial Regex FormatPiece();
}
