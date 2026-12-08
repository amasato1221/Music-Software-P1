using System.Windows;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views;

/// <summary>書き出しダイアログ（D-08）。</summary>
public partial class ExportWindow : Window
{
    /// <summary>作成する。</summary>
    public ExportWindow(ExportDialogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
