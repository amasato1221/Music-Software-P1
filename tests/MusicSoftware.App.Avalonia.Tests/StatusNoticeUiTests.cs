using Avalonia.Automation;
using Avalonia.Controls;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.App.Services;
using MusicSoftware.Core.Services;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>ステータスバーのお知らせ（種類の色・×・ボタン・見ていない件数）とお知らせの履歴の窓（Mac 版、詳細設計書 2.26）。</summary>
public class StatusNoticeUiTests
{
    [Fact]
    public void 情報はふつうの色_閉じるボタンと件数は出さない() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.Report("保存しました");
        Ui.Flush();
        MainWindow w = f.Window;
        Assert.Equal("保存しました", w.StatusText.Text);
        Assert.False(w.StatusIconText.IsVisible);
        Assert.False(w.DismissStatusButton.IsVisible);
        Assert.False(w.StatusActionButton.IsVisible);
        Assert.False(w.UnreadAlertButton.IsVisible);
        Assert.NotSame(ThemeBrushes.Error, w.StatusText.Foreground);
        Assert.Equal("保存しました", AutomationProperties.GetName(w.StatusMessageButton));
    });

    [Theory]
    [InlineData(StatusKind.Warning, "⚠")]
    [InlineData(StatusKind.Error, "✖")]
    public void 注意と失敗は色と記号_閉じるボタン_件数を出す(StatusKind kind, string icon) => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.Report(new StatusNotice("読めませんでした", kind));
        Ui.Flush();
        MainWindow w = f.Window;
        Assert.Equal(icon, w.StatusIconText.Text);
        Assert.True(w.StatusIconText.IsVisible);
        Assert.Same(StatusKindBrushConverter.BrushOf(kind), w.StatusText.Foreground);
        Assert.True(w.DismissStatusButton.IsVisible);
        Assert.Equal("⚠ 1", w.UnreadAlertButton.Content);
        Assert.True(w.UnreadAlertButton.IsVisible);

        // × で閉じると色を戻し、件数も消える
        w.DismissStatusButton.Command!.Execute(null);
        Ui.Flush();
        Assert.Equal(string.Empty, w.StatusText.Text);
        Assert.False(w.DismissStatusButton.IsVisible);
        Assert.False(w.UnreadAlertButton.IsVisible);
        Assert.NotSame(StatusKindBrushConverter.BrushOf(kind), w.StatusText.Foreground);
    });

    [Fact]
    public void ボタンつきのお知らせ_押すと処理する() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        int ran = 0;
        f.Shell.ReportError("出力デバイスを開けませんでした", action: new StatusAction("設定を開く", () => ran++));
        Ui.Flush();
        Assert.True(f.Window.StatusActionButton.IsVisible);
        Assert.Equal("設定を開く", f.Window.StatusActionButton.Content);
        f.Window.StatusActionButton.Command!.Execute(null);
        Ui.Flush();
        Assert.Equal(1, ran);
        Assert.False(f.Window.StatusActionButton.IsVisible);
    });

    [Fact]
    public void お知らせを押すと履歴の窓_新しい順_詳しい内容_ボタン_消す() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        int ran = 0;
        f.Shell.StatusHistory.Clear();   // 起動時のお知らせ（素材の数など）は除く
        f.Shell.Report("保存しました");
        f.Shell.ReportWarning("2 件読み飛ばしました", "・a.txt\n・b.doc", new StatusAction("もう一度", () => ran++));
        Ui.Flush();
        f.Window.StatusMessageButton.Command!.Execute(null);
        StatusHistoryWindow history = f.Dialog<StatusHistoryWindow>();
        Assert.Equal(0, f.Shell.UnreadAlertCount);
        Assert.Equal(new[] { "2 件読み飛ばしました", "保存しました" }, history.Shown.Select(e => e.Message));
        Assert.False(history.FindControl<TextBlock>("EmptyText")!.IsVisible);
        Assert.True(history.FindControl<Button>("ClearButton")!.IsEnabled);

        // 開いている間に届いたお知らせも出す
        f.Shell.Report("書き出しました");
        Ui.Flush();
        Assert.Equal(3, history.Shown.Count);

        ShellFixture.Click(history, "もう一度");
        Assert.Equal(1, ran);
        Assert.DoesNotContain(history, f.Window.OwnedWindows);
    });

    [Fact]
    public void 履歴を消すと空の表示_メニューからも開ける() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.Report("保存しました");
        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        // メニューの Click はコマンドも実行するため、コマンドだけを実行する（2回開かないように）
        ShellFixture.Item(help, "お知らせの履歴(_I)…").Command!.Execute(null);
        StatusHistoryWindow history = f.Dialog<StatusHistoryWindow>();
        ShellFixture.Click(history, "ClearButton");
        Assert.Empty(history.Shown);
        Assert.True(history.FindControl<TextBlock>("EmptyText")!.IsVisible);
        Assert.False(history.FindControl<Button>("ClearButton")!.IsEnabled);
        ShellFixture.Click(history, "CloseButton");
        Assert.Empty(f.Window.OwnedWindows);
        f.Shell.Report("あと");   // 閉じたあとは窓へ知らせない（例外にならない）
    });

    [Fact]
    public void 履歴の窓_デザイナー用_null_例外() => Ui.Run(() =>
    {
        Assert.Empty(new StatusHistoryWindow().Shown);
        Assert.Throws<ArgumentNullException>(() => new StatusHistoryWindow(null!));
    });

    [Theory]
    [InlineData(StatusKind.Info)]
    [InlineData(StatusKind.Warning)]
    [InlineData(StatusKind.Error)]
    public void 種類の色の変換(StatusKind kind)
    {
        Assert.Same(StatusKindBrushConverter.BrushOf(kind), StatusKindBrushConverter.Instance.Convert(kind, typeof(object), null, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void 種類の色の変換_種類以外はふつうの色_戻す変換はない()
    {
        Assert.Same(ThemeBrushes.Text, StatusKindBrushConverter.Instance.Convert("x", typeof(object), null, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Throws<NotSupportedException>(() => StatusKindBrushConverter.Instance.ConvertBack(null, typeof(object), null, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void 橋渡し_シェルができる前の種類つきお知らせを渡す()
    {
        var bridge = new ShellBridge();
        bridge.ReportError("出力デバイスを開けませんでした", "詳しく");
        Assert.Throws<ArgumentNullException>(() => bridge.Report((StatusNotice)null!));
        Ui.Run(() =>
        {
            using var f = new ShellFixture();
            bridge.Shell = f.Shell;
            Assert.Equal(StatusKind.Error, f.Shell.StatusKind);
            Assert.Equal("詳しく", f.Shell.CurrentStatus!.Detail);
            bridge.Report("保存しました");
            Assert.Equal(StatusKind.Info, f.Shell.StatusKind);
            Assert.Equal("保存しました", f.Shell.StatusMessage);
        });
    }
}
