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

    // 「再起動して更新」は、この小窓を先に閉じてから、メイン画面を普通に閉じる流れ（保存の確認・保存）に入る
    private void OnApply(object sender, RoutedEventArgs e) => DialogResult = true;
}
