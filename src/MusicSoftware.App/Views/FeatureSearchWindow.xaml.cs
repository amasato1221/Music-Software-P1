using System.Windows;
using System.Windows.Input;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>
/// 機能を探す（W-19、Issue #191）。「ヘルプ → 機能を探す…」・Ctrl+Shift+P で開く。
/// 名前の一部で絞り込み、↑↓で選んで Enter（またはダブルクリック）で、閉じてから実行する・場所を示す。
/// </summary>
public partial class FeatureSearchWindow : Window
{
    private readonly ShellViewModel _shell;
    private readonly FeatureSearchViewModel _viewModel;

    /// <summary>作成する。</summary>
    public FeatureSearchWindow(ShellViewModel shell)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _viewModel = shell.CreateFeatureSearch();
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += (_, _) => QueryBox.Focus();
    }

    // 入力欄にいたまま ↑↓ で選び、Enter で実行する
    private void OnQueryKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _viewModel.MoveSelection(+1);
                ResultList.ScrollIntoView(ResultList.SelectedItem);
                e.Handled = true;
                break;
            case Key.Up:
                _viewModel.MoveSelection(-1);
                ResultList.ScrollIntoView(ResultList.SelectedItem);
                e.Handled = true;
                break;
        }
    }

    private void OnRun(object sender, RoutedEventArgs e) => RunSelected();

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e) => RunSelected();

    // 閉じてから実行する（別の窓を開く機能や、場所を囲む表示があるため）
    private void RunSelected()
    {
        if (_viewModel.SelectedRow is not { } row)
        {
            return;
        }

        Close();
        Dispatcher.BeginInvoke(() =>
        {
            if (!_shell.RunFeature(row.Entry))
            {
                _shell.Report($"「{row.Name}」は今の画面では使えませんでした");
            }
        });
    }
}
