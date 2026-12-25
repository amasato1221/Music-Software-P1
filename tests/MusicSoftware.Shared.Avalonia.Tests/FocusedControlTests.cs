using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>フォーカスのある部品の種類（Issue #185）のテスト。</summary>
public class FocusedControlTests
{
    [Fact]
    public void 部品の種類を決める() => Ui.Run(() =>
    {
        Assert.Equal(FocusedControlKind.ComboBox, FocusedControl.KindOf(new ComboBox()));
        Assert.Equal(FocusedControlKind.ComboBox, FocusedControl.KindOf(new ComboBoxItem()));   // 一覧の行より先に調べる
        Assert.Equal(FocusedControlKind.List, FocusedControl.KindOf(new ListBox()));
        Assert.Equal(FocusedControlKind.List, FocusedControl.KindOf(new ListBoxItem()));
        Assert.Equal(FocusedControlKind.Slider, FocusedControl.KindOf(new Slider()));
        Assert.Equal(FocusedControlKind.Button, FocusedControl.KindOf(new Button()));
        Assert.Equal(FocusedControlKind.Button, FocusedControl.KindOf(new ToggleButton()));
        Assert.Equal(FocusedControlKind.Button, FocusedControl.KindOf(new CheckBox()));
        Assert.Equal(FocusedControlKind.None, FocusedControl.KindOf(new TextBox()));
        Assert.Equal(FocusedControlKind.None, FocusedControl.KindOf(null));
    });
}
