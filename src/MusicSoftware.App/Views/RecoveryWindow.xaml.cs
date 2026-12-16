using System.Windows;
using MusicSoftware.Core.Recovery;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>起動時の「前回の作業の復元」画面。閉じたあとに <see cref="Choice"/> を見る。</summary>
public partial class RecoveryWindow : Window
{
    /// <summary>作成する。</summary>
    public RecoveryWindow(RecoveryViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    /// <summary>選んだもの（× や Esc で閉じたら「今は開かない」）</summary>
    public RecoveryChoice Choice { get; private set; } = RecoveryChoice.Later;

    private void OnRestore(object sender, RoutedEventArgs e)
    {
        Choice = RecoveryChoice.Restore;
        DialogResult = true;
    }

    private void OnDiscard(object sender, RoutedEventArgs e)
    {
        // 消すと元に戻せないので、もう一度確かめる
        MessageBoxResult answer = MessageBox.Show(
            this,
            "前回の作業のコピーを削除します。元に戻せません。よろしいですか？",
            Title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        Choice = RecoveryChoice.Discard;
        DialogResult = true;
    }
}
