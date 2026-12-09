using System.Windows;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Views;

/// <summary>
/// 分離したパートをシーケンサーのトラックに変える窓。開いたときにテンポを推定する。
/// </summary>
public partial class StemToTracksWindow : Window
{
    private readonly StemToTracksViewModel _viewModel;

    /// <summary>作成する。</summary>
    public StemToTracksWindow(StemToTracksViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
        Loaded += (_, _) => _ = viewModel.EstimateTempoAsync();
        Closing += (_, _) => viewModel.CancelCommand.Execute(null);
        Closed += (_, _) => viewModel.CloseRequested -= OnCloseRequested;
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
