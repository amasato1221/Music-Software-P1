using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.AudioEdit;
using MusicSoftware.Browser;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>機能ツアー（Mac 版のコーチマーク）のテスト。</summary>
public class TourTests
{
    private static void Press(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
    }

    private static void Key(CoachMarkOverlay overlay, Key key)
    {
        overlay.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
        Ui.Flush();
    }

    [Fact]
    public void ツアーのモードIDは各モードのIDと同じ()
    {
        string?[] modes = FeatureTour.Steps.Select(s => s.ModeId).ToArray();
        Assert.Contains(SamplerMode.Id, modes);
        Assert.Contains(AudioEditMode.Id, modes);
        Assert.Contains(BrowserMode.Id, modes);
    }

    [Fact]
    public void 本物のモードで最後まで進む_どの場所も部品を囲める() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Task done = f.Window.RunTourAsync();
        Ui.Flush();
        CoachMarkOverlay overlay = f.Window.TourOverlay;
        Assert.True(overlay.IsVisible);
        Assert.False(overlay.BackButton.IsEnabled);
        for (int i = 0; i < FeatureTour.Steps.Count; i++)
        {
            TourStep step = FeatureTour.Steps[i];
            Assert.Equal($"{i + 1} / {FeatureTour.Steps.Count}", overlay.ProgressText.Text);
            Assert.Equal(step.Title, overlay.TitleText.Text);
            Assert.Equal(step.Text, overlay.BodyText.Text);
            if (step.ModeId is not null && step.ModeId != BrowserMode.Id)
            {
                Assert.Equal(step.ModeId, f.Shell.CurrentModeId);   // 画面を切り替えて案内する
            }

            Assert.True(overlay.Highlight is not null, $"{step.TargetId} が見つからない");
            Assert.Equal(i == FeatureTour.Steps.Count - 1 ? "終わる" : "次へ", overlay.NextButton.Content);
            Assert.False(done.IsCompleted);
            Press(overlay.NextButton);
        }

