using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>
/// 機能を探す（W-19、Issue #191、Mac 版）。「ヘルプ → 機能を探す…」・⌘⇧P で開く。
/// 名前の一部で絞り込み、↑↓で選んで Enter（またはダブルクリック）で、閉じてから実行する・場所を示す。キーは Mac の表記で出す。
/// </summary>
public partial class FeatureSearchWindow : DialogWindow
{
    private readonly ShellViewModel? _shell;
    private readonly FeatureSearchViewModel? _viewModel;

    /// <summary>デザイナー用。</summary>
    public FeatureSearchWindow()
        : this(null, OsInfo.Current)
    {
    }

    /// <summary>作成する。</summary>
    /// <param name="shell">シェル（null はデザイナー）</param>
    /// <param name="os">キーの表記を合わせる OS</param>
    internal FeatureSearchWindow(ShellViewModel? shell, OsKind os)
    {
        _shell = shell;
        _viewModel = shell is null
            ? null
            : new FeatureSearchViewModel(shell.FeatureEntries, shell.CurrentModeId, shell.ShortcutCatalog.ScopeName, id => KeyMapping.GestureText(shell.KeyTextOf(id), os));
        InitializeComponent();
        DataContext = _viewModel;
        QueryBox.AddHandler(KeyDownEvent, OnQueryKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) => QueryBox.Focus();
    }

    /// <summary>中身（テスト用）</summary>
    internal FeatureSearchViewModel? ViewModel => _viewModel;

    /// <summary>入力欄のキー（↑↓で選ぶ）を処理する（テスト用に分けた）。処理したら true。</summary>
    internal bool HandleQueryKey(Key key)
    {
        if (_viewModel is null)
        {
            return false;
        }

        switch (key)
        {
            case Key.Down:
                _viewModel.MoveSelection(+1);
                break;
            case Key.Up:
                _viewModel.MoveSelection(-1);
                break;
            default:
                return false;
        }

        if (ResultList.SelectedItem is { } item)
        {
            ResultList.ScrollIntoView(item);
        }

        return true;
    }

    /// <summary>選んでいる機能を、閉じてから実行する・場所を示す（テスト用に分けた）。</summary>
    internal void RunSelected()
    {
        if (_shell is not { } shell || _viewModel?.SelectedRow is not { } row)
        {
            return;
        }

        Close(true);
        Dispatcher.UIThread.Post(() =>
        {
            if (!shell.RunFeature(row.Entry))
            {
                shell.Report($"「{row.Name}」は今の画面では使えませんでした");
            }
        });
    }

    private void OnQueryKeyDown(object? sender, KeyEventArgs e) => e.Handled |= HandleQueryKey(e.Key);

    private void OnRun(object? sender, RoutedEventArgs e) => RunSelected();

    private void OnListDoubleTapped(object? sender, TappedEventArgs e) => RunSelected();
}
