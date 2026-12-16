using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using MusicSoftware.App.Avalonia.Docking;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Layout;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>細かい分かれ道（防御のための確認や、まれな順番）のテスト。</summary>
public class DetailTests
{
    private static void Press(TopLevel window, Key key)
    {
        HeadlessWindowExtensions.KeyPress(window, key, RawInputModifiers.None, PhysicalKey.None, null);
        HeadlessWindowExtensions.KeyRelease(window, key, RawInputModifiers.None, PhysicalKey.None, null);
        Ui.Flush();
    }

    [Fact]
    public void 準備中のパネルは中のモードの使えるかを返す()
    {
        var panel = new PreparingPanelModule(new PlaceholderModeModule("p", "パネル", string.Empty, 1), DockPanelSide.Left, 100);
        Assert.Equal(new PlaceholderModeModule("p", "パネル", string.Empty, 1).IsAvailable, panel.IsAvailable);
    }

    [Fact]
    public void 中身のないキー割り当て画面はキーを受け取らない() => Ui.Run(() =>
    {
        var window = new KeyAssignWindow();
        window.Show();
        Press(window, Key.A);
        window.Close();
    });

    [Fact]
    public void デバイスが変わるとステータスバーの名前を変える() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Rig.Output.RaiseChanged("新しいスピーカー");
        Ui.Flush();
        Assert.Equal("新しいスピーカー", f.Shell.OutputDeviceName);
    });

    [Fact]
    public void 続けて閉じると閉じ直しはしない() => Ui.Run(() =>
    {
        var f = new ShellFixture(ShellFixture.With(new TestModule("t", 1)));
        f.Window.Close(); // 確認を済ませ、閉じ直しを予約する
        f.Window.Close(); // 予約が動く前に閉じる
        Ui.Flush();
        Assert.False(f.Window.IsVisible);
        f.Host.Dispose();
    });

    [Fact]
    public void 新しいメイン画面があれば古い画面を閉じてもそちらへキーを渡す() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        using var f = new ShellFixture(ShellFixture.With(module));
        var second = new MainWindow(f.Shell, f.Host.Factories, f.Host.Services, f.Rig.Settings);
        f.Window.Close();
        Ui.Flush();

        var host = new HostWindow();
        host.Show();
        Ui.Flush();
        int before = module.Keys.Count;
        Press(host, Key.E);
        Assert.Equal(before + 2, module.Keys.Count);

        // メイン画面がないときは何もしない
        second.Show();
        second.Close();
        Ui.Flush();
        Press(host, Key.E);
        Assert.Equal(before + 2, module.Keys.Count);
        host.Close();
    });

    [Fact]
    public void モード画面を隠しても_パネルでなければシェルに伝えない() => Ui.Run(() =>
    {
        using var f = new ShellFixture(ShellFixture.With(new TestModule("t", 1), new TestModule("u", 2), new TestModule("v", 3)));
        IDockable document = DockLayoutBuilder.AllDockables(f.Window.Layout).OfType<ModeDocument>().First(d => d.Module.Id == "u");
        f.Window.Layout.Factory!.HideDockable(document);
        Ui.Flush();
        Assert.Contains("browser", f.Shell.Modes.Select(m => m.Id));

        // 配置から取り除かれたモード画面へ切り替えても、タブを選ばずに続ける
        IDockable removed = DockLayoutBuilder.AllDockables(f.Window.Layout).OfType<ModeDocument>().First(d => d.Module.Id == "v");
        f.Window.Layout.Factory!.RemoveDockable(removed, collapse: false);
        Assert.Null(DockLayoutBuilder.Find(f.Window.Layout, "v"));
        f.Shell.SwitchTo("v");
        Ui.Flush();
        Assert.Equal("v", f.Shell.CurrentModeId);
    });

    [Fact]
    public void パネルの中の部品と_パネル以外の部品のフォーカス() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        var inner = new Button { Content = "中の部品" };
        var panelView = new Border { Child = inner };
        var documentButton = new Button { Content = "モード画面の部品" };
        var panel = new PreparingPanelModule(new PlaceholderModeModule("p", "パネル", string.Empty, 80), DockPanelSide.Right, 200);
        var modes = new List<Shared.Avalonia.Modes.IModeViewFactory> { new TestFactory(module, () => documentButton), new TestFactory(panel, () => panelView) };
        using var f = new ShellFixture(modes);

        // パネルの中の部品（入れ物そのものではない）にフォーカス → パネルへ（今のモードには届かない）
        inner.Focus();
        Press(f.Window, Key.C);
        Assert.Empty(module.Keys);

        // モード画面の部品にフォーカス → 今のモードへ
        documentButton.Focus();
        Press(f.Window, Key.C);
        Assert.Equal(2, module.Keys.Count);
    });

    // つまみにフォーカスがあるときのキーの振り分け（Issue #127）。
    // 「押した」×「つまみにフォーカス」×「つまみで使うキー」の組み合わせ（複数条件網羅）
    [Fact]
    public void つまみにフォーカスがあるときはつまみのキーをモードへ渡さない() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        var knob = new Shared.Avalonia.Controls.KnobControl { Value = 0.5, SmallChange = 0.1 };
        var button = new Button { Content = "ほかの部品" };
        var view = new StackPanel { Children = { knob, button } };
        using var f = new ShellFixture(new List<Shared.Avalonia.Modes.IModeViewFactory> { new TestFactory(module, () => view) });

        // 押した・つまみ・つまみのキー → つまみが動き、モードには離したときだけ届く（離したときは振り分けない）
        knob.Focus();
        Press(f.Window, Key.Up);
        Assert.Equal(0.6, knob.Value, 6);
        Assert.DoesNotContain(module.Keys, k => k.Key == "Up" && k.IsDown);
        Assert.Contains(module.Keys, k => k.Key == "Up" && !k.IsDown);

        // 押した・つまみ・つまみで使わないキー → モードへ
        Press(f.Window, Key.C);
        Assert.Contains(module.Keys, k => k.Key == "C" && k.IsDown);

        // 押した・つまみ以外・矢印キー → モードへ（シーケンサーの移調などはこれまでどおり）
        button.Focus();
        Press(f.Window, Key.Down);
        Assert.Contains(module.Keys, k => k.Key == "Down" && k.IsDown);
        Assert.Equal(0.6, knob.Value, 6);
    });

    // Tab で選んだ部品のキーの振り分け（Issue #185）。
    // 「Tab で選んだか」×「先に受け取る部品か」の組み合わせと、マウスで押すと元に戻ること
    [Fact]
    public void Tabで選んだボタンやスライダーはSpaceと矢印を部品で使う_マウスで押すとショートカットに戻る() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        int clicks = 0;
        var button = new Button { Content = "ボタン" };
        button.Click += (_, _) => clicks++;
        var slider = new Slider { Minimum = 0, Maximum = 10, Value = 5, SmallChange = 1, Width = 100 };
        var view = new StackPanel { Children = { button, slider } };
        using var f = new ShellFixture(new List<Shared.Avalonia.Modes.IModeViewFactory> { new TestFactory(module, () => view) });

        // Tab で選んでいない・ボタン → Space はモードへ（今までどおり）
        button.Focus();
        Press(f.Window, Key.Space);
        Assert.Contains(module.Keys, k => k.Key == "Space" && k.IsDown);
        Assert.Equal(0, clicks);

        // Tab で選んだ・ボタン → Space はボタンを押す（モードへは押したときを渡さない）
        module.Keys.Clear();
        HeadlessWindowExtensions.KeyPress(f.Window, Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        HeadlessWindowExtensions.KeyRelease(f.Window, Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        button.Focus();
        Press(f.Window, Key.Space);
        Assert.DoesNotContain(module.Keys, k => k.Key == "Space" && k.IsDown);
        Assert.Equal(1, clicks);

        // Tab で選んだ・スライダー → ← はスライダーを動かす
        slider.Focus();
        Press(f.Window, Key.Left);
        Assert.Equal(4, slider.Value, 6);
        Assert.DoesNotContain(module.Keys, k => k.Key == "Left" && k.IsDown);

        // Tab で選んだ・先に受け取らない部品のキー（スライダーで C）→ モードへ
        Press(f.Window, Key.C);
        Assert.Contains(module.Keys, k => k.Key == "C" && k.IsDown);

        // マウスで押した後は、スライダーにフォーカスがあっても ← はモードへ
        HeadlessWindowExtensions.MouseDown(f.Window, new Point(1, 1), MouseButton.Left, RawInputModifiers.None);
        HeadlessWindowExtensions.MouseUp(f.Window, new Point(1, 1), MouseButton.Left, RawInputModifiers.None);
        slider.Focus();
        Press(f.Window, Key.Left);
        Assert.Contains(module.Keys, k => k.Key == "Left" && k.IsDown);
        Assert.Equal(4, slider.Value, 6);
    });

    [Fact]
    public void 表示前でフォーカスがなくてもキーを渡す() => Ui.Run(() =>
    {
        var module = new TestModule("t", 1);
        using var f = new ShellFixture(ShellFixture.With(module), show: false);
        f.Window.RouteKey(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C }, isDown: true);
        f.Window.RouteKey(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.C }, isDown: false);
        Assert.Equal(2, module.Keys.Count);
    });

    // 描くと失敗する部品
    private sealed class BrokenVisual : Control
    {
        public override void Render(global::Avalonia.Media.DrawingContext context) => throw new InvalidOperationException("描けません");
    }

    [Fact]
    public void 画面の画像を作れなければログに残して何も添えない() => Ui.Run(() =>
    {
        var logger = new ListLogger();
        var visual = new BrokenVisual();
        visual.Measure(new Size(10, 10));
        visual.Arrange(new Rect(0, 0, 10, 10));
        Assert.Null(MainWindow.Capture(visual, new Size(0, 10), 1, logger)); // 幅がない
        Assert.Null(MainWindow.Capture(visual, new Size(10, 0), 1, logger)); // 高さがない
        Assert.Empty(logger.Lines);
        Assert.Null(MainWindow.Capture(visual, new Size(10, 10), 1, logger));
        Assert.Contains(logger.Lines, e => e.Contains("画面の画像", StringComparison.Ordinal));
    });

    [Fact]
    public void 読めない位置や最大化でない位置() => Ui.Run(() =>
    {
        using var f = new ShellFixture(show: false);
        MainWindow w = f.Window;
        w.RestorePlacement(new WindowPlacement { Left = 10, Top = 20, Width = double.NaN, Height = 700 });
        Assert.Equal(WindowStartupLocation.CenterScreen, w.WindowStartupLocation);

        w.RestorePlacement(new WindowPlacement { Left = 10, Top = 20, Width = 900, Height = 700, Maximized = false });
        Assert.Equal(WindowStartupLocation.Manual, w.WindowStartupLocation);
        Assert.Equal(WindowState.Normal, w.WindowState);

        // 画面の範囲がわからなければ戻さない
        w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        w.RestorePlacement(new WindowPlacement { Left = 10, Top = 20, Width = 900, Height = 700 }, null);
        Assert.Equal(WindowStartupLocation.CenterScreen, w.WindowStartupLocation);
    });

    [Fact]
    public void スマホ取り込みのQRはアドレスがあり受け付け中のときだけ作る() => Ui.Run(() =>
    {
        Assert.Null(PhoneImportWindow.CreateQr(null, true));
        Assert.Null(PhoneImportWindow.CreateQr(null, false));
        Assert.Null(PhoneImportWindow.CreateQr("http://192.0.2.1:8080/", false));
        Assert.NotNull(PhoneImportWindow.CreateQr("http://192.0.2.1:8080/", true));
    });

    [Fact]
    public void スマホ取り込みの結果を一覧に出し_中身のない画面も閉じられる() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Window.OpenPhoneImport();
        PhoneImportWindow window = f.Window.PhoneImportWindow!;
        var vm = (PhoneImportViewModel)window.DataContext!;
        vm.Received.Add(new PhoneImportResultItem("12:34:56", "録音.m4a", "取り込みました", true));
        Ui.Flush();
        Assert.False(window.FindControl<TextBlock>("EmptyText")!.IsVisible);
        Assert.Contains(window.GetVisualDescendantsOf<TextBlock>(), t => t.Inlines?.Any(i => i is global::Avalonia.Controls.Documents.Run { Text: "録音.m4a" }) == true);
        window.Close();

        var designer = new PhoneImportWindow();
        designer.Show();
        designer.Close();
        Ui.Flush();
        Assert.False(designer.IsVisible);
    });
}

