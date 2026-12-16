using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>Mac の画面上部のメニューバー（Issue #123）の試験。</summary>
public class MacMenuBarTests
{
    private static readonly IReadOnlySet<MenuItem> NoExclude = new HashSet<MenuItem>();

    // ───────────── アクセスキーの印を取る ─────────────

    [Theory]
    [InlineData(null, "")]                        // null
    [InlineData("", "")]                          // 空
    [InlineData("シーケンサー", "シーケンサー")]   // 印なし
    [InlineData("ファイル(_F)", "ファイル")]       // 括弧付きの印
    [InlineData("設定(_S)…", "設定…")]            // 括弧付きの印の後ろに文字
    [InlineData("_Undo", "Undo")]                 // 括弧なしの印
    [InlineData("a__b", "a_b")]                   // 「__」は「_」そのもの
    public void アクセスキーの印を取る(string? header, string expected) => Assert.Equal(expected, MacMenuBar.StripAccessKey(header));

    // ───────────── 隠す ─────────────

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void 隠す_背面へ回す処理の結果を返す(bool result, bool expected)
    {
        int calls = 0;
        Assert.Equal(expected, MacMenuBar.HideApp(() =>
        {
            calls++;
            return result;
        }));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void 隠す_仕組みがなければ何もしない()
    {
        Assert.False(MacMenuBar.HideApp(null));
        Assert.Null(MacMenuBar.EnterBackgroundOf(null));
    }

    // ───────────── アプリ名のメニュー・ファイルメニュー ─────────────

    [Fact]
    public void アプリ名のメニューの並びとキー() => Ui.Run(() =>
    {
        var about = new CountCommand();
        var settings = new CountCommand();
        var keyAssign = new CountCommand();
        var exit = new CountCommand();
        int hidden = 0;
        var gesture = new KeyGesture(Key.OemComma, KeyModifiers.Meta);
        NativeMenu menu = MacMenuBar.BuildAppMenu(about, settings, gesture, keyAssign, () => hidden++, exit);

        Assert.Equal(
            new[] { "Music Software P1 について", "-", "設定…", "キー割り当て…", "-", "Music Software P1 を隠す", "-", "Music Software P1 を終了" },
            Headers(menu));
        NativeMenuItem[] items = menu.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).ToArray();
        Assert.Same(about, items[0].Command);
        Assert.Same(settings, items[1].Command);
        Assert.Equal(gesture, items[1].Gesture);
        Assert.Same(keyAssign, items[2].Command);
        Assert.Equal(new KeyGesture(Key.H, KeyModifiers.Meta), items[3].Gesture);
        Assert.Same(exit, items[4].Command);
        Assert.Equal(new KeyGesture(Key.Q, KeyModifiers.Meta), items[4].Gesture);

        // 隠すは渡した処理を呼ぶ。終了はコマンドを実行する
        Click(items[3]);
        Assert.Equal(1, hidden);
        Click(items[4]);
        Assert.Equal(1, exit.Count);
    });

