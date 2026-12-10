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

    /// <summary>失敗の報告の要約に使う文字数の上限</summary>
    public const int ReportSummaryMaxLength = 200;

    /// <summary>エラー文がないときの要約</summary>
    public const string UnknownReason = "原因不明";

    /// <summary>
    /// 失敗の報告の要約を作る。同じ原因の失敗が1つの報告にまとまるよう、動画IDを「（動画ID）」に置き換え、
    /// 1行目だけを最大 <see cref="ReportSummaryMaxLength"/> 文字にする。エラー文が空なら「原因不明」。
    /// </summary>
    public static string ReportSummary(string? error, string videoId)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return UnknownReason;
        }

        string line = error.Replace("\r\n", "\n").Split('\n')[0].Trim();
        if (!string.IsNullOrEmpty(videoId))
        {
            line = line.Replace(videoId, "（動画ID）", StringComparison.Ordinal);
        }

        return line.Length <= ReportSummaryMaxLength ? line : line[..ReportSummaryMaxLength];
    }

    /// <summary>ffmpeg を起動できなかったときの案内（ウイルス対策ソフトに止められたことが多い）</summary>
    public const string ToolBlockedHint =
        "音声・動画の変換に使う同梱ツール（ffmpeg）を起動できませんでした。ウイルス対策ソフトに止められた可能性があります。"
        + "セキュリティソフトの記録を確かめて、アプリの tools フォルダの ffmpeg を許可してください（会社や学校の PC は管理者に依頼してください）。";

    /// <summary>
    /// 失敗したときに添える案内を選ぶ。エラー文に「ffmpeg not found」か「ffprobe not found」（大文字小文字は問わない）が
    /// あれば <see cref="ToolBlockedHint"/>、それ以外（エラー文が空のときも）は <paramref name="defaultHint"/>。
    /// </summary>
    public static string FailureHintFor(string? error, string defaultHint)
    {
        if (error is not null
            && (error.Contains("ffmpeg not found", StringComparison.OrdinalIgnoreCase)
                || error.Contains("ffprobe not found", StringComparison.OrdinalIgnoreCase)))
        {
            return ToolBlockedHint;
        }

        return defaultHint;
    }

    /// <summary>
    /// 年齢制限のため取り込めなかったか。yt-dlp のエラー文に「confirm your age」（ログインして年齢を確かめる）
    /// または「age-restrict」（age-restricted など）が含まれるとき true（大文字小文字は区別しない）。
    /// YouTube へのログインが要るため、このソフトでは取り込めない（不具合ではないので報告もしない）。
    /// </summary>
    public static bool IsAgeRestricted(string? error) =>
        !string.IsNullOrEmpty(error)
        && (error.Contains("confirm your age", StringComparison.OrdinalIgnoreCase)
            || error.Contains("age-restrict", StringComparison.OrdinalIgnoreCase));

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
