using MusicSoftware.Core.Services;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// シェルのお知らせ（種類・残し方・見ていない件数・履歴・ボタン、詳細設計書 2.25）のテスト。
/// 判定「空の文か」「残す種類か」「見ていない件数に数えたものを閉じるか」「失敗か注意か」「詳しい内容があるか」の真・偽を確かめる。
/// </summary>
public class ShellStatusTests
{
    private readonly MemorySettingsStore _settings = new();
    private readonly RecordingLogger _logger = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

    private ShellViewModel Create()
    {
        var shell = new ShellViewModel(new[] { new FakeMode("player", 10) }, _settings, new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), _logger, "0.15.0", _time);
        shell.Initialize();
        return shell;
    }

    [Fact]
    public void 情報_5秒で消える_閉じるボタンなし_件数に数えない_ログに出さない()
    {
        ShellViewModel shell = Create();
        shell.Report("保存しました");
        Assert.Equal(StatusKind.Info, shell.StatusKind);
        Assert.Equal(string.Empty, shell.StatusIcon);
        Assert.Equal("保存しました", shell.StatusAccessibleText);
        Assert.False(shell.IsStatusSticky);
        Assert.False(shell.DismissStatusCommand.CanExecute(null));
        Assert.Equal(0, shell.UnreadAlertCount);
        Assert.False(shell.HasUnreadAlerts);
        Assert.Equal(string.Empty, shell.UnreadAlertText);
        Assert.Empty(_logger.Messages);
        _time.Advance(ShellViewModel.StatusDuration);
        shell.ClearExpiredStatus();
        Assert.Equal(string.Empty, shell.StatusMessage);
        Assert.Null(shell.CurrentStatus);
        Assert.Single(shell.StatusHistory.Entries);   // 消えても履歴には残る
        Assert.Equal(StatusKind.Info, shell.StatusKind);   // 何も出ていなければ情報扱い
        Assert.Equal(string.Empty, shell.StatusActionLabel);
        Assert.False(shell.IsStatusSticky);
    }

    [Theory]
    [InlineData(StatusKind.Warning, "⚠", "注意: 読み飛ばしました", "WARN お知らせ: 読み飛ばしました")]
    [InlineData(StatusKind.Error, "✖", "失敗: 読み飛ばしました", "ERROR お知らせ: 読み飛ばしました")]
    public void 注意と失敗_時間がたっても残る_件数に数える_ログに出す(StatusKind kind, string icon, string accessible, string log)
    {
        ShellViewModel shell = Create();
        shell.Report(new StatusNotice("読み飛ばしました", kind));
        _time.Advance(TimeSpan.FromHours(1));
        shell.ClearExpiredStatus();
        Assert.Equal("読み飛ばしました", shell.StatusMessage);
        Assert.Equal(kind, shell.StatusKind);
        Assert.Equal(icon, shell.StatusIcon);
        Assert.Equal(accessible, shell.StatusAccessibleText);
        Assert.True(shell.IsStatusSticky);
        Assert.True(shell.DismissStatusCommand.CanExecute(null));
        Assert.Equal(1, shell.UnreadAlertCount);
        Assert.Equal("⚠ 1", shell.UnreadAlertText);
        Assert.Equal(new[] { log }, _logger.Messages);
    }

    [Fact]
    public void ログ_詳しい内容があれば次の行に添える()
    {
        ShellViewModel shell = Create();
        shell.ReportWarning("2 件読み飛ばしました", "・a\n・b");
        Assert.Equal(new[] { "WARN お知らせ: 2 件読み飛ばしました\n・a\n・b" }, _logger.Messages);
    }

    [Fact]
    public void 空の文は消すだけ_履歴に残さない()
    {
        ShellViewModel shell = Create();
        shell.ReportError("失敗");
        shell.Report(string.Empty);
        Assert.Equal(string.Empty, shell.StatusMessage);
        Assert.False(shell.IsStatusSticky);
        Assert.Single(shell.StatusHistory.Entries);
        Assert.Equal(1, shell.UnreadAlertCount);   // 見ていない件数はそのまま
        shell.Report((StatusNotice)new StatusNotice(string.Empty, StatusKind.Error));
        Assert.Single(shell.StatusHistory.Entries);
    }

    [Fact]
    public void null_例外() => Assert.Throws<ArgumentNullException>(() => Create().Report((StatusNotice)null!));

    [Fact]
    public void 閉じる_見ていない件数に数えていたものなら1つ減らす()
    {
        ShellViewModel shell = Create();
        shell.ReportError("1");
        shell.ReportWarning("2");
        Assert.Equal(2, shell.UnreadAlertCount);
        shell.DismissStatusCommand.Execute(null);
        Assert.Equal(1, shell.UnreadAlertCount);
        Assert.Equal(string.Empty, shell.StatusMessage);
        Assert.False(shell.DismissStatusCommand.CanExecute(null));
        // 何も出ていないときに閉じても件数は変わらない
        shell.DismissStatus();
        Assert.Equal(1, shell.UnreadAlertCount);
    }

    [Fact]
    public void 閉じる_履歴を見たあとのものなら件数は減らさない()
    {
        ShellViewModel shell = Create();
        shell.ReportError("1");
        shell.MarkStatusHistoryRead();
        Assert.Equal(0, shell.UnreadAlertCount);
        shell.MarkStatusHistoryRead();   // 0 のまま見ても変わらない
        Assert.Equal(0, shell.UnreadAlertCount);
        shell.DismissStatus();
        Assert.Equal(0, shell.UnreadAlertCount);
    }

    [Fact]
    public void 情報で上書き_件数は残り_5秒で消える()
    {
        ShellViewModel shell = Create();
        shell.ReportError("失敗");
        shell.Report("保存しました");
        Assert.Equal(StatusKind.Info, shell.StatusKind);
        Assert.Equal(1, shell.UnreadAlertCount);
        shell.DismissStatus();   // 情報は数えていないので減らない
        Assert.Equal(1, shell.UnreadAlertCount);
        Assert.Equal(new[] { "保存しました", "失敗" }, shell.StatusHistory.Entries.Select(e => e.Message));
    }

    [Fact]
    public void 履歴を開く_件数を0にして画面へ知らせる()
    {
        ShellViewModel shell = Create();
        int requested = 0;
        shell.StatusHistoryRequested += (_, _) => requested++;
        shell.ReportWarning("注意");
        shell.ShowStatusHistoryCommand.Execute(null);
        Assert.Equal(1, requested);
        Assert.Equal(0, shell.UnreadAlertCount);
        Assert.False(shell.HasUnreadAlerts);
        Assert.Equal("注意", shell.StatusMessage);   // 表示中のお知らせはそのまま
    }

    [Fact]
    public void 履歴_時刻つきで直近50件()
    {
        ShellViewModel shell = Create();
        DateTimeOffset start = _time.GetUtcNow();
        for (int i = 0; i < 60; i++)
        {
            shell.Report($"{i}");
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(StatusHistory.Capacity, shell.StatusHistory.Entries.Count);
        Assert.Equal("59", shell.StatusHistory.Entries[0].Message);
        Assert.Equal(start + TimeSpan.FromSeconds(59), shell.StatusHistory.Entries[0].Time);
    }

    [Fact]
    public void ボタン_閉じてから処理する_ボタンなしは押せない()
    {
        ShellViewModel shell = Create();
        shell.Report("ボタンなし");
        Assert.False(shell.RunStatusActionCommand.CanExecute(null));
        Assert.False(shell.HasStatusAction);
        Assert.Equal(string.Empty, shell.StatusActionLabel);
        string? seenDuringAction = null;
        shell.ReportError("出力デバイスを開けませんでした", action: new StatusAction("設定を開く", () => seenDuringAction = shell.StatusMessage));
        Assert.True(shell.HasStatusAction);
        Assert.Equal("設定を開く", shell.StatusActionLabel);
        Assert.True(shell.RunStatusActionCommand.CanExecute(null));
        shell.RunStatusActionCommand.Execute(null);
        Assert.Equal(string.Empty, seenDuringAction);
        Assert.Equal(0, shell.UnreadAlertCount);
        Assert.False(shell.RunStatusActionCommand.CanExecute(null));
    }

    [Fact]
    public void 変わったら画面へ知らせる_同じものなら知らせない()
    {
        ShellViewModel shell = Create();
        var names = new List<string?>();
        shell.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        var notice = new StatusNotice("失敗", StatusKind.Error);
        shell.Report(notice);
        Assert.Contains(nameof(ShellViewModel.StatusMessage), names);
        Assert.Contains(nameof(ShellViewModel.StatusKind), names);
        Assert.Contains(nameof(ShellViewModel.IsStatusSticky), names);
        Assert.Contains(nameof(ShellViewModel.UnreadAlertText), names);
        names.Clear();
        shell.MarkStatusHistoryRead();
        names.Clear();
        shell.Report(notice);   // 同じお知らせをもう一度：表示は変わらないが件数は増える
        Assert.DoesNotContain(nameof(ShellViewModel.StatusMessage), names);
        Assert.Contains(nameof(ShellViewModel.UnreadAlertCount), names);
    }
}