/// <summary>入れ物（DockableViewHost）のテスト。</summary>
public class DockableViewHostTests
{
    // 変更を知らせない中身
    private sealed class QuietDockable : IModeDockable
    {
        public QuietDockable(Control view) => View = view;

        public IModeModule Module { get; } = new PlainModule("q", 1);

        public Control? View { get; set; }
    }

    [Fact]
    public void 変更を知らせない中身でも表示する() => Ui.Run(() =>
    {
        var view = new TextBlock();
        var host = new DockableViewHost(new QuietDockable(view));
        Assert.Same(view, host.Content);
    });

    [Fact]
    public void ほかの入れ物が持っている中身は外してから持ち_外された入れ物は画面から外れても何もしない() => Ui.Run(() =>
    {
        var view = new TextBlock();
        var dockable = new QuietDockable(view);
        var first = new DockableViewHost(dockable);
        var window = new Window { Content = first };
        window.Show();
        Ui.Flush();

        var second = new DockableViewHost(dockable);
        Assert.Null(first.Content);
        Assert.Same(view, second.Content);

        window.Content = null; // first が画面から外れる（中身はもうない）
        Ui.Flush();
        Assert.Same(view, second.Content);
        window.Close();
    });

    [Fact]
    public void テンプレートは中身のある部品だけに当たり_nullや別の型には当たらない() => Ui.Run(() =>
    {
        // 型だけの指定だと null にも当たり、モード画面の中の空の表示枠で落ちていた
        Assert.True(DockableViewHost.ViewTemplate.Match(new QuietDockable(new TextBlock())));
        Assert.False(DockableViewHost.ViewTemplate.Match(null));
        Assert.False(DockableViewHost.ViewTemplate.Match("文字"));
    });
}
