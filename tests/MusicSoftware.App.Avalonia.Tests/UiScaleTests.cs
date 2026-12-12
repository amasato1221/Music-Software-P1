using Avalonia.Controls;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>メイン画面の表示の大きさ（Issue #125）のテスト。</summary>
public class UiScaleTests
{
    [Fact]
    public void 起動時は保存した大きさをかける_既定は100() => Ui.Run(() =>
    {
        using (var plain = new ShellFixture())
        {
            Assert.Equal(1.0, UiScaleTransform.GetFactor(plain.Window.ScaleHost));
            Assert.Same(plain.Window.ScaleHost, plain.Window.Content);
        }

        using var f = new ShellFixture(prepare: rig => rig.Settings.Save(ModeIds.App, new AppSettings { UiScalePercent = 125 }));
        Assert.Equal(1.25, UiScaleTransform.GetFactor(f.Window.ScaleHost));
    });

    [Fact]
    public void 設定で変えてOKならかけ直す_キャンセルや変更なしではそのまま() => Ui.Run(() =>
    {
        using var f = new ShellFixture();

        // 変えてキャンセル → そのまま
        Task task = f.Window.OpenSettingsAsync();
        SettingsWindow dialog = f.Dialog<SettingsWindow>();
        ((SettingsViewModel)dialog.DataContext!).UiScale = UiScaleChoice.Find(150);
        ShellFixture.Click(dialog, "CancelButton");
        Assert.True(task.IsCompleted);
        Assert.Equal(1.0, UiScaleTransform.GetFactor(f.Window.ScaleHost));

        // 変えて OK → かけ直して保存する
        task = f.Window.OpenSettingsAsync();
        dialog = f.Dialog<SettingsWindow>();
        Assert.NotNull(dialog.FindControl<ComboBox>("UiScaleCombo"));
        ((SettingsViewModel)dialog.DataContext!).UiScale = UiScaleChoice.Find(150);
        ShellFixture.Click(dialog, "OkButton");
        Assert.True(task.IsCompleted);
        Assert.Equal(1.5, UiScaleTransform.GetFactor(f.Window.ScaleHost));
        Assert.Equal(150, f.Shell.AppSettings.UiScalePercent);

        // 外から変えておき、何も変えずに OK → 掛け直さない（UiScaleChanged が偽）
        f.Window.ApplyUiScale(90);
        task = f.Window.OpenSettingsAsync();
        ShellFixture.Click(f.Dialog<SettingsWindow>(), "OkButton");
        Assert.True(task.IsCompleted);
        Assert.Equal(0.9, UiScaleTransform.GetFactor(f.Window.ScaleHost), 10);
    });

    [Fact]
    public void 拡大しても画面を描ける() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Window.ApplyUiScale(150);
        Ui.Flush();
        Assert.NotNull(f.Window.CaptureScreenshot());
        f.Window.ApplyUiScale(12345);
        Assert.Equal(1.0, UiScaleTransform.GetFactor(f.Window.ScaleHost));
    });
}
