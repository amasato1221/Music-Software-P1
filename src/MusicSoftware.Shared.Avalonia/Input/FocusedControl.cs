using Avalonia.Controls;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Shared.Avalonia.Input;

/// <summary>フォーカスのある部品の種類を決める（Tab で選んだ部品のキーを先に渡すため、Issue #185）。</summary>
public static class FocusedControl
{
    /// <summary>
    /// 部品の種類。一覧の行・コンボボックスの項目は、持ち主の一覧・コンボボックスとして扱う。
    /// トグルボタン・チェックボックス・ラジオボタンはボタンの仲間。
    /// </summary>
    public static FocusedControlKind KindOf(object? element) => element switch
    {
        ComboBoxItem or ComboBox => FocusedControlKind.ComboBox,
        ListBoxItem or ListBox => FocusedControlKind.List,
        Slider => FocusedControlKind.Slider,
        Button => FocusedControlKind.Button,
        _ => FocusedControlKind.None,
    };
}
