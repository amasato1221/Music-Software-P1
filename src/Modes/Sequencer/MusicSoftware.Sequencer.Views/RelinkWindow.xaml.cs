using System.Windows;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views;

/// <summary>ファイルの探し直し（D-12、Issue #109）。反映なら DialogResult が true。</summary>
public partial class RelinkWindow : Window
{
    /// <summary>作成する。</summary>
    public RelinkWindow(ClipRelinkViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