        Assert.True(done.IsCompleted);
        Assert.False(overlay.IsVisible);
        Assert.Null(f.Window.Tour);
    });

    [Fact]
    public void 戻る_スキップ_キー操作() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Task done = f.Window.RunTourAsync();
        Ui.Flush();
        CoachMarkOverlay overlay = f.Window.TourOverlay;
        Key(overlay, global::Avalonia.Input.Key.Left);              // 最初の場所では戻れない
        Assert.Equal(0, f.Window.Tour!.Index);
        Key(overlay, global::Avalonia.Input.Key.Right);
        Key(overlay, global::Avalonia.Input.Key.Enter);
        Assert.Equal(2, f.Window.Tour!.Index);
        Assert.Equal(ModeIds.Player, f.Shell.CurrentModeId);
        Key(overlay, global::Avalonia.Input.Key.Left);
        Assert.Equal(1, f.Window.Tour!.Index);
        Press(overlay.BackButton);
        Assert.Equal(0, f.Window.Tour!.Index);
        Key(overlay, global::Avalonia.Input.Key.A);                 // 関係ないキーは何もしない
        Assert.Equal(0, f.Window.Tour!.Index);

        // ツアーの間はショートカットを使わない
        Assert.False(f.Window.RouteKey(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = global::Avalonia.Input.Key.Space }, isDown: true));

        Assert.Same(done, f.Window.RunTourAsync());                 // ツアー中にもう一度始めても同じツアー
        Key(overlay, global::Avalonia.Input.Key.Escape);
        Assert.True(done.IsCompleted);
        Assert.False(overlay.IsVisible);
    });

    [Fact]
    public void スキップボタンとヘルプのメニュー_もう一度見られる() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        Assert.Equal(TourTargets.Help, CoachMark.GetId(help));
        ShellFixture.Item(help, "機能ツアー(_T)").Command!.Execute(null);
        Ui.Flush();
        Assert.NotNull(f.Window.Tour);
        Press(f.Window.TourOverlay.SkipButton);
        Assert.Null(f.Window.Tour);

        f.Shell.ShowTourCommand.Execute(null);                       // 終わったあとはまた始められる
        Ui.Flush();
        Assert.NotNull(f.Window.Tour);
        Assert.True(f.Window.TourOverlay.IsVisible);
    });

    [Fact]
    public void 部品が見つからなければ吹き出しを中央に出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Assert.Null(f.Window.LocateTourTarget(null));
        Assert.Null(f.Window.LocateTourTarget("ない目印"));
        var overlay = f.Window.TourOverlay;
        overlay.Show(new TourSession(new[] { new TourStep(null, "ない目印", "見出し", "説明") }), () => null);
        Ui.Flush();
        Assert.Null(overlay.Highlight);
        Assert.Equal("終わる", overlay.NextButton.Content);
        overlay.Hide();
        Assert.False(overlay.IsVisible);
        Assert.Throws<ArgumentNullException>(() => overlay.Show(null!, () => null));
        Assert.Throws<ArgumentNullException>(() => overlay.Show(new TourSession(FeatureTour.Steps), null!));
    });

    [Fact]
    public void ツアーを始めずにボタンやキーを押しても何も起きない_吹き出しは画面の中() => Ui.Run(() =>
    {
        var overlay = new CoachMarkOverlay();
        var window = new Window { Content = overlay, Width = 800, Height = 600 };
        window.Show();
        overlay.Show(new TourSession(FeatureTour.Steps), () => new TourRect(700, 550, 50, 40));
        Ui.Flush();
        Press(overlay.NextButton);
        Press(overlay.BackButton);
        Press(overlay.SkipButton);
        Key(overlay, global::Avalonia.Input.Key.Right);
        Key(overlay, global::Avalonia.Input.Key.Left);
        Key(overlay, global::Avalonia.Input.Key.Escape);
        Assert.True(overlay.IsVisible);
        Point bubble = overlay.BubblePosition;
        Assert.True(bubble.X >= CoachMarkLayout.Gap && bubble.X <= 800 - CoachMarkLayout.Gap);
        Assert.True(bubble.Y < 550);                                // 下に入らないので上
        window.Close();
    });

    [Fact]
    public void 囲む部品の位置は重ねた面の上の座標() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        TourRect menu = f.Window.LocateTourTarget(TourTargets.Menu)!.Value;
        Assert.Equal(0, menu.X);
        Assert.Equal(0, menu.Y);
        Assert.Equal(f.Window.MainMenu.Bounds.Width, menu.Width);

        // 大きさが変わったら囲みを置き直す
        f.Window.RunTourAsync();
        Ui.Flush();
        TourRect before = f.Window.TourOverlay.Highlight!.Value;
        f.Window.Width -= 100;
        Ui.Flush();
        Assert.NotNull(f.Window.TourOverlay.Highlight);
        Assert.True(f.Window.TourOverlay.Highlight!.Value.Width <= before.Width);
    });

    [Fact]
    public void 目印の探索_見えない部品と大きさ0の部品は飛ばす() => Ui.Run(() =>
    {
        var hidden = new Border { IsVisible = false, Width = 10, Height = 10 };
        CoachMark.SetId(hidden, "x");
        var empty = new Border();
        CoachMark.SetId(empty, "y");
        var inner = new Border { Width = 10, Height = 10 };
        CoachMark.SetId(inner, "z");
        var panel = new StackPanel { Children = { hidden, empty, new Border { Child = inner } } };
        var window = new Window { Content = panel, Width = 100, Height = 100 };
        window.Show();
        Ui.Flush();
        Assert.Null(CoachMark.Find(window, "x"));
        Assert.Null(CoachMark.Find(window, "y"));
        Assert.Same(inner, CoachMark.Find(window, "z"));
        Assert.Null(CoachMark.GetId(panel));
        Assert.Throws<ArgumentNullException>(() => CoachMark.Find(null!, "z"));
        Assert.Throws<ArgumentNullException>(() => CoachMark.Find(window, null!));
        window.Close();
    });

    [Fact]
    public void 初めての起動はツアーのあとにようこそ画面を出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Task task = f.Window.ShowWelcomeOnStartupAsync();
        Ui.Flush();
        Assert.True(f.Window.TourOverlay.IsVisible);                 // まずツアー
        Assert.Empty(f.Window.OwnedWindows);
        Assert.True(f.Shell.AppSettings.WelcomeShown);
        Press(f.Window.TourOverlay.SkipButton);
        WelcomeWindow welcome = f.Dialog<WelcomeWindow>();         // ツアーが終わるとようこそ画面
        ShellFixture.Click(welcome, "CloseButton");
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void ようこそ画面の機能ツアーを見るでツアーを始める() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.ShowWelcomeCommand.Execute(null);
        WelcomeWindow welcome = f.Dialog<WelcomeWindow>();
        Button tour = welcome.GetLogicalDescendants().OfType<Button>().First(b => Equals(b.Tag, WelcomeChoice.Tour));
        Press(tour);
        Assert.Empty(f.Window.OwnedWindows);                        // ようこそ画面は閉じる
        Assert.NotNull(f.Window.Tour);
        Assert.True(f.Window.TourOverlay.IsVisible);
    });
}
