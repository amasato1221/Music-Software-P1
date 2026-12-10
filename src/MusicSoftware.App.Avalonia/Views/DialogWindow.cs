using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>
/// ダイアログの共通部分（WPF の DialogResult に当たる結果を返す）。「キャンセル」「閉じる」（IsCancel なので Esc でも押される）は false で閉じる。
/// </summary>
public class DialogWindow : Window
{
    /// <summary>作成する。</summary>
    public DialogWindow()
    {
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
    }

    /// <summary>OK：true で閉じる。</summary>
    protected void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    /// <summary>キャンセル・閉じる：false で閉じる。</summary>
    protected void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
