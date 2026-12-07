using System.Windows;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>新しいバージョンの更新内容。</summary>
public partial class ReleaseNotesWindow : Window
{
    /// <summary>作成する。</summary>
    public ReleaseNotesWindow(ShellViewModel shell)
    {
        InitializeComponent();
        DataContext = shell;
    }
}
