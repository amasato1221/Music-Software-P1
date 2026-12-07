using System.Windows;
using MusicSoftware.Core.Changelog;

namespace MusicSoftware.App.Views;

/// <summary>更新履歴（全バージョン、または更新後に見せるこの版の変更点）。</summary>
public partial class ChangelogWindow : Window
{
    /// <summary>作成する。</summary>
    /// <param name="title">ウィンドウのタイトル</param>
    /// <param name="entries">表示する版（新しい順）</param>
    public ChangelogWindow(string title, IReadOnlyList<ChangelogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        InitializeComponent();
        Title = title;
        EntryList.ItemsSource = entries;
        EmptyText.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
