using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using MusicSoftware.Core.Help;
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

    /// <summary>ライセンス一覧（アプリに埋め込んだ THIRD-PARTY-NOTICES.md）を開く。</summary>
    private void OnOpenLicenses(object sender, RoutedEventArgs e)
    {
        UserGuidePage page = ThirdPartyNotices.ToPage(ThirdPartyNotices.Read(typeof(App).Assembly));
        new LicenseWindow(page) { Owner = this }.ShowDialog();
    }

    private void OnNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
