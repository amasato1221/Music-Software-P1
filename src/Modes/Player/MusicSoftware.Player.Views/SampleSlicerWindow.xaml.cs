using System.Windows;
using System.Windows.Input;
using MusicSoftware.Player.Separation.Slicing;

namespace MusicSoftware.Player.Views;

/// <summary>
/// 分離したパートから1音ずつ切り出してサンプラーへ送る窓。開いたときに選んだパートの音を検出する。
/// 閉じるときは試聴と処理中の検出・保存を止める。
/// </summary>
public partial class SampleSlicerWindow : Window
{
    /// <summary>作成する。</summary>
    public SampleSlicerWindow(SampleSlicerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
        Loaded += (_, _) => _ = viewModel.DetectAsync();
        Closing += (_, _) =>
        {
            viewModel.StopPreview();
            if (viewModel.CancelCommand.CanExecute(null))
            {
                viewModel.CancelCommand.Execute(null);
            }
        };
        Closed += (_, _) => viewModel.CloseRequested -= OnCloseRequested;
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnCandidateDoubleClick(object sender, MouseButtonEventArgs e) => ((SampleSlicerViewModel)DataContext).Preview();
}
