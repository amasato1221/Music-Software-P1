using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia;

/// <summary>ファイルの探し直し（D-12、Issue #109）。反映なら true、キャンセル・閉じたら false で閉じる。</summary>
public partial class RelinkWindow : Window
{
    /// <summary>プレビュー用（使わない）。</summary>
    public RelinkWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    public RelinkWindow(ClipRelinkViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
