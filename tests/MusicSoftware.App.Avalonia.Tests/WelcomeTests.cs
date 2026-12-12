using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>ようこそ画面・使い方の手引き（Mac 版の画面）のテスト。</summary>
public class WelcomeTests
{
    /// <summary>
    /// ステータスバーに最後に出した（空でない）メッセージを記録する。
    /// 表示は 5 秒で消えるため、遅い CI ではアサート前に画面のタイマーで消えることがある（今の表示ではなく出した内容を確かめる）。
    /// </summary>
    private static Func<string?> RecordLastStatus(MusicSoftware.Core.ViewModels.ShellViewModel shell)
    {
        string? last = null;
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(shell.StatusMessage) && shell.StatusMessage.Length > 0)
            {
                last = shell.StatusMessage;
            }
        };
        return () => last;
    }

    /// <summary>ようこそ画面の選択肢のボタンを押す。</summary>
    private static void Choose(Window window, WelcomeChoice choice)
    {
        Button button = window.GetLogicalDescendants().OfType<Button>().First(b => Equals(b.Tag, choice));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
    }

    [Fact]
    public void 初めての起動ならようこそ画面を出し_二回目は出さない() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Assert.True(f.Shell.NeedsWelcome);
        Task task = f.Window.ShowWelcomeOnStartupAsync();
        Ui.Flush();
        f.Window.TourOverlay.SkipButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // 先に出る機能ツアーを飛ばす
        WelcomeWindow welcome = f.Dialog<WelcomeWindow>();
        Assert.Equal(WelcomeGuide.Title, welcome.Title);
        Assert.Equal(WelcomeGuide.Lead, welcome.FindControl<TextBlock>("LeadText")!.Text);
        Assert.Equal(WelcomeGuide.Items.Count, welcome.FindControl<ItemsControl>("ChoiceList")!.ItemCount);
        Assert.True(f.Shell.AppSettings.WelcomeShown);                 // 出した時点で記録する
        ShellFixture.Click(welcome, "CloseButton");
        Assert.True(task.IsCompleted);
        Assert.True(f.Window.ShowWelcomeOnStartupAsync().IsCompleted); // 二回目は出さない
        Assert.Empty(f.Window.OwnedWindows);
    });

    [Fact]
    public void 以前から使っている人には出さない() => Ui.Run(() =>
    {
        using var f = new ShellFixture(prepare: r => r.Settings.Save(ModeIds.App, new AppSettings { LastModeId = ModeIds.Player }));
        Assert.True(f.Window.ShowWelcomeOnStartupAsync().IsCompleted);
        Assert.Empty(f.Window.OwnedWindows);
        Assert.False(f.Shell.AppSettings.WelcomeShown);
    });

    [Theory]
    [InlineData(WelcomeChoice.Listen, ModeIds.Player)]
    [InlineData(WelcomeChoice.Compose, ModeIds.Sequencer)]
    [InlineData(WelcomeChoice.Record, ModeIds.Recorder)]
    [InlineData(WelcomeChoice.SplitParts, ModeIds.Player)]
    public void ヘルプから開いて選ぶとそのモードを開く(WelcomeChoice choice, string modeId) => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.SwitchTo(modeId == ModeIds.Recorder ? ModeIds.Player : ModeIds.Recorder);
        Func<string?> lastStatus = RecordLastStatus(f.Shell);
        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        ShellFixture.Item(help, "ようこそ画面(_W)…").Command!.Execute(null);   // メニューの項目はコマンドで開く
        Choose(f.Dialog<WelcomeWindow>(), choice);
        Assert.Empty(f.Window.OwnedWindows);                           // 選ぶと閉じる
        Assert.Equal(modeId, f.Shell.CurrentModeId);
        Assert.Equal(WelcomeGuide.Find(choice)!.Hint, lastStatus());
    });

    [Fact]
    public void サンプル曲を開くとシーケンサーで開く() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Func<string?> lastStatus = RecordLastStatus(f.Shell);
        f.Shell.ShowWelcomeCommand.Execute(null);
        Choose(f.Dialog<WelcomeWindow>(), WelcomeChoice.OpenSample);
        Assert.Equal(ModeIds.Sequencer, f.Shell.CurrentModeId);
        Assert.Equal(WelcomeGuide.Find(WelcomeChoice.OpenSample)!.Hint, lastStatus());
        var sequencer = (MusicSoftware.Sequencer.SequencerModule)f.Shell.Modes.First(m => m.Id == ModeIds.Sequencer);
        Assert.Equal(6, sequencer.Sequencer.Tracks.Count);
    });

    [Fact]
    public void ようこそ画面から使い方を開く_今のモードのページを出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.SwitchTo(ModeIds.Sequencer);
        f.Shell.ShowWelcomeCommand.Execute(null);
        ShellFixture.Click(f.Dialog<WelcomeWindow>(), "GuideButton");
        UserGuideWindow guide = f.Dialog<UserGuideWindow>();
        Assert.Single(f.Window.OwnedWindows);                          // ようこそ画面は閉じている
        Assert.Equal(2, guide.FindControl<ListBox>("PageList")!.SelectedIndex);
        Assert.Equal("シーケンサー", guide.FindControl<TextBlock>("PageTitle")!.Text);
        Assert.Equal("シーケンサーの説明", guide.FindControl<TextBlock>("PageBody")!.Text);
        Assert.False(guide.FindControl<TextBlock>("EmptyText")!.IsVisible);

        // 別のページを選ぶと右が変わる
        guide.FindControl<ListBox>("PageList")!.SelectedIndex = 0;
        Ui.Flush();
        Assert.Equal("はじめに", guide.FindControl<TextBlock>("PageTitle")!.Text);
        ShellFixture.Click(guide, "CloseButton");
        Assert.Empty(f.Window.OwnedWindows);
    });

    [Fact]
    public void ヘルプの使い方_メニューから開く() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        Assert.Equal("使い方(_G)…", ((MenuItem)help.Items[0]!).Header);
        ShellFixture.Item(help, "使い方(_G)…").Command!.Execute(null);
        UserGuideWindow guide = f.Dialog<UserGuideWindow>();
        Assert.Equal(f.Shell.UserGuideStartIndex, guide.FindControl<ListBox>("PageList")!.SelectedIndex);
        ShellFixture.Click(guide, "CloseButton");
        Assert.Empty(f.Window.OwnedWindows);
    });

    [Fact]
    public void 手引きの窓_ページなし_範囲外_デザイナー用() => Ui.Run(() =>
    {
        var empty = new UserGuideWindow();
        Assert.True(empty.FindControl<TextBlock>("EmptyText")!.IsVisible);
        Assert.Equal(-1, empty.FindControl<ListBox>("PageList")!.SelectedIndex);
        Assert.Equal(string.Empty, empty.FindControl<TextBlock>("PageTitle")!.Text ?? string.Empty);

        var pages = new[] { new UserGuidePage("A", null, "a") };
        Assert.Equal(-1, new UserGuideWindow(pages, 1).FindControl<ListBox>("PageList")!.SelectedIndex);   // 範囲外は選ばない
        Assert.Equal(-1, new UserGuideWindow(pages, -1).FindControl<ListBox>("PageList")!.SelectedIndex);
        Assert.Throws<ArgumentNullException>(() => new UserGuideWindow(null!, 0));
    });

    [Fact]
    public void ようこそ画面_デザイナー用は押しても何もしない_nullは例外() => Ui.Run(() =>
    {
        var window = new WelcomeWindow();
        Assert.Equal(WelcomeGuide.Lead, window.FindControl<TextBlock>("LeadText")!.Text);
        window.Show();
        Choose(window, WelcomeChoice.Listen);
        Assert.False(window.IsVisible);

        var second = new WelcomeWindow();
        second.Show();
        ShellFixture.Click(second, "GuideButton");
        Assert.False(second.IsVisible);
        Assert.Throws<ArgumentNullException>(() => new WelcomeWindow(null!));
    });

    [Fact]
    public void アプリに埋め込んだ手引き_全モードのページがある() => Ui.Run(() =>
    {
        IReadOnlyList<UserGuidePage> pages = UserGuideParser.Parse(UserGuideResources.Read(typeof(App).Assembly, NullLogger.Instance));
        Assert.Equal("はじめに", pages[0].Title);
        Assert.Null(pages[0].ModeId);
        using var f = new ShellFixture();
        Assert.Equal(f.Shell.Modes.Select(m => m.Id).Order(StringComparer.Ordinal), pages.Skip(1).Select(p => p.ModeId!).Order(StringComparer.Ordinal));
        Assert.All(pages, p => Assert.NotEmpty(p.Body));
    });
}
