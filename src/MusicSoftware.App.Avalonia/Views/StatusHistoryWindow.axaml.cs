using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Core.Services;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>お知らせの履歴（W-16。ステータスバーのお知らせを押す、または「ヘルプ → お知らせの履歴」）。</summary>
public partial class StatusHistoryWindow : DialogWindow
{
    private readonly StatusHistory _history;

    /// <summary>デザイナー用。</summary>
    public StatusHistoryWindow()
        : this(new StatusHistory())
    {
    }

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

    /// <summary>表示中の行（テスト用）</summary>
    internal IReadOnlyList<StatusHistoryEntry> Shown => (IReadOnlyList<StatusHistoryEntry>?)EntryList.ItemsSource ?? Array.Empty<StatusHistoryEntry>();

    private void OnHistoryChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        EntryList.ItemsSource = _history.Entries.ToList();
        bool empty = _history.Entries.Count == 0;
        EmptyText.IsVisible = empty;
        ClearButton.IsEnabled = !empty;
    }

    private void OnClear(object? sender, RoutedEventArgs e) => _history.Clear();

    // ボタンの処理は窓を閉じてから行う（設定の窓を開くなど、別の窓を出す処理があるため）
    private void OnAction(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is StatusHistoryEntry { Notice.Action: { } action })
        {
            Close(false);
            action.Execute();
        }
    }
}
