using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Help;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Separation;
using Xunit;

namespace MusicSoftware.Player.Tests;

/// <summary>「ヘルプ → 利用上の注意」に載せる注意書きのテスト。</summary>
public sealed class PlayerUsageNoticesTests
{
    [Fact]
    public void 一覧_YouTube取り込みとパート分離の順に2件()
    {
        Assert.Equal(
            new[] { PlayerUsageNotices.YouTubeImportTitle, PlayerUsageNotices.StemSeparationTitle },
            PlayerUsageNotices.All.Select(n => n.Title));
    }

    [Fact]
    public void YouTube取り込み_画面から外した注意文と同じ()
    {
        UsageNotice notice = PlayerUsageNotices.All[0];
        Assert.Equal(YouTubeImportViewModel.NoticeText, notice.Body);
        Assert.Contains("権利", notice.Body);
    }

    [Fact]
    public void パート分離_画面から外した注意文とモデルの利用条件を含む()
    {
        UsageNotice notice = PlayerUsageNotices.All[1];
        Assert.StartsWith(StemSeparationViewModel.NoticeText, notice.Body);
        Assert.EndsWith(StemModelInfo.LicenseNoticeText, notice.Body);
        Assert.Contains("著作権", notice.Body);
        Assert.Contains("商用", notice.Body);
    }

    [Fact]
    public void 取得前の確認文_文面は変わらない()
    {
        // 利用条件の文を定数に切り出しても、初回のモデル取得時の確認文は以前と同じ
        Assert.Equal(
            "パート分離には AI モデル（" + StemModelInfo.DisplayName + "）が必要です。初回だけインターネットから取得します（百数十 MB 程度）。\n\n"
            + "このモデルの重みは研究目的のデータで学習されており、作者は商用利用の許諾を示していません。個人で楽しむ範囲で使ってください。"
            + "分離した音も元の曲の著作権の対象です。\n\n取得しますか？",
            StemModelInfo.DownloadConfirmMessage);
    }

    [Fact]
    public void 注意書き_値が同じなら等しい()
    {
        Assert.Equal(new UsageNotice("a", "b"), new UsageNotice("a", "b"));
        Assert.NotEqual(new UsageNotice("a", "b"), new UsageNotice("a", "c"));
    }
}
