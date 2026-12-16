using Avalonia.Interactivity;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>バージョン情報。</summary>
public partial class AboutWindow : DialogWindow
{
    /// <summary>リポジトリの場所</summary>
    internal const string RepositoryUrl = "https://github.com/amasato1221/Music-Software-P1";

    /// <summary>デザイナー用。</summary>
    public AboutWindow()
    {
        InitializeComponent();
        LinkButton.Content = RepositoryUrl;
    }

    /// <summary>作成する。</summary>
    /// <param name="shell">シェル（バージョン・更新の状態）</param>
    public AboutWindow(ShellViewModel shell)
        : this()
    {
        DataContext = shell ?? throw new ArgumentNullException(nameof(shell));
    }

    /// <summary>ライセンス一覧（アプリに埋め込んだ THIRD-PARTY-NOTICES.md）を開く。</summary>
    private void OnOpenLicenses(object? sender, RoutedEventArgs e) =>
        _ = new LicenseWindow(ThirdPartyNotices.ToPage(ThirdPartyNotices.Read(typeof(App).Assembly))).ShowDialog<bool>(this);

    /// <summary>リンクを既定のブラウザで開く（Windows・Mac 共通の Avalonia の機能）。</summary>
    private void OnLinkClick(object? sender, RoutedEventArgs e) => _ = Launcher.LaunchUriAsync(new Uri(RepositoryUrl));
}
