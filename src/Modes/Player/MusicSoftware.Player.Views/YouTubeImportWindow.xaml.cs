using System.ComponentModel;
using System.Windows;
using MusicSoftware.Player.Download;

namespace MusicSoftware.Player.Views;

/// <summary>
/// 「URLから取り込み」の窓。閉じても取り込みは続く（ViewModel はプレイヤーが持っている）。
/// </summary>
public partial class YouTubeImportWindow : Window
{
    /// <summary>入力できる状態か（処理中は入力欄を止める）</summary>
    public static readonly DependencyProperty IsIdleProperty =
        DependencyProperty.Register(nameof(IsIdle), typeof(bool), typeof(YouTubeImportWindow), new PropertyMetadata(true));

    private readonly YouTubeImportViewModel _viewModel;

    /// <summary>作成する。</summary>
    public YouTubeImportWindow(YouTubeImportViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        IsIdle = !viewModel.IsBusy;
        viewModel.PropertyChanged += OnViewModelChanged;
        Loaded += (_, _) =>
        {
            // 前回のリンクが残っていても、そのまま貼り付ければ上書きされるよう全選択しておく
            UrlBox.Focus();
            UrlBox.SelectAll();
        };
        Closed += (_, _) => viewModel.PropertyChanged -= OnViewModelChanged;
    }

    /// <summary>入力できる状態か</summary>
    public bool IsIdle
    {
        get => (bool)GetValue(IsIdleProperty);
        set => SetValue(IsIdleProperty, value);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(YouTubeImportViewModel.IsBusy))
        {
            IsIdle = !_viewModel.IsBusy;
        }
    }
}
