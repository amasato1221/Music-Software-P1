using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Shared.Wpf.Input;

/// <summary>フォーカスのある部品の種類を決める（Tab で選んだ部品のキーを先に渡すため、Issue #185）。</summary>
public static class FocusedControl
{
    /// <summary>
    /// 部品の種類。一覧の行・コンボボックスの項目は、持ち主の一覧・コンボボックスとして扱う。
    /// 文字を入れるコンボボックスは文字入力欄と同じく別に扱うので <see cref="FocusedControlKind.None"/>。
    /// </summary>
    public static FocusedControlKind KindOf(object? element) => element switch
    {
        ComboBoxItem item => ItemsControl.ItemsControlFromItemContainer(item) is ComboBox { IsEditable: false } ? FocusedControlKind.ComboBox : FocusedControlKind.None,
        ComboBox { IsEditable: false } => FocusedControlKind.ComboBox,
        ListBoxItem or ListBox => FocusedControlKind.List,
        Slider => FocusedControlKind.Slider,
        ButtonBase => FocusedControlKind.Button,
        _ => FocusedControlKind.None,
    };
}
