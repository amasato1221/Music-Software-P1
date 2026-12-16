using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using MusicSoftware.App.Avalonia;
using MusicSoftware.App.Avalonia.Docking;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Settings;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.App.Avalonia.Tests;

public class MainWindowTests
{
    private static void Key(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None, bool release = true)
    {
        HeadlessWindowExtensions.KeyPress(window, key, modifiers, PhysicalKey.None, null);
        if (release)
        {
            HeadlessWindowExtensions.KeyRelease(window, key, modifiers, PhysicalKey.None, null);
        }

        Ui.Flush();
    }

    // ヘッドレスではほかのウィンドウを出しても非アクティブにならないため、OS からの知らせを直接起こす
    private static void Deactivate(Window window)
    {
        object impl = window.PlatformImpl!;
        var deactivated = (Action)impl.GetType().GetProperty("Deactivated")!.GetValue(impl)!;
        deactivated();
        Ui.Flush();
    }

    [Fact]
    public void 起動するとメニュー_ステータスバー_配置を作る() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MainWindow w = f.Window;
        Assert.Equal(f.Shell.WindowTitle, w.Title);
        Assert.NotNull(w.Icon);
        Assert.Equal(new[] { "ファイル(_F)", "編集(_E)", "表示(_V)", "ツール(_T)", "ヘルプ(_H)" }, w.MainMenu.Items.OfType<MenuItem>().Select(m => m.Header));
        Assert.Equal("出力: スピーカー ▾", w.OutputDeviceButton.Content);
        Assert.False(w.ReleaseNotesButton.IsVisible);
        Assert.False(w.ApplyUpdateButton.IsVisible);
        Assert.False(w.FeedbackMenuItem.IsVisible);
        Assert.Equal(7, DockLayoutBuilder.AllDockables(w.Layout).OfType<IModeDockable>().Count());
        Assert.True(f.Shell.IsPanelVisible("browser"));
        Assert.Equal(KeyModifiers.Alt, ShellFixture.Item(w.MainMenu.Items.OfType<MenuItem>().First(), "終了(_X)").InputGesture!.KeyModifiers);
        Assert.Equal(new KeyGesture(global::Avalonia.Input.Key.Z, KeyModifiers.Control), w.UndoMenuItem.InputGesture);
        Assert.Equal(new KeyGesture(global::Avalonia.Input.Key.OemComma, KeyModifiers.Control), w.SettingsMenuItem.InputGesture);
        Assert.Null(w.KeyAssignMenuItem.InputGesture);
        Assert.NotNull(w.CaptureScreenshot());
    });

    [Fact]
    public void Macではコマンドキーで表示する() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        Assert.Equal(KeyModifiers.Meta, f.Window.UndoMenuItem.InputGesture!.KeyModifiers);
        MenuItem exit = ShellFixture.Item(f.Window.MainMenu.Items.OfType<MenuItem>().First(), "終了(_X)");
        Assert.Equal(new KeyGesture(global::Avalonia.Input.Key.Q, KeyModifiers.Meta), exit.InputGesture);
    });

    [Fact]
    public void モードを切り替えると配置のタブも合わせる() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.SwitchTo("synth");
        Ui.Flush();
        var synth = (ModeDocument)DockLayoutBuilder.Find(f.Window.Layout, "synth")!;
        Assert.Same(synth, synth.Owner is IDock owner ? owner.ActiveDockable : null);

        // タブを選ぶとシェルの今のモードが変わる。パネルを選んでも変えない
        var player = (ModeDocument)DockLayoutBuilder.Find(f.Window.Layout, "player")!;
        f.Window.DockHost.Factory!.SetActiveDockable(player);
        Assert.Equal("player", f.Shell.CurrentModeId);
        f.Window.DockHost.Factory!.SetActiveDockable((IDockable)DockLayoutBuilder.Find(f.Window.Layout, "browser")!);
        Assert.Equal("player", f.Shell.CurrentModeId);

        // 表示メニューから切り替える
        ShellFixture.Press(ShellFixture.Item(f.Window.ViewMenu, "シーケンサー"));
        Assert.Equal("sequencer", f.Shell.CurrentModeId);
    });

    [Fact]
    public void パネルを隠して戻せる() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MainWindow w = f.Window;
        MenuItem browser = ShellFixture.Item(w.ViewMenu, "素材ブラウザ");
        Assert.Equal(MenuItemToggleType.CheckBox, browser.ToggleType);

        w.TogglePanel("browser");
        Assert.False(f.Shell.IsPanelVisible("browser"));
        w.UpdateViewMenuChecks();
        Assert.False(browser.IsChecked);

        // シェルからの「パネルを出す」（パネルのモードへの切り替え）
        f.Shell.SwitchTo("browser");
        Assert.True(f.Shell.IsPanelVisible("browser"));
        w.ViewMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
        Assert.True(browser.IsChecked);

        // 表示メニューのチェックで隠す。出ているパネルをもう一度出しても変わらない
        ShellFixture.Press(browser);
        Assert.False(f.Shell.IsPanelVisible("browser"));
        ShellFixture.Press(browser);
        w.ShowPanel("browser");
        Assert.True(f.Shell.IsPanelVisible("browser"));

        // パネルでないもの・ないものは何もしない
        w.ShowPanel("player");
        w.TogglePanel("ない");
        Assert.True(f.Shell.IsPanelVisible("browser"));

        // × で閉じると隠す（表示メニューで戻せる）
        var panel = (IDockable)DockLayoutBuilder.Find(w.Layout, "browser")!;
        w.DockHost.Factory!.CloseDockable(panel);
        Assert.False(f.Shell.IsPanelVisible("browser"));
    });

    [Fact]
    public void 配置を元に戻す() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Window.TogglePanel("browser");
        IRootDockAlias before = new(f.Window.Layout);
        f.Shell.ResetLayoutCommand.Execute(null);
        Ui.Flush();
        Assert.NotSame(before.Root, f.Window.Layout);
        Assert.Same(f.Window.Layout, f.Window.DockHost.Layout);
        Assert.True(f.Shell.IsPanelVisible("browser"));
        Assert.Equal("画面の配置を元に戻しました", f.Window.StatusText.Text);
    });

    private sealed record IRootDockAlias(Dock.Model.Controls.IRootDock Root);

    [Fact]
    public void 終了すると配置と位置を保存し次の起動で読み戻す() => Ui.Run(() =>
    {
        var rig = new ShellFixture();
        rig.Window.TogglePanel("browser");
        rig.Window.Close();
        Ui.Flush();
        Assert.False(rig.Window.IsVisible);
        Assert.True(rig.Rig.Settings.Has(DockLayoutState.SettingsId));
        string? saved = rig.Rig.Settings.Load<DockLayoutSettings>(DockLayoutState.SettingsId).Layout;
        Assert.Contains("browser", DockLayoutState.FromJson(saved)!.HiddenPanels);
        Assert.NotNull(rig.Shell.AppSettings.Window);
        rig.Host.Dispose();

        using var next = new ShellFixture(prepare: r => r.Settings.Save(DockLayoutState.SettingsId, new DockLayoutSettings { Layout = saved }));
        Assert.False(next.Shell.IsPanelVisible("browser"));
    });

    [Fact]
    public void 配置を読めない_保存できないときはログに残して続ける() => Ui.Run(() =>
    {
        var f = new ShellFixture(prepare: r =>
        {
            r.Settings.LoadError = s => s == DockLayoutState.SettingsId ? new IOException("読めない") : null;
            r.Settings.SaveError = s => s == DockLayoutState.SettingsId ? new IOException("書けない") : null;
        });
        Assert.Contains("W 画面の配置を読めませんでした", f.Rig.Logger.Lines);
        f.Window.Close();
        Ui.Flush();
        Assert.Contains("W 画面の配置を保存できませんでした", f.Rig.Logger.Lines);
        Assert.False(f.Window.IsVisible);
        f.Host.Dispose();
    });

    [Fact]
    public void 閉じる前に確認し閉じないと答えたら閉じない() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        var answer = new TaskCompletionSource<bool>();
        module.CloseCheck = () => answer.Task;
        var f = new ShellFixture(ShellFixture.With(module));

        f.Window.Close();
        Ui.Flush();
        f.Window.Close(); // 確認中にもう一度押しても止めるだけ
        Ui.Flush();
        answer.SetResult(false);
        Ui.Flush();
        Assert.True(f.Window.IsVisible);

        // 確認で例外が出ても閉じられなくならない
        module.CloseCheck = () => Task.FromException<bool>(new InvalidOperationException("確認に失敗"));
        f.Window.Close();
        Ui.Flush();
        Assert.True(f.Window.IsVisible);
        Assert.Contains("E 閉じる前の確認に失敗しました", f.Rig.Logger.Lines);

        // 終了の命令で閉じる
        module.CloseCheck = null;
        f.Shell.ExitCommand.Execute(null);
        Ui.Flush();
        Assert.False(f.Window.IsVisible);
        f.Host.Dispose();
    });

    [Fact]
    public void ステータスと更新の状態を写す() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.Report("お知らせ");
        Assert.Equal("お知らせ", f.Window.StatusText.Text);
        f.Rig.Output.RaiseChanged("USB");
        Ui.Flush();
        Assert.Equal("出力: USB ▾", f.Window.OutputDeviceButton.Content);
        Assert.Equal(f.Shell.UpdateStatus, f.Window.UpdateStatusText.Text);
    });

    [Fact]
    public void 元に戻すと操作の履歴() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        using var f = new ShellFixture(ShellFixture.With(module));
        MainWindow w = f.Window;
        Assert.False(w.HistoryMenu.IsEnabled);
        for (int i = 0; i < MainWindow.HistoryMenuMax + 2; i++)
        {
            module.Do($"操作{i}");
        }

        Ui.Flush();
        Assert.Equal($"元に戻す：操作{MainWindow.HistoryMenuMax + 1}", w.UndoMenuItem.Header);

        // 「操作の履歴」自身を開いたときは作り直さない。編集メニューを開いたときに作り直す
        w.HistoryMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
        Assert.Empty(w.HistoryMenu.Items);
        w.EditMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
        Assert.Equal(MainWindow.HistoryMenuMax, w.HistoryMenu.Items.Count);
        Assert.True(w.HistoryMenu.IsEnabled);

        ShellFixture.Press((MenuItem)w.HistoryMenu.Items[1]!);
        Assert.Equal(MainWindow.HistoryMenuMax, module.History.UndoNames.Count);
        Assert.Equal("元に戻す：操作29", w.UndoMenuItem.Header);
    });

    [Fact]
    public void キーをシェルへ渡す() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        using var f = new ShellFixture(ShellFixture.With(module), os: OsKind.MacOS);
        MainWindow w = f.Window;
        w.Focus();
        HeadlessWindowExtensions.KeyPress(w, global::Avalonia.Input.Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        HeadlessWindowExtensions.KeyPress(w, global::Avalonia.Input.Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        HeadlessWindowExtensions.KeyRelease(w, global::Avalonia.Input.Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        Ui.Flush();
        Assert.Equal(new[] { (true, false), (true, true), (false, false) }, module.Keys.Select(k => (k.IsDown, k.IsRepeat)));

        // ほかのウィンドウへ移ると押しっぱなしを忘れる
        HeadlessWindowExtensions.KeyPress(w, global::Avalonia.Input.Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
        Deactivate(w);
        HeadlessWindowExtensions.KeyPress(w, global::Avalonia.Input.Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
        Assert.False(module.Keys[^1].IsRepeat);

        // Mac の ⌘ は Ctrl として扱う
        Key(w, global::Avalonia.Input.Key.D2, RawInputModifiers.Meta);
        Assert.Equal(("D2", true), (module.Keys[^1].Key, module.Keys[^1].Ctrl));
    });

    [Fact]
    public void 文字入力欄ではキーを渡さずパネルの中ではパネルへ() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        var panelButton = new Button { Content = "パネルの中" };
        var panel = new PreparingPanelModule(new PlaceholderModeModule("p", "パネル", string.Empty, 80), DockPanelSide.Right, 200);
        var modes = new List<Shared.Avalonia.Modes.IModeViewFactory> { new TestFactory(module), new TestFactory(panel, () => panelButton) };
        using var f = new ShellFixture(modes);
        MainWindow w = f.Window;

        TextBox box = w.GetVisualDescendantsOf<TextBox>().First(t => t.Text == "t");
        box.Focus();
        Key(w, global::Avalonia.Input.Key.C);
        Assert.Empty(module.Keys);

        // パネルの中にフォーカスがあるときはパネルへ渡す（今のモードには届かない）
        panelButton.Focus();
        Key(w, global::Avalonia.Input.Key.C);
        Assert.Empty(module.Keys);
    });

    [Fact]
    public void 切り離したウィンドウのキーもメイン画面へ渡す() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        using var f = new ShellFixture(ShellFixture.With(module));
        var host = new HostWindow();
        host.Show();
        Ui.Flush();
        Key(host, global::Avalonia.Input.Key.E);
        Assert.Equal(2, module.Keys.Count);
        host.Close();
    });

    [Fact]
    public void 全画面にするとモード画面だけを出し戻すと元に戻る() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        using var f = new ShellFixture(ShellFixture.With(module));
        MainWindow w = f.Window;
        var dockable = DockLayoutBuilder.Find(w.Layout, "t")!;
        Control view = dockable.View!;

        module.IsFullScreen = true;
        Ui.Flush();
        Assert.True(w.IsInFullScreen);
        Assert.Equal(WindowState.FullScreen, w.WindowState);
        Assert.False(w.MainMenu.IsVisible);
        Assert.False(w.StatusBar.IsVisible);
        Assert.False(w.DockHost.IsVisible);
        Assert.Same(view, w.FullScreenHost.Content);
        Assert.Null(dockable.View);
        w.ApplyFullScreen(true); // 同じ状態なら何もしない

        module.IsFullScreen = false;
        Ui.Flush();
        Assert.Equal(WindowState.Normal, w.WindowState);
        Assert.True(w.MainMenu.IsVisible);
        Assert.Same(view, dockable.View);
        Assert.Null(w.FullScreenHost.Content);
    });

    [Fact]
    public void 配置にないモードの全画面でも動く() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        using var f = new ShellFixture(ShellFixture.With(module));
        MainWindow w = f.Window;
        f.Shell.SwitchTo("browser"); // パネルは今のモードにならない
        var docs = DockLayoutBuilder.AllDockables(w.Layout).OfType<Dock.Model.Controls.IDocumentDock>().Single();
        docs.VisibleDockables!.Clear(); // モード画面が配置から消えた状態
        w.ApplyFullScreen(true);
        Assert.Null(w.FullScreenHost.Content);
        w.ApplyFullScreen(false);
        Assert.True(w.DockHost.IsVisible);
    });

    [Fact]
    public void 画面を作れないモードは準備中にする() => Ui.Run(() =>
    {
        var bad = new PlainModule("bad", 1);
        var modes = new List<Shared.Avalonia.Modes.IModeViewFactory> { new TestFactory(bad, () => throw new InvalidOperationException("作れない")) };
        using var f = new ShellFixture(modes);
        Assert.Contains("E モード「bad」の画面を作成できませんでした", f.Rig.Logger.Lines);
        Assert.IsType<Shared.Avalonia.Modes.PlaceholderView>(DockLayoutBuilder.Find(f.Window.Layout, "bad")!.View);
    });

    [Fact]
    public void 材料なしでは作れない() => Ui.Run(() =>
    {
        using var f = new ShellFixture(show: false);
        Assert.Throws<ArgumentNullException>(() => new MainWindow(null!, f.Host.Factories, f.Host.Services, f.Rig.Settings));
        Assert.Throws<ArgumentNullException>(() => new MainWindow(f.Shell, f.Host.Factories, null!, f.Rig.Settings));
        Assert.Throws<ArgumentNullException>(() => new MainWindow(f.Shell, f.Host.Factories, f.Host.Services, null!));
        Assert.Throws<ArgumentNullException>(() => new MainWindow(f.Shell, null!, f.Host.Services, f.Rig.Settings));
    });

    [Fact]
    public void 位置を戻し保存する() => Ui.Run(() =>
    {
        using var f = new ShellFixture(show: false);
        MainWindow w = f.Window;
        w.RestorePlacement(null);
        Assert.Equal(WindowStartupLocation.CenterScreen, w.WindowStartupLocation);

        w.RestorePlacement(new WindowPlacement { Left = 10, Top = 20, Width = 900, Height = 700, Maximized = true });
        Assert.Equal(WindowStartupLocation.Manual, w.WindowStartupLocation);
        Assert.Equal(900, w.Width);
        Assert.Equal(WindowState.Maximized, w.WindowState);
        w.Show();
        Ui.Flush();
        WindowPlacement captured = w.CapturePlacement();
        Assert.True(captured.Maximized);
        Assert.Equal(900, captured.Width);

        w.WindowState = WindowState.Normal;
        Ui.Flush();
        Assert.False(w.CapturePlacement().Maximized);
    });

    [Fact]
    public void 画面の範囲を合わせる()
    {
        Assert.Null(MainWindow.VirtualScreen(null));
        Assert.Null(MainWindow.VirtualScreen(Array.Empty<(PixelRect, double)>()));
        Rect area = MainWindow.VirtualScreen(new[]
        {
            (new PixelRect(0, 0, 3840, 2160), 2.0),
            (new PixelRect(3840, 0, 1920, 1080), 0.0),
        })!.Value;
        Assert.Equal(new Rect(0, 0, 5760, 1080), area);
    }

    [Fact]
    public void アイコンを読めなくても続ける()
    {
        Assert.Null(MainWindow.LoadIcon(new Uri("avares://MusicSoftware.App.Avalonia/ない.ico")));
    }

    [Fact]
    public void 表示前は画面の画像を作らない() => Ui.Run(() =>
    {
        using var f = new ShellFixture(show: false);
        Assert.Null(f.Window.CaptureScreenshot());
    });
    [Fact]
    public void 再生中のモードをステータスバーに出し_押すと移り_Ctrlピリオドで止める() => Ui.Run(() =>
    {
        var other = new TestModule("other", 1);
        var sound = new SoundTestModule("sound", 2);
        using var f = new ShellFixture(ShellFixture.With(other, sound));
        f.Shell.SwitchTo("other");
        Ui.Flush();
        Assert.False(f.Window.SoundingPanel.IsVisible);
        Assert.Equal("すべての音を止める（Ctrl+.）", ToolTip.GetTip(f.Window.StopAllSoundButton));

        sound.SetSounding(true);
        Ui.Flush();
        Assert.True(f.Window.SoundingPanel.IsVisible);
        Assert.Equal("再生中: sound", f.Window.SoundingModeButton.Content);

        f.Window.SoundingModeButton.Command!.Execute(null);
        Ui.Flush();
        Assert.Equal("sound", f.Shell.CurrentModeId);

        Key(f.Window, global::Avalonia.Input.Key.OemPeriod, RawInputModifiers.Control);
        Assert.Equal(1, sound.StopCount);
        Assert.False(f.Window.SoundingPanel.IsVisible);
        Assert.Equal("すべての音を止めました", f.Window.StatusText.Text);

        sound.SetSounding(true);
        f.Window.StopAllSoundButton.Command!.Execute(null);
        Ui.Flush();
        Assert.Equal(2, sound.StopCount);
    });

    [Fact]
    public void Macではすべての音を止めるのキーをコマンド記号で出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        Assert.Equal("すべての音を止める（⌘.）", ToolTip.GetTip(f.Window.StopAllSoundButton));
    });

    private sealed class SoundTestModule : PlainModule, ISoundSourceMode
    {
        public SoundTestModule(string id, int order)
            : base(id, order)
        {
        }

        public event EventHandler? SoundingChanged;

        public bool IsSounding { get; private set; }

        public int StopCount { get; private set; }

        public void SetSounding(bool value)
        {
            IsSounding = value;
            SoundingChanged?.Invoke(this, EventArgs.Empty);
        }

        public void StopSound()
        {
            StopCount++;
            SetSounding(false);
        }
    }
}

/// <summary>見た目の木から探す。</summary>
internal static class VisualFind
{
    public static IEnumerable<T> GetVisualDescendantsOf<T>(this Visual root) =>
        global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>();

}
