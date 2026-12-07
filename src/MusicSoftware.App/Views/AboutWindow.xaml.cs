using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>バージョン情報。</summary>
public partial class AboutWindow : Window
{
    /// <summary>作成する。</summary>
    public AboutWindow(ShellViewModel shell)
    {
        InitializeComponent();
        DataContext = shell;
    }

    private void OnNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
