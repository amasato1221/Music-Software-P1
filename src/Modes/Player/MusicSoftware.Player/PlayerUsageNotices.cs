using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Help;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player;

/// <summary>
/// プレイヤーの機能の利用上の注意（「ヘルプ → 利用上の注意」に表示する）。
/// 文は各機能の定数をそのまま使い、二重に持たない。
/// </summary>
public static class PlayerUsageNotices
{
    /// <summary>URLから取り込み（YouTube）の見出し</summary>
    public const string YouTubeImportTitle = "URLから取り込み（YouTube）";

    /// <summary>パート分離の見出し</summary>
    public const string StemSeparationTitle = "パート分離";

    /// <summary>表示する順の注意書き</summary>
    public static IReadOnlyList<UsageNotice> All { get; } = new[]
    {
        new UsageNotice(YouTubeImportTitle, YouTubeImportViewModel.NoticeText),
        new UsageNotice(StemSeparationTitle, StemSeparationViewModel.NoticeText + "\n\n" + StemModelInfo.LicenseNoticeText),
    };
}
