using Avalonia.Automation;
using Avalonia.Controls;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>時間のかかる処理の進み具合（ステータスバー・Dock）と終わったときの知らせ、設定（Mac 版、Issue #181、詳細設計書 2.31）。</summary>
public class TaskProgressUiTests
{
    [Fact]
    public void 処理がなければ出さず_始めたら棒と文を出し_Dockにも出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MainWindow w = f.Window;
        Assert.False(w.TaskProgressPanel.IsVisible);

        IBackgroundTask task = f.Shell.Tasks.Start("書き出し");
        Ui.Flush();
        Assert.True(w.TaskProgressPanel.IsVisible);
        Assert.Equal("書き出し…", w.TaskProgressText.Text);
        Assert.True(w.TaskProgressBar.IsIndeterminate);
        Assert.Equal("書き出し…", AutomationProperties.GetName(w.TaskProgressBar));
        Assert.Equal(TaskProgressState.Indeterminate, f.Rig.AppIcon.Shown[^1].State);

        task.Report(0.42);
        Ui.Flush();
        Assert.False(w.TaskProgressBar.IsIndeterminate);
        Assert.Equal(42, w.TaskProgressBar.Value, 6);
        Assert.Equal("書き出し 42%", w.TaskProgressText.Text);
        Assert.Equal("42%", f.Rig.AppIcon.Shown[^1].BadgeText);

        task.Dispose();
        Ui.Flush();
        Assert.False(w.TaskProgressPanel.IsVisible);
        Assert.Equal(TaskProgressState.None, f.Rig.AppIcon.Shown[^1].State);
        Assert.Equal(0, f.Rig.AppIcon.Attention);   // 中止・失敗では知らせない
    });

    /// <summary>手前にあるか × 知らせる設定か（手前にあれば知らせない）。</summary>
    [Theory]
    [InlineData(false, true, 1)]
    [InlineData(false, false, 0)]
    [InlineData(true, true, 0)]
    public void 終わったら_手前になく設定がオンならDockで知らせる(bool active, bool notify, int expected) => Ui.Run(() =>
    {
        using var f = new ShellFixture(show: active, prepare: rig => rig.Settings.Save(ModeIds.App, new AppSettings { NotifyWhenTaskFinished = notify, SendCrashReports = false, WelcomeShown = true }));
        if (active)
        {
            f.Window.Activate();
            Ui.Flush();
        }

        Assert.Equal(active, f.Window.IsActive);
        f.Shell.Tasks.Start("パート分離").Complete();
        Ui.Flush();

        Assert.Equal(expected, f.Rig.AppIcon.Attention);
    });

    [Fact]
    public void 設定画面で知らせるかを変えられる() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Assert.True(f.Shell.AppSettings.NotifyWhenTaskFinished);
        Task task = f.Window.OpenSettingsAsync();
        SettingsWindow dialog = f.Dialog<SettingsWindow>();
        CheckBox check = dialog.FindControl<CheckBox>("NotifyWhenTaskFinishedCheck")!;
        Assert.True(check.IsChecked);
        Assert.Contains("Dock", (string)check.Content!, StringComparison.Ordinal);

        check.IsChecked = false;
        ShellFixture.Click(dialog, "OkButton");

        Assert.True(task.IsCompleted);
        Assert.False(f.Shell.AppSettings.NotifyWhenTaskFinished);
    });
}
