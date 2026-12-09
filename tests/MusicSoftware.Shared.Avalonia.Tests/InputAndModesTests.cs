using Avalonia.Controls;
using Avalonia.Input;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Shared.Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>キーの読み替えと「準備中」画面のテスト。</summary>
public class InputAndModesTests
{
    [Theory]
    [InlineData(Key.OemSemicolon, "Oem1")]
    [InlineData(Key.OemPipe, "Oem5")]
    [InlineData(Key.OemCloseBrackets, "Oem6")]
    [InlineData(Key.OemQuotes, "Oem7")]
    [InlineData(Key.OemBackslash, "Oem102")]
    [InlineData(Key.PageUp, "Prior")]
    [InlineData(Key.PageDown, "Next")]
    [InlineData(Key.CapsLock, "Capital")]
    [InlineData(Key.Space, "Space")]
    [InlineData(Key.A, "A")]
    [InlineData(Key.OemComma, "OemComma")]
    [InlineData(Key.Oem4, "Oem4")]
    public void キーの名前はWPFと同じにする(Key key, string expected) =>
        Assert.Equal(expected, KeyMapping.KeyName(key));

    // 複数条件網羅：OS（Mac か）× ⌘（Meta）× Ctrl の 8 通り
    [Theory]
    [InlineData(OsKind.MacOS, true, true, true)]
    [InlineData(OsKind.MacOS, true, false, true)]
    [InlineData(OsKind.MacOS, false, true, false)]
    [InlineData(OsKind.MacOS, false, false, false)]
    [InlineData(OsKind.Windows, true, true, true)]
    [InlineData(OsKind.Windows, true, false, false)]
    [InlineData(OsKind.Windows, false, true, true)]
    [InlineData(OsKind.Windows, false, false, false)]
    public void MacではコマンドキーをCtrlとして扱う(OsKind os, bool meta, bool control, bool expected)
    {
        KeyModifiers modifiers = (meta ? KeyModifiers.Meta : 0) | (control ? KeyModifiers.Control : 0);
        Assert.Equal(expected, KeyMapping.IsCtrl(modifiers, os));
    }

    [Fact]
    public void その他のOSはCtrlを見る() =>
        Assert.True(KeyMapping.IsCtrl(KeyModifiers.Control, OsKind.Other));

    [Fact]
    public void キー入力とキーの組み合わせを作る()
    {
        KeyInput input = KeyMapping.ToKeyInput(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift | KeyModifiers.Alt, true, false, OsKind.MacOS);
        Assert.Equal(new KeyInput("Z", true, false, true, true, true), input);
        KeyInput plain = KeyMapping.ToKeyInput(Key.PageDown, KeyModifiers.None, false, true, OsKind.Windows);
        Assert.Equal(new KeyInput("Next", false, true, false, false, false), plain);
        Assert.Equal(new KeyChord("OemComma", Ctrl: true), KeyMapping.ToKeyChord(Key.OemComma, KeyModifiers.Control, OsKind.Windows));
        Assert.Equal(new KeyChord("Z", Ctrl: true, Shift: true), KeyMapping.ToKeyChord(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift, OsKind.MacOS));
    }

    [Theory]
    [InlineData(null, OsKind.MacOS, "")]
    [InlineData("", OsKind.Windows, "")]
    [InlineData("Ctrl+Shift+Z", OsKind.Windows, "Ctrl+Shift+Z")]
    [InlineData("Ctrl+Shift+Z", OsKind.MacOS, "⌘⇧Z")]
    [InlineData("Alt+F4", OsKind.MacOS, "⌥F4")]
    [InlineData("Space", OsKind.MacOS, "Space")]
    public void メニューの表記をOSに合わせる(string? text, OsKind os, string expected) =>
        Assert.Equal(expected, KeyMapping.GestureText(text, os));

    [Fact]
    public void 離す前の同じキーは繰り返し()
    {
        var tracker = new KeyRepeatTracker();
        Assert.False(tracker.OnDown(Key.A));
        Assert.True(tracker.OnDown(Key.A));
        Assert.False(tracker.OnDown(Key.B));
        tracker.OnUp(Key.A);
        Assert.False(tracker.OnDown(Key.A));
        tracker.Reset();
        Assert.False(tracker.OnDown(Key.B));
    }

    [Fact]
    public void 準備中の画面を作る() => Ui.Run(() =>
    {
        var module = new PlaceholderModeModule("x", "テスト", "準備中の説明", 1);
        var factory = new PlaceholderModeViewFactory(module);
        Assert.Same(module, factory.Module);
        Control view = factory.CreateView();
        Assert.Same(module.ViewModel, view.DataContext);
        using var w = new TestWindow(view);
        w.Render();
    });

    [Fact]
    public void 準備中の画面にnullは渡せない()
    {
        Assert.Throws<ArgumentNullException>(() => new PlaceholderModeViewFactory(null!));
        Assert.Throws<ArgumentNullException>(() => new PlaceholderView(null!));
    }
}
