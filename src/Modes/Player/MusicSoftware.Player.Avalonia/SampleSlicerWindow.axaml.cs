using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.Player.Separation.Slicing;

namespace MusicSoftware.Player.Avalonia;

/// <summary>
/// 分離したパートから1音ずつ切り出してサンプラーへ送る窓（Avalonia 版）。開いたときに選んだパートの音を検出する。
/// 閉じるときは試聴と処理中の検出・保存を止める。
/// </summary>
public partial class SampleSlicerWindow : Window
{
    /// <summary>XAML の読み込み用（画面の部品だけを作る）。</summary>
    public SampleSlicerWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    public SampleSlicerWindow(SampleSlicerViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
        Opened += (_, _) => _ = viewModel.DetectAsync();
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

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void OnCandidateDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as SampleSlicerViewModel)?.Preview();
}
