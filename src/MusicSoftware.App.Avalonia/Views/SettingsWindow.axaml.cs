using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>設定画面。OK で true を返す。</summary>
public partial class SettingsWindow : DialogWindow
{
    /// <summary>デザイナー用。</summary>
    public SettingsWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    public SettingsWindow(SettingsViewModel viewModel)
        : this()
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }
}
