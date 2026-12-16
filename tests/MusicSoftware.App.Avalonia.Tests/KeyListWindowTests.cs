using Avalonia.Controls;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>ヘルプ → キーの一覧（W-18、Issue #182、Mac 版）のテスト。</summary>
public class KeyListWindowTests
{
    [Fact]
    public void ヘルプにキーの一覧がある_説明書の次() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        List<MenuItem> items = help.Items.OfType<MenuItem>().ToList();
        int manual = items.IndexOf(f.Window.ManualMenuItem);
        Assert.Same(f.Window.KeyListMenuItem, items[manual + 1]);
        Assert.Same(f.Shell.ShowKeyListCommand, f.Window.KeyListMenuItem.Command);
        Assert.NotNull(ToolTip.GetTip(f.Window.KeyListMenuItem));
        Assert.Null(f.Window.KeyListMenuItem.InputGesture);   // 初期値はキーなし
    });

    [Fact]
    public void 表示中のモードとアプリ全体を出し_すべてのモードも出せる() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.SwitchModeCommand.Execute(ModeIds.Sequencer);
        var window = new KeyListWindow(f.Shell, OsKind.Windows);

        Assert.Contains(window.Shown, r => r.Name == "クオンタイズ" && r.KeyText == "Q");
        Assert.Contains(window.Shown, r => r.Scope == "アプリ全体" && r.Name == "保存" && r.KeyText == "Ctrl+S");
        Assert.DoesNotContain(window.Shown, r => r.Name == "ミュート");

        window.SetAllModes(true);
        Assert.Contains(window.Shown, r => r.Name == "ミュート");
        Assert.Contains("変えられないキー", window.ReservedText.Text, StringComparison.Ordinal);
        Assert.Contains("表示中：", window.ScopeText.Text, StringComparison.Ordinal);
    });

    [Fact]
    public void Macではキーを記号で出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        var window = new KeyListWindow(f.Shell, OsKind.MacOS);
        Assert.Contains(window.Shown, r => r.Name == "名前を付けて保存" && r.KeyText == "⌘⇧S");
    });

    [Fact]
    public void コマンドで窓を開き_キー割り当てのボタンで閉じてから割り当て画面を開く() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        int keyAssign = 0;
        f.Shell.KeyAssignRequested += (_, _) => keyAssign++;
        Assert.True(f.Shell.ExecuteShortcut("App.KeyList"));
        Ui.Flush();
        KeyListWindow window = f.Window.OwnedWindows.OfType<KeyListWindow>().Single();

        window.KeyAssignButton.Command = null;
        window.KeyAssignButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();

        Assert.False(window.IsVisible);
        Assert.Equal(1, keyAssign);
        foreach (Window w in f.Window.OwnedWindows.ToList())
        {
            w.Close();
        }
    });

    [Fact]
    public void デザイナー用に作れる() => Ui.Run(() =>
    {
        var window = new KeyListWindow();
        Assert.Empty(window.Shown);
    });
}
