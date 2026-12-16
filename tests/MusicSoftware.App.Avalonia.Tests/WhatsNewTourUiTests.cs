using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Browser;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>新機能ツアー（更新後に、その版で追加・変更された場所だけを案内する）の Mac 版の画面のテスト。</summary>
public class WhatsNewTourUiTests
{
    private static void Press(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
    }

    [Fact]
    public void 定義したすべての案内で部品を囲める() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        IReadOnlyList<TourStep> steps = WhatsNewTour.BuildSteps(WhatsNewTour.Items);
        Task done = f.Window.RunTourAsync(steps);
        Ui.Flush();
        CoachMarkOverlay overlay = f.Window.TourOverlay;
        for (int i = 0; i < steps.Count; i++)
        {
            Assert.Equal($"{i + 1} / {steps.Count}", overlay.ProgressText.Text);
            Assert.Equal(steps[i].Title, overlay.TitleText.Text);
            if (i == 0)
            {
                Assert.Null(overlay.Highlight);                  // 最初の「新しい機能・変更点」は中央に出す
            }
            else
            {
                Assert.True(overlay.Highlight is not null, $"{steps[i].TargetId} が見つからない");
                // 素材ブラウザは左のパネルなので、モード画面は切り替えずにパネルを出して囲む（機能ツアーのテストと同じ）
                if (steps[i].ModeId is not null && steps[i].ModeId != BrowserMode.Id)
                {
                    Assert.Equal(steps[i].ModeId, f.Shell.CurrentModeId);
                }
            }

            Press(overlay.NextButton);
        }

        Assert.True(done.IsCompleted);
        Assert.Null(f.Window.Tour);
    });

    [Fact]
    public void ヘルプのこの版の新機能ツアーで始める() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        MenuItem item = ShellFixture.Item(help, "この版の新機能ツアー(_V)");
        Assert.Same(f.Window.WhatsNewTourMenuItem, item);
        Assert.True(item.Command!.CanExecute(null));             // 版 1.2.3 では 0.14.0 の案内を見せる
        item.Command.Execute(null);
        Ui.Flush();
        Assert.NotNull(f.Window.Tour);
        Assert.Equal(WhatsNewTour.IntroTitle, f.Window.TourOverlay.TitleText.Text);
        Assert.Equal(f.Shell.LatestWhatsNewTourSteps.Count, f.Window.Tour!.Count);
        Press(f.Window.TourOverlay.SkipButton);
        Assert.Null(f.Window.Tour);
    });

    [Fact]
    public void メニューとステータスバーに目印がある()
    {
        Ui.Run(() =>
        {
            using var f = new ShellFixture();
            MenuItem[] top = f.Window.MainMenu.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(TourTargets.FileMenu, CoachMark.GetId(top.First(m => m.Header as string == "ファイル(_F)")));
            Assert.Equal(TourTargets.ToolsMenu, CoachMark.GetId(top.First(m => m.Header as string == "ツール(_T)")));
            Assert.Equal(TourTargets.StatusBar, CoachMark.GetId(f.Window.StatusBar));
        });
    }

    [Fact]
    public void 更新して最初の起動なら変更点のあとに新機能ツアーを出す_二回目は出さない() => Ui.Run(() =>
    {
        using var f = new ShellFixture(prepare: r => r.Settings.Save(ModeIds.App, new AppSettings { LastSeenVersion = "0.13.0", LastModeId = "player" }));
        Task task = f.Window.ShowWhatsNewAsync();
        ChangelogWindow dialog = f.Dialog<ChangelogWindow>();
        Assert.Null(f.Window.Tour);                              // 変更点を閉じるまではツアーを出さない
        ShellFixture.Click(dialog, "CloseButton");
        Assert.NotNull(f.Window.Tour);
        Assert.Equal(WhatsNewTour.IntroTitle, f.Window.TourOverlay.TitleText.Text);
        Assert.False(task.IsCompleted);
        Press(f.Window.TourOverlay.SkipButton);
        Assert.True(task.IsCompleted);
        Assert.Contains("0.14.0.statusBar", f.Shell.AppSettings.SeenWhatsNewTourIds!);

        Assert.True(f.Window.ShowWhatsNewAsync().IsCompleted);   // 2 回目は変更点もツアーも出さない
        Assert.Null(f.Window.Tour);
    });
}