    [Fact]
    public void アプリ名のメニュー_設定のキーがなければ出さない_隠す処理なしは例外() => Ui.Run(() =>
    {
        var c = new CountCommand();
        NativeMenu menu = MacMenuBar.BuildAppMenu(c, c, null, c, () => { }, c);
        Assert.Null(menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == "設定…").Gesture);
        Assert.Throws<ArgumentNullException>(() => MacMenuBar.BuildAppMenu(c, c, null, c, null!, c));
    });

    [Fact]
    public void ファイルメニューはウィンドウを閉じるだけ() => Ui.Run(() =>
    {
        int closed = 0;
        NativeMenuItem file = MacMenuBar.BuildFileMenu(() => closed++);
        Assert.Equal("ファイル", file.Header);
        NativeMenuItem close = Assert.IsType<NativeMenuItem>(Assert.Single(file.Menu!.Items));
        Assert.Equal("ウィンドウを閉じる", close.Header);
        Assert.Equal(new KeyGesture(Key.W, KeyModifiers.Meta), close.Gesture);
        Click(close);
        Assert.Equal(1, closed);
        Assert.Throws<ArgumentNullException>(() => MacMenuBar.BuildFileMenu(null!));
    });

    [Fact]
    public void ファイルメニューは元の項目を写し_区切りの後にウィンドウを閉じる() => Ui.Run(() =>
    {
        // 終了（外す）の前が区切り：区切りは重ねない。外す項目は写さない
        var exit = new MenuItem { Header = "終了(_X)" };
        var source = new MenuItem { Header = "ファイル(_F)" };
        source.Items.Add(new MenuItem { Header = "新規(_N)" });
        source.Items.Add(new Separator());
        source.Items.Add(exit);
        int closed = 0;
        NativeMenuItem file = MacMenuBar.BuildFileMenu(() => closed++, source, new HashSet<MenuItem> { exit });
        Assert.Equal(new[] { "新規", "-", "ウィンドウを閉じる" }, Headers(file.Menu!));
        Click(file.Menu!.Items.OfType<NativeMenuItem>().Last());
        Assert.Equal(1, closed);

        // 最後が区切りでない：区切りを足す。外す指定なし（null）は全部写す
        var plain = new MenuItem { Header = "ファイル(_F)" };
        plain.Items.Add(new MenuItem { Header = "開く(_O)…" });
        Assert.Equal(new[] { "開く…", "-", "ウィンドウを閉じる" }, Headers(MacMenuBar.BuildFileMenu(() => { }, plain).Menu!));

        // 写す項目がない（全部外す）：区切りは出さない
        var onlyExit = new MenuItem { Header = "ファイル(_F)" };
        var exit2 = new MenuItem { Header = "終了(_X)" };
        onlyExit.Items.Add(exit2);
        Assert.Equal(new[] { "ウィンドウを閉じる" }, Headers(MacMenuBar.BuildFileMenu(() => { }, onlyExit, new HashSet<MenuItem> { exit2 }).Menu!));
    });

    [Fact]
    public void ファイルメニューを開くと元のメニューに知らせて作り直す() => Ui.Run(() =>
    {
        var source = new MenuItem { Header = "ファイル(_F)" };
        source.Items.Add(new MenuItem { Header = "新規(_N)" });
        int opened = 0;
        source.SubmenuOpened += (_, e) =>
        {
            opened++;
            Assert.Same(source, e.Source);
            source.Items.Add(new MenuItem { Header = "最近使ったファイル(_R)" });   // 開いたときに中身を作り直すメニューのまね
        };
        NativeMenuItem file = MacMenuBar.BuildFileMenu(() => { }, source);
        NeedsUpdate(file.Menu!);
        Assert.Equal(1, opened);
        Assert.Equal(new[] { "新規", "最近使ったファイル", "-", "ウィンドウを閉じる" }, Headers(file.Menu!));
    });

    // ───────────── ウィンドウ内のメニューを写す ─────────────

    [Fact]
    public void 写す_区切りは先頭と続けてを出さない_外す項目とMenuItem以外は写さない() => Ui.Run(() =>
    {
        var moved = new MenuItem { Header = "設定(_S)…" };
        var a = new MenuItem { Header = "A(_A)" };
        var b = new MenuItem { Header = "B" };
        NativeMenu menu = MacMenuBar.Mirror(
            new object?[] { new Separator(), moved, new Separator(), a, new Separator(), new Separator(), "文字", null, b },
            new HashSet<MenuItem> { moved });
        Assert.Equal(new[] { "A", "-", "B" }, Headers(menu));
    });

    [Fact]
    public void 写す_引数がnullなら例外() => Ui.Run(() =>
    {
        Assert.Throws<ArgumentNullException>(() => MacMenuBar.Mirror(null!, NoExclude));
        Assert.Throws<ArgumentNullException>(() => MacMenuBar.Mirror(Array.Empty<object>(), null!));
        Assert.Throws<ArgumentNullException>(() => MacMenuBar.MirrorItem(null!, NoExclude));
        Assert.Throws<ArgumentNullException>(() => MacMenuBar.MirrorItem(new MenuItem(), null!));
    });

    [Fact]
    public void 写す_コマンドのある項目は押せるかをコマンドに任せる() => Ui.Run(() =>
    {
        var command = new CountCommand { CanRun = false };
        var gesture = new KeyGesture(Key.Z, KeyModifiers.Meta);
        var source = new MenuItem { Header = "元に戻す", Command = command, CommandParameter = "p", InputGesture = gesture };
        ToolTip.SetTip(source, "説明");
        NativeMenuItem item = MacMenuBar.MirrorItem(source, NoExclude);
        Assert.Equal("元に戻す", item.Header);
        Assert.Same(command, item.Command);
        Assert.Equal("p", item.CommandParameter);
        Assert.Equal(gesture, item.Gesture);
        Assert.Equal("説明", item.ToolTip);
        Assert.False(item.IsEnabled);
        Assert.Null(item.Menu);

        // 押せるようになったら押せる。押すとコマンドだけが動く（元の Click は送らない）
        int clicks = 0;
        source.Click += (_, _) => clicks++;
        command.CanRun = true;
        command.Raise();
        Assert.True(item.IsEnabled);
        Click(item);
        Assert.Equal(1, command.Count);
        Assert.Equal(0, clicks);
    });

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void 写す_コマンドのない項目は元のClickを送り_押せるかと見えるかを写す(bool enabled, bool visible) => Ui.Run(() =>
    {
        var source = new MenuItem { Header = "スマホから取り込み(_P)…", IsEnabled = enabled, IsVisible = visible };
        int clicks = 0;
        source.Click += (_, _) => clicks++;
        NativeMenuItem item = MacMenuBar.MirrorItem(source, NoExclude);
        Assert.Equal("スマホから取り込み…", item.Header);
        Assert.Equal(enabled, item.IsEnabled);
        Assert.Equal(visible, item.IsVisible);
        Assert.Null(item.ToolTip);
        Click(item);
        Assert.Equal(1, clicks);
    });

    [Theory]
    [InlineData(MenuItemToggleType.CheckBox, true)]
    [InlineData(MenuItemToggleType.CheckBox, false)]
    [InlineData(MenuItemToggleType.None, true)]
    public void 写す_チェックの項目はチェックも写す(MenuItemToggleType toggle, bool isChecked) => Ui.Run(() =>
    {
        var source = new MenuItem { Header = "素材ブラウザ", ToggleType = toggle, IsChecked = isChecked };
        NativeMenuItem item = MacMenuBar.MirrorItem(source, NoExclude);
        bool checkBox = toggle == MenuItemToggleType.CheckBox;
        Assert.Equal(checkBox ? MenuItemToggleType.CheckBox : MenuItemToggleType.None, item.ToggleType);
        Assert.Equal(checkBox && isChecked, item.IsChecked);
    });

    [Fact]
    public void 写す_子のある項目はサブメニューにし_開く直前に元を開いたことにして作り直す() => Ui.Run(() =>
    {
        var parent = new MenuItem { Header = "編集(_E)" };
        var child = new MenuItem { Header = "前" };
        parent.Items.Add(child);
        int opened = 0;
        parent.SubmenuOpened += (_, e) =>
        {
            Assert.Same(parent, e.Source);
            opened++;
            child.Header = "後";
        };
        NativeMenuItem item = MacMenuBar.MirrorItem(parent, NoExclude);
        Assert.Equal(new[] { "前" }, Headers(item.Menu!));

        NeedsUpdate(item.Menu!);
        Assert.Equal(1, opened);
        Assert.Equal(new[] { "後" }, Headers(item.Menu!));
    });

    [Theory]
    [InlineData(true, true)]    // 印あり → 子が空でもサブメニュー
    [InlineData(false, false)]  // 印なし・子なし → ただの項目
    public void 写す_開くと中身を作る印があれば空でもサブメニュー(bool tagged, bool expectSubmenu) => Ui.Run(() =>
    {
        var source = new MenuItem { Header = "操作の履歴(_H)", Tag = tagged ? SubmenuTag.Instance : "別の印" };
        NativeMenuItem item = MacMenuBar.MirrorItem(source, NoExclude);
        Assert.Equal(expectSubmenu, item.Menu is not null);
    });

    // ───────────── メイン画面 ─────────────

    [Fact]
    public void Macではウィンドウ内のメニューを隠して上部のバーに出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        MainWindow w = f.Window;
        Assert.False(w.MainMenu.IsVisible);
        Assert.Same(w.MacWindowMenu, NativeMenu.GetMenu(w));
        Assert.Same(w.MacAppMenu, NativeMenu.GetMenu(Application.Current!));
        Assert.Equal(new[] { "ファイル", "編集", "表示", "ツール", "ヘルプ" }, Headers(w.MacWindowMenu!));

        // ファイルは新規・開く・保存などを写し、終了（アプリ名のメニューにある）の代わりにウィンドウを閉じる
        string[] file = Headers(Sub(w.MacWindowMenu!, "ファイル"));
        Assert.Contains(file, h => h.StartsWith("開く", StringComparison.Ordinal));   // 見出しはモードごと（例「開く：曲を追加…」）
        Assert.Contains("最近使ったファイル", file);
        Assert.DoesNotContain("終了", file);
        Assert.Equal("ウィンドウを閉じる", file[^1]);

        // アプリ名のメニューへ移した項目（設定・キー割り当て・バージョン情報・終了）は写さない
        NativeMenu tools = Sub(w.MacWindowMenu!, "ツール");
        Assert.Equal(new[] { "スマホから取り込み…" }, Headers(tools));
        NativeMenu help = Sub(w.MacWindowMenu!, "ヘルプ");
        Assert.DoesNotContain("バージョン情報…", Headers(help));
        Assert.Contains("使い方…", Headers(help));

        // 元に戻すは ⌘Z、設定は ⌘,
        NativeMenu edit = Sub(w.MacWindowMenu!, "編集");
        Assert.Equal(new KeyGesture(Key.Z, KeyModifiers.Meta), edit.Items.OfType<NativeMenuItem>().First().Gesture);
        Assert.Equal(new KeyGesture(Key.OemComma, KeyModifiers.Meta), w.MacAppMenu!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "設定…").Gesture);

        // 隠す（ヘッドレスには隠す仕組みがないので何も起きない）
        Click(w.MacAppMenu.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Music Software P1 を隠す"));
        Assert.True(w.IsVisible);
    });

    [Fact]
    public void Macの編集メニューを開くと操作の履歴も今の状態になる() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        NativeMenu edit = Sub(f.Window.MacWindowMenu!, "編集");

        // 編集メニューを開く → 履歴を作り直してから写す。操作の履歴（空でもサブメニュー）を開いても編集メニューは作り直さない
        NeedsUpdate(edit);
        NativeMenu history = Sub(edit, "操作の履歴");
        Assert.Empty(history.Items);
        NeedsUpdate(history);
        Assert.Empty(history.Items);
    });

    [Fact]
    public void Macでキー割り当てを変えると上部のバーのキーも変わる() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        ShortcutBindings bindings = f.Shell.Shortcuts.Clone();
        bindings.SetKeys("App.Settings", new[] { new KeyChord("F2") });
        f.Shell.ApplyShortcuts(bindings);
        Assert.Equal(new KeyGesture(Key.F2), f.Window.MacAppMenu!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "設定…").Gesture);
    });

    [Fact]
    public void Macのファイルメニューで閉じるとウィンドウを閉じる() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        Click(Sub(f.Window.MacWindowMenu!, "ファイル").Items.OfType<NativeMenuItem>().Single(i => i.Header == "ウィンドウを閉じる"));
        Ui.Flush();
        Assert.False(f.Window.IsVisible);
    });

    [Fact]
    public void Mac以外はウィンドウ内のメニューのまま() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.Windows);
        Assert.True(f.Window.MainMenu.IsVisible);
        Assert.Null(f.Window.MacWindowMenu);
        Assert.Null(f.Window.MacAppMenu);
        Assert.Null(NativeMenu.GetMenu(f.Window));
    });

    // ───────────── 補助 ─────────────

    private static string[] Headers(NativeMenu menu) =>
        menu.Items.Select(i => i is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)i).Header ?? string.Empty).ToArray();

    private static NativeMenu Sub(NativeMenu menu, string header) =>
        menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == header).Menu!;

    // Mac のメニューから押されたときと同じ処理を呼ぶ（Avalonia の内部の入口）
    private static void Click(NativeMenuItem item) => Invoke(item, "INativeMenuItemExporterEventsImplBridge.RaiseClicked");

    // Mac のメニューが開く直前と同じ処理を呼ぶ
    private static void NeedsUpdate(NativeMenu menu) => Invoke(menu, "INativeMenuExporterEventsImplBridge.RaiseNeedsUpdate");

    private static void Invoke(object target, string suffix)
    {
        MethodInfo method = target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Single(m => m.Name.EndsWith(suffix, StringComparison.Ordinal));
        method.Invoke(target, null);
    }

    private sealed class CountCommand : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanRun { get; set; } = true;

        public int Count { get; private set; }

        public bool CanExecute(object? parameter) => CanRun;

        public void Execute(object? parameter) => Count++;

        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
