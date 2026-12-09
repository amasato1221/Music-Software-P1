using MusicSoftware.Core.Changelog;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>更新履歴（ヘルプ → 更新履歴）と、更新後の最初の起動で出す「新しいバージョンの変更点」。</summary>
public partial class ChangelogWindow : DialogWindow
{
    /// <summary>デザイナー用。</summary>
    public ChangelogWindow()
        : this("更新履歴", Array.Empty<ChangelogEntry>())
    {
    }

    /// <summary>作成する。</summary>
    /// <param name="title">ウィンドウのタイトル</param>
    /// <param name="entries">表示する版（新しい順）</param>
    public ChangelogWindow(string title, IReadOnlyList<ChangelogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        InitializeComponent();
        Title = title;
        EntryList.ItemsSource = entries;
        EmptyText.IsVisible = entries.Count == 0;
    }
}
