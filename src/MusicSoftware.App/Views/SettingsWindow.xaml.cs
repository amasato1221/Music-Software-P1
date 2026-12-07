using System.Windows;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>設定画面。</summary>
public partial class SettingsWindow : Window
{
    /// <summary>作成する。</summary>
    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
