using Avalonia.Controls;
using Avalonia.Input;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Browser;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>ヘルプ → 機能を探す（W-19、Issue #191、Mac 版）のテスト。</summary>
public class FeatureSearchWindowTests
{
    private static void CloseAll(ShellFixture f)
    {
        foreach (Window w in f.Window.OwnedWindows.ToList())
        {
            w.Close();
        }

        Ui.Flush();
    }

    [Fact]
    public void ヘルプに機能を探すがある_キーの一覧の次_キーはCtrlShiftP() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        List<MenuItem> items = help.Items.OfType<MenuItem>().ToList();
        int keyList = items.IndexOf(f.Window.KeyListMenuItem);
        Assert.Same(f.Window.FeatureSearchMenuItem, items[keyList + 1]);
        Assert.Same(f.Shell.ShowFeatureSearchCommand, f.Window.FeatureSearchMenuItem.Command);
        Assert.NotNull(ToolTip.GetTip(f.Window.FeatureSearchMenuItem));
        Assert.Equal(new KeyGesture(Key.P, KeyModifiers.Control | KeyModifiers.Shift), f.Window.FeatureSearchMenuItem.InputGesture);
    });

    [Fact]
    public void Macではキーを記号で出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        Assert.Equal(new KeyGesture(Key.P, KeyModifiers.Meta | KeyModifiers.Shift), f.Window.FeatureSearchMenuItem.InputGesture);
        var window = new FeatureSearchWindow(f.Shell, OsKind.MacOS);
        window.ViewModel!.Query = "名前を付けて保存";
        Assert.Contains(window.ViewModel.Results, r => r.Name == "名前を付けて保存" && r.KeyText == "⌘⇧S");
    });

    [Fact]
    public void コマンドで窓を開き_絞り込んで上下で選ぶ() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Assert.True(f.Shell.ExecuteShortcut(FeatureSearch.CommandId));
        FeatureSearchWindow window = f.Dialog<FeatureSearchWindow>();
        Assert.NotNull(window.ViewModel);
        Assert.True(window.ViewModel!.HasResults);

        window.ViewModel.Query = "書き出し";
        Ui.Flush();
        Assert.True(window.ViewModel.Results.Count >= 2);
        Assert.Equal(0, window.ResultList.SelectedIndex);
        Assert.True(window.HandleQueryKey(Key.Down));
        Assert.Equal(1, window.ViewModel.SelectedIndex);
        Assert.Equal(1, window.ResultList.SelectedIndex);
        Assert.True(window.HandleQueryKey(Key.Up));
        Assert.Equal(0, window.ViewModel.SelectedIndex);
        Assert.False(window.HandleQueryKey(Key.A));          // ほかのキーは入力欄に任せる

        window.ViewModel.Query = "あいうえおかきくけこ";
        Ui.Flush();
        Assert.False(window.ViewModel.HasResults);
        Assert.True(window.HandleQueryKey(Key.Down));          // 結果なしでも例外にならない
        window.RunSelected();                                  // 選んでいなければ何もしない
        Assert.True(window.IsVisible);
        CloseAll(f);
    });

    [Fact]
    public void 操作を選ぶと閉じてから実行する() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        int keyList = 0;
        f.Shell.KeyListRequested += (_, _) => keyList++;
        var window = new FeatureSearchWindow(f.Shell, OsKind.Windows);
        _ = window.ShowDialog<bool>(f.Window);
        Ui.Flush();
        window.ViewModel!.Query = "キーの一覧";
        Assert.Equal("App.KeyList", window.ViewModel.SelectedRow!.Entry.CommandId);

        window.RunSelected();
        Ui.Flush();

        Assert.False(window.IsVisible);
        Assert.True(keyList >= 1);
        CloseAll(f);
    });

    [Fact]
    public void モードが処理しなかったらステータスに出す() => Ui.Run(() =>
    {
        // 準備中のシーケンサー（キーを処理しない）で、シーケンサーの操作を選ぶ
        using var f = new ShellFixture(modes: ShellFixture.With(new PlaceholderModeModule(ModeIds.Sequencer, "シーケンサー", string.Empty, 30)));
        var window = new FeatureSearchWindow(f.Shell, OsKind.Windows);
        _ = window.ShowDialog<bool>(f.Window);
        Ui.Flush();
        window.ViewModel!.Query = "クオンタイズ";
        Assert.Equal("Sequencer.Quantize", window.ViewModel.SelectedRow!.Entry.CommandId);

        window.RunSelected();
        Ui.Flush();

        Assert.False(window.IsVisible);
        Assert.Contains("「クオンタイズ」は今の画面では使えませんでした", f.Shell.StatusMessage, StringComparison.Ordinal);
        CloseAll(f);
    });

    [Fact]
    public void キーのない機能はモードを切り替えて場所を囲む() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.SwitchModeCommand.Execute(ModeIds.Player);
        var window = new FeatureSearchWindow(f.Shell, OsKind.Windows);
        _ = window.ShowDialog<bool>(f.Window);
        Ui.Flush();
        FeatureEntry target = FeatureSearch.Features.First(e => e.Scope == ModeIds.Sequencer);
        window.ViewModel!.Query = target.Name;
        Assert.Same(target, window.ViewModel.SelectedRow!.Entry);

        window.RunSelected();
        Ui.Flush();

        Assert.Equal(ModeIds.Sequencer, f.Shell.CurrentModeId);
        Assert.NotNull(f.Window.Tour);
        Assert.Equal(target.Location!.Title, f.Window.TourOverlay.TitleText.Text);
        Assert.NotNull(f.Window.TourOverlay.Highlight);
        f.Window.TourOverlay.SkipButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
        Assert.Null(f.Window.Tour);
        CloseAll(f);
    });

    [Fact]
    public void キーのないすべての機能で部品を囲める() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        foreach (FeatureEntry entry in FeatureSearch.Features)
        {
            Assert.True(f.Shell.RunFeature(entry), entry.Id);
            Ui.Flush();
            Assert.True(f.Window.TourOverlay.Highlight is not null, $"{entry.Location!.TargetId}（{entry.Name}）が見つからない");
            // 素材ブラウザは左のパネルなので、モード画面は切り替えずにパネルを出して囲む（機能ツアーと同じ）
            if (entry.Location!.ModeId is { } mode && mode != BrowserMode.Id)
            {
                Assert.Equal(mode, f.Shell.CurrentModeId);
            }

            f.Window.TourOverlay.SkipButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Ui.Flush();
            Assert.Null(f.Window.Tour);
        }
    });

    [Fact]
    public void デザイナー用に作れる_キーと実行は何もしない() => Ui.Run(() =>
    {
        var window = new FeatureSearchWindow();
        Assert.Null(window.ViewModel);
        Assert.False(window.HandleQueryKey(Key.Down));
        window.RunSelected();
    });
}
