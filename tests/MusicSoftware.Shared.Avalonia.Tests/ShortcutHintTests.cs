using Avalonia.Controls;
using Avalonia.Input;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>ツールチップ・メニューのキー表示の添付プロパティ（ShortcutHint、Issue #182、Mac 版）のテスト。</summary>
public class ShortcutHintTests
{
    private static ShortcutBindings NewBindings() =>
        new(ShortcutCatalog.Create(new[] { ("player", "プレイヤー"), ("sequencer", "シーケンサー") }));

    // 表記元と OS を差し替えて動かし、終わったら戻す
    private static void WithSource(OsKind os, Action<ShortcutHints, ShortcutBindings> test) => Ui.Run(() =>
    {
        ShortcutHints oldSource = ShortcutHint.Source;
        OsKind oldOs = ShortcutHint.Os;
        var hints = new ShortcutHints();
        ShortcutBindings bindings = NewBindings();
        hints.Update(bindings);
        ShortcutHint.Source = hints;
        ShortcutHint.Os = os;
        try
        {
            test(hints, bindings);
        }
        finally
        {
            ShortcutHint.Source = oldSource;
            ShortcutHint.Os = oldOs;
        }
    });

    [Fact]
    public void ツールチップに今のキーを添える_表示中なら割り当ての変更に追従する() => WithSource(OsKind.Windows, (hints, bindings) =>
    {
        var button = new Button();
        ShortcutHint.SetText(button, "再生・停止");
        ShortcutHint.SetCommands(button, "Sequencer.PlayStop");
        Assert.Equal("再生・停止（Space）", ToolTip.GetTip(button));
        Assert.Equal("再生・停止", ShortcutHint.GetText(button));
        Assert.Equal("Sequencer.PlayStop", ShortcutHint.GetCommands(button));

        using var window = new TestWindow(button);
        bindings.SetKeys("Sequencer.PlayStop", new[] { new KeyChord("P", Ctrl: true) });
        hints.Update(bindings);
        Assert.Equal("再生・停止（Ctrl+P）", ToolTip.GetTip(button));
    });

    [Fact]
    public void 画面から外すと変更を受けない_戻すと作り直す() => WithSource(OsKind.Windows, (hints, bindings) =>
    {
        var button = new Button();
        ShortcutHint.SetCommands(button, "Sequencer.Rewind");
        ShortcutHint.SetText(button, "先頭へ");
        var holder = new ContentControl { Content = button };
        using var window = new TestWindow(holder);
        holder.Content = null;
        TestWindow.Flush();
        bindings.SetKeys("Sequencer.Rewind", new[] { new KeyChord("R", Ctrl: true) });
        hints.Update(bindings);
        Assert.Equal("先頭へ（Home）", ToolTip.GetTip(button));

        holder.Content = button;
        TestWindow.Flush();
        Assert.Equal("先頭へ（Ctrl+R）", ToolTip.GetTip(button));
    });

    [Fact]
    public void Macではキーの表記を記号にする() => WithSource(OsKind.MacOS, (_, _) =>
    {
        var button = new Button();
        ShortcutHint.SetCommands(button, "File.SaveAs");
        ShortcutHint.SetText(button, "名前を付けて保存");
        Assert.Equal("名前を付けて保存（⌘⇧S）", ToolTip.GetTip(button));
        Assert.Equal("ファイルを追加（⌘O）", ShortcutHint.ToolTipText("ファイルを追加", "File.Open"));
    });

    [Fact]
    public void コマンドを書かなければツールチップは変えない() => WithSource(OsKind.Windows, (_, _) =>
    {
        var button = new Button();
        ToolTip.SetTip(button, "元のまま");
        ShortcutHint.SetText(button, "説明だけ");
        Assert.Equal("元のまま", ToolTip.GetTip(button));
    });

    [Fact]
    public void メニューのキーを今の割り当てにする_メニュー以外とキーなしは何もしない() => WithSource(OsKind.Windows, (hints, bindings) =>
    {
        var item = new MenuItem();
        ShortcutHint.SetGesture(item, "Sequencer.Copy");
        Assert.Equal(new KeyGesture(Key.C, KeyModifiers.Control), item.InputGesture);
        Assert.Equal("Sequencer.Copy", ShortcutHint.GetGesture(item));

        // 「,」区切りは最初にキーのあるコマンドを使う
        var redo = new MenuItem();
        ShortcutHint.SetGesture(redo, "App.KeyAssign, Edit.Redo");
        Assert.Equal(new KeyGesture(Key.Y, KeyModifiers.Control), redo.InputGesture);

        var none = new MenuItem { InputGesture = new KeyGesture(Key.A) };
        ShortcutHint.SetGesture(none, "App.KeyAssign");
        Assert.Null(none.InputGesture);

        var button = new Button();
        ShortcutHint.SetGesture(button, "Sequencer.Copy");
        Assert.Null(ToolTip.GetTip(button));

        using var window = new TestWindow(new StackPanel { Children = { item } });
        bindings.SetKeys("Sequencer.Copy", new[] { new KeyChord("F5") });
        hints.Update(bindings);
        Assert.Equal(new KeyGesture(Key.F5), item.InputGesture);
    });

    [Fact]
    public void メニューのキー_割り当て未設定やIDが空ならnull() => Ui.Run(() =>
    {
        ShortcutHints old = ShortcutHint.Source;
        try
        {
            ShortcutHint.Source = new ShortcutHints();
            Assert.Null(ShortcutHint.GestureOf("Sequencer.Copy"));
            ShortcutHint.Source.Update(NewBindings());
            Assert.Null(ShortcutHint.GestureOf(null));
            Assert.Null(ShortcutHint.GestureOf(" "));
            Assert.Null(ShortcutHint.GestureOf("Nothing"));
        }
        finally
        {
            ShortcutHint.Source = old;
        }
    });

    // ───────────── KeyMapping.ToKeyGesture（条件網羅：Ctrl × OS、Shift、Alt、キー名） ─────────────

    [Theory]
    [InlineData("S", true, false, false, OsKind.Windows, Key.S, KeyModifiers.Control)]
    [InlineData("S", true, false, false, OsKind.MacOS, Key.S, KeyModifiers.Meta)]
    [InlineData("Z", true, true, false, OsKind.MacOS, Key.Z, KeyModifiers.Meta | KeyModifiers.Shift)]
    [InlineData("F4", false, false, true, OsKind.Windows, Key.F4, KeyModifiers.Alt)]
    [InlineData("Prior", false, false, false, OsKind.Windows, Key.PageUp, KeyModifiers.None)]
    [InlineData("OemComma", true, false, false, OsKind.Windows, Key.OemComma, KeyModifiers.Control)]
    public void キーの組み合わせをメニューのキーにする(string key, bool ctrl, bool shift, bool alt, OsKind os, Key expectedKey, KeyModifiers expectedModifiers)
    {
        Assert.Equal(new KeyGesture(expectedKey, expectedModifiers), KeyMapping.ToKeyGesture(new KeyChord(key, ctrl, shift, alt), os));
    }

    [Theory]
    [InlineData("NoSuchKey")]
    [InlineData("5")]
    public void Avaloniaにないキー名や数字だけはnull(string key)
    {
        Assert.Null(KeyMapping.ToKeyGesture(new KeyChord(key), OsKind.Windows));
    }

    [Fact]
    public void キーの組み合わせがnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => KeyMapping.ToKeyGesture(null!, OsKind.Windows));
    }
}
