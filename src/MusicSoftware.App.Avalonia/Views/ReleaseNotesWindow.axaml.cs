using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>新しいバージョンの更新内容（ステータスバーの「更新内容」）。</summary>
public partial class ReleaseNotesWindow : DialogWindow
{
    /// <summary>デザイナー用。</summary>
    public ReleaseNotesWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    public ReleaseNotesWindow(ShellViewModel shell)
        : this()
    {
        DataContext = shell ?? throw new ArgumentNullException(nameof(shell));
    }
}
