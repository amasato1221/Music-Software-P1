using System.Windows;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>
/// キーの一覧（W-18、Issue #182）。「ヘルプ → キーの一覧」から開く、今のキー割り当ての読むだけの一覧。
/// 表示中のモードとアプリ全体の操作を出し、「すべてのモードを表示」でほかのモードの分も出す。
/// </summary>
public partial class KeyListWindow : Window
{
    private readonly ShellViewModel _shell;

    /// <summary>作成する。</summary>
    public KeyListWindow(ShellViewModel shell)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        InitializeComponent();
        string modeName = _shell.SelectedMode?.DisplayName ?? "アプリ全体";
        ScopeText.Text = $"表示中：{modeName}";
        Refresh();
    }

    private void Refresh()
    {
        bool all = AllModesCheck.IsChecked == true;
        RowList.ItemsSource = _shell.BuildKeyList(all);
        IReadOnlyList<string> notes = _shell.BuildReservedKeyNotes(all);
        ReservedText.Text = notes.Count == 0 ? string.Empty : "変えられないキー\n" + string.Join("\n", notes);
    }

    private void OnAllModesClick(object sender, RoutedEventArgs e) => Refresh();

    // 閉じてからキー割り当てを開く（窓を重ねないため）
    private void OnKeyAssign(object sender, RoutedEventArgs e)
    {
        Close();
        Dispatcher.BeginInvoke(() => _shell.OpenKeyAssignCommand.Execute(null));
    }
}
