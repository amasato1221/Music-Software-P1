using System.Windows;
using MusicSoftware.Core.Services;

namespace MusicSoftware.App.Views;

/// <summary>お知らせの履歴（W-16。ステータスバーのお知らせを押す、または「ヘルプ → お知らせの履歴」）。</summary>
public partial class StatusHistoryWindow : Window
{
    private readonly StatusHistory _history;

    /// <summary>作成する。</summary>
    /// <param name="history">表示する履歴（開いている間に足されたものも出す）</param>
    public StatusHistoryWindow(StatusHistory history)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
        InitializeComponent();
        Refresh();
        _history.Changed += OnHistoryChanged;
        Closed += (_, _) => _history.Changed -= OnHistoryChanged;
    }

    private void OnHistoryChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        EntryList.ItemsSource = _history.Entries.ToList();
        bool empty = _history.Entries.Count == 0;
        EmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.IsEnabled = !empty;
    }

    private void OnClear(object sender, RoutedEventArgs e) => _history.Clear();

    // ボタンの処理は窓を閉じてから行う（設定の窓を開くなど、別の窓を出す処理があるため）
    private void OnAction(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is StatusHistoryEntry { Notice.Action: { } action })
        {
            Close();
            action.Execute();
        }
    }
}
