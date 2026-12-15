using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// お知らせ（StatusNotice・StatusHistory・IStatusReporter の既定の実装と書き方の補助）のテスト（詳細設計書 2.25）。
/// 判定「残すか（種類が情報でない）」「詳しい内容が空か」「件数が上限を超えるか」の真・偽をそれぞれ確かめる。
/// </summary>
public class StatusNoticeTests
{
    /// <summary>文だけを受け取る偽物（種類つきは既定の実装で文だけ届く）。</summary>
    private sealed class TextOnlyStatus : IStatusReporter
    {
        public List<string> Messages { get; } = new();

        public void Report(string message) => Messages.Add(message);
    }

    /// <summary>種類つきで受け取る偽物。</summary>
    private sealed class NoticeStatus : IStatusReporter
    {
        public List<StatusNotice> Notices { get; } = new();

        public void Report(string message) => Notices.Add(new StatusNotice(message));

        public void Report(StatusNotice notice) => Notices.Add(notice);
    }

    [Theory]
    [InlineData(StatusKind.Info, false, "情報", "")]
    [InlineData(StatusKind.Warning, true, "注意", "⚠")]
    [InlineData(StatusKind.Error, true, "失敗", "✖")]
    public void 種類ごとに_残すか_名前_記号(StatusKind kind, bool sticky, string text, string icon)
    {
        var notice = new StatusNotice("文", kind);
        Assert.Equal(sticky, notice.IsSticky);
        Assert.Equal(text, StatusNotice.KindText(kind));
        Assert.Equal(icon, StatusNotice.KindIcon(kind));
    }

    [Fact]
    public void 既定値は情報_詳しい内容とボタンなし()
    {
        var notice = new StatusNotice("文");
        Assert.Equal(StatusKind.Info, notice.Kind);
        Assert.Null(notice.Detail);
        Assert.Null(notice.Action);
    }

    [Fact]
    public void 一覧_空ならnull() => Assert.Null(StatusNotice.ListDetail(Array.Empty<string>()));

    [Fact]
    public void 一覧_null_例外() => Assert.Throws<ArgumentNullException>(() => StatusNotice.ListDetail(null!));

    [Fact]
    public void 一覧_1行に1つ() => Assert.Equal("・a.mp3\n・b.wav", StatusNotice.ListDetail(new[] { "a.mp3", "b.wav" }));

    /// <summary>上限ちょうど（超えない）と、上限を1つ超えた場合（残りの件数にまとめる）。</summary>
    [Theory]
    [InlineData(50, 50, false)]
    [InlineData(51, 51, true)]
    public void 一覧_上限を超えた分はほか何件(int count, int expectedLines, bool hasRest)
    {
        string detail = StatusNotice.ListDetail(Enumerable.Range(1, count).Select(i => $"f{i}"))!;
        string[] lines = detail.Split('\n');
        Assert.Equal(expectedLines, lines.Length);
        Assert.Equal("・f1", lines[0]);
        Assert.Equal(hasRest, lines[^1] == "ほか 1 件");
        Assert.Equal("・f50", lines[StatusNotice.MaxDetailLines - 1]);
    }

    [Fact]
    public void 履歴の行_詳しい内容とボタンあり()
    {
        var time = new DateTimeOffset(2026, 12, 15, 3, 4, 5, TimeSpan.Zero);
        var entry = new StatusHistoryEntry(time, new StatusNotice("失敗した", StatusKind.Error, "詳しく", new StatusAction("もう一度", () => { })));
        Assert.Equal(time.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), entry.TimeText);
        Assert.Equal(StatusKind.Error, entry.Kind);
        Assert.Equal("失敗", entry.KindText);
        Assert.Equal("✖", entry.KindIcon);
        Assert.Equal("失敗した", entry.Message);
        Assert.Equal("詳しく", entry.Detail);
        Assert.True(entry.HasDetail);
        Assert.Equal("もう一度", entry.ActionLabel);
        Assert.True(entry.HasAction);
    }

    /// <summary>詳しい内容が null・空文字のどちらでも「なし」。情報の記号は「・」。</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void 履歴の行_詳しい内容とボタンなし(string? detail)
    {
        var entry = new StatusHistoryEntry(DateTimeOffset.UnixEpoch, new StatusNotice("保存しました", StatusKind.Info, detail));
        Assert.Equal("・", entry.KindIcon);
        Assert.Equal("情報", entry.KindText);
        Assert.Equal(string.Empty, entry.Detail);
        Assert.False(entry.HasDetail);
        Assert.Equal(string.Empty, entry.ActionLabel);
        Assert.False(entry.HasAction);
    }

    [Fact]
    public void 履歴_新しい順_変わると知らせる_消せる()
    {
        var history = new StatusHistory();
        int changed = 0;
        history.Changed += (_, _) => changed++;
        history.Add(new StatusHistoryEntry(DateTimeOffset.UnixEpoch, new StatusNotice("1")));
        history.Add(new StatusHistoryEntry(DateTimeOffset.UnixEpoch, new StatusNotice("2")));
        Assert.Equal(new[] { "2", "1" }, history.Entries.Select(e => e.Message));
        Assert.Equal(2, changed);
        history.Clear();
        Assert.Empty(history.Entries);
        Assert.Equal(3, changed);
    }

    /// <summary>上限ちょうどなら消さない、超えたら古いものから消す。</summary>
    [Theory]
    [InlineData(50, "1")]
    [InlineData(51, "2")]
    public void 履歴_上限を超えたら古いものから消す(int count, string oldest)
    {
        var history = new StatusHistory();
        for (int i = 1; i <= count; i++)
        {
            history.Add(new StatusHistoryEntry(DateTimeOffset.UnixEpoch, new StatusNotice(i.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }

        Assert.Equal(StatusHistory.Capacity, history.Entries.Count);
        Assert.Equal(oldest, history.Entries[^1].Message);
        Assert.Equal(count.ToString(System.Globalization.CultureInfo.InvariantCulture), history.Entries[0].Message);
        history.Clear();   // 受け取る人がいなくても消せる
        Assert.Empty(history.Entries);
    }

    [Fact]
    public void 履歴_null_例外() => Assert.Throws<ArgumentNullException>(() => new StatusHistory().Add(null!));

    [Fact]
    public void 既定の実装_種類つきは文だけを渡す_nullは例外()
    {
        var status = new TextOnlyStatus();
        IStatusReporter reporter = status;
        reporter.Report(new StatusNotice("失敗", StatusKind.Error, "詳しく"));
        status.ReportWarning("注意");
        Assert.Equal(new[] { "失敗", "注意" }, status.Messages);
        Assert.Throws<ArgumentNullException>(() => reporter.Report((StatusNotice)null!));
    }

    [Fact]
    public void 書き方の補助_種類_詳しい内容_ボタンを渡す()
    {
        var status = new NoticeStatus();
        var action = new StatusAction("設定を開く", () => { });
        status.ReportWarning("注意", "詳しく", action);
        status.ReportError("失敗");
        Assert.Equal(new StatusNotice("注意", StatusKind.Warning, "詳しく", action), status.Notices[0]);
        Assert.Equal(new StatusNotice("失敗", StatusKind.Error), status.Notices[1]);
    }

    [Fact]
    public void 書き方の補助_null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => StatusReporterExtensions.ReportWarning(null!, "a"));
        Assert.Throws<ArgumentNullException>(() => StatusReporterExtensions.ReportError(null!, "a"));
    }
}
