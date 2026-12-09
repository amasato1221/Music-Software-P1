using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Avalonia;

/// <summary>
/// 分離したパートをシーケンサーのトラックに変える窓（Avalonia 版）。開いたときにテンポを推定する。
/// 閉じるときは処理中の変換を止める。
/// </summary>
public partial class StemToTracksWindow : Window
{
    /// <summary>XAML の読み込み用（画面の部品だけを作る）。</summary>
    public StemToTracksWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    public StemToTracksWindow(StemToTracksViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
        Opened += (_, _) => _ = viewModel.EstimateTempoAsync();
        Closing += (_, _) => viewModel.CancelCommand.Execute(null);
        Closed += (_, _) => viewModel.CloseRequested -= OnCloseRequested;
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
