using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>キー割り当て画面（詳細設計書 2.8）。</summary>
public partial class KeyAssignWindow : Window
{
    private readonly ShortcutSettingsViewModel _viewModel;

    /// <summary>作成する。</summary>
    public KeyAssignWindow(ShortcutSettingsViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;

        // 「キーを登録」の後に押したキーは、ボタンや入力欄より先に受け取る
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _viewModel.Close();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_viewModel.IsCapturingKey)
        {
            return;
        }

        Key key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        ModifierKeys modifiers = Keyboard.Modifiers;
        var chord = new KeyChord(
            key.ToString(),
            modifiers.HasFlag(ModifierKeys.Control),
            modifiers.HasFlag(ModifierKeys.Shift),
            modifiers.HasFlag(ModifierKeys.Alt));
        e.Handled = _viewModel.SubmitKey(chord);
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
