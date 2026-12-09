using Avalonia.Interactivity;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>バージョン情報。</summary>
public partial class AboutWindow : DialogWindow
{
    /// <summary>リポジトリの場所</summary>
    internal const string RepositoryUrl = "https://github.com/amasato1221/Music-Software-P1";

    /// <summary>使用しているライブラリ（Avalonia 版）</summary>
    internal const string Libraries =
        "Avalonia（MIT License）／ Dock（MIT License）／ NAudio（MIT License）／ PortAudio（MIT License）／ Velopack（MIT License）／ Sentry（MIT License）／ .NET（MIT License）";

    /// <summary>デザイナー用。</summary>
    public AboutWindow()
    {
        InitializeComponent();
        LinkButton.Content = RepositoryUrl;
        LibrariesText.Text = Libraries;
    }

    /// <summary>作成する。</summary>
    /// <param name="shell">シェル（バージョン・更新の状態）</param>
    public AboutWindow(ShellViewModel shell)
        : this()
    {
        DataContext = shell ?? throw new ArgumentNullException(nameof(shell));
    }

    /// <summary>リンクを既定のブラウザで開く（Windows・Mac 共通の Avalonia の機能）。</summary>
    private void OnLinkClick(object? sender, RoutedEventArgs e) => _ = Launcher.LaunchUriAsync(new Uri(RepositoryUrl));
}
