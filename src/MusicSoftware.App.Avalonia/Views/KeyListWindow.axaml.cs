using Avalonia.Interactivity;
using Avalonia.Threading;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>
/// キーの一覧（W-18、Issue #182）。「ヘルプ → キーの一覧」から開く、今のキー割り当ての読むだけの一覧。
/// Mac ではキーを ⌘⇧⌥ の表記にする。
/// </summary>
public partial class KeyListWindow : DialogWindow
{
    private readonly ShellViewModel? _shell;
    private readonly OsKind _os;

    /// <summary>デザイナー用。</summary>
    public KeyListWindow()
        : this(null, OsInfo.Current)
    {
    }

    /// <summary>作成する。</summary>
    /// <param name="shell">シェル（null はデザイナー）</param>
    /// <param name="os">キーの表記を合わせる OS</param>
    internal KeyListWindow(ShellViewModel? shell, OsKind os)
    {
        _shell = shell;
        _os = os;
        InitializeComponent();
        ScopeText.Text = $"表示中：{shell?.SelectedMode?.DisplayName ?? "アプリ全体"}";
        Refresh();
    }

    /// <summary>表示中の行（テスト用）</summary>
    internal IReadOnlyList<ShortcutKeyRow> Shown => (IReadOnlyList<ShortcutKeyRow>?)RowList.ItemsSource ?? Array.Empty<ShortcutKeyRow>();

    /// <summary>すべてのモードを出すかを切り替えて作り直す（テスト用）。</summary>
    internal void SetAllModes(bool all)
    {
        AllModesCheck.IsChecked = all;
        Refresh();
    }

    private void Refresh()
    {
        if (_shell is null)
        {
            return;
        }

        bool all = AllModesCheck.IsChecked == true;
        RowList.ItemsSource = _shell.BuildKeyList(all)
            .Select(r => r with { KeyText = KeyMapping.GestureText(r.KeyText, _os) })
            .ToList();
        IReadOnlyList<string> notes = _shell.BuildReservedKeyNotes(all);
        ReservedText.Text = notes.Count == 0
            ? string.Empty
            : "変えられないキー\n" + string.Join("\n", notes.Select(n => KeyMapping.GestureText(n, _os)));
    }

    private void OnAllModesClick(object? sender, RoutedEventArgs e) => Refresh();

    // 閉じてからキー割り当てを開く（窓を重ねないため）
    private void OnKeyAssign(object? sender, RoutedEventArgs e)
    {
        Close(false);
        if (_shell is { } shell)
        {
            Dispatcher.UIThread.Post(() => shell.OpenKeyAssignCommand.Execute(null));
        }
    }
}
