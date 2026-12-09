using System.ComponentModel;
using Avalonia.Controls;
using MusicSoftware.Player.Download;

namespace MusicSoftware.Player.Avalonia;

/// <summary>
/// 「URLから取り込み」の窓（Avalonia 版）。閉じても取り込みは続く（ViewModel はプレイヤーが持っている）。
/// </summary>
public partial class YouTubeImportWindow : Window
{
    private readonly YouTubeImportViewModel? _viewModel;

    /// <summary>XAML の読み込み用（画面の部品だけを作る）。</summary>
    public YouTubeImportWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    public YouTubeImportWindow(YouTubeImportViewModel viewModel)
        : this()
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        UpdateIdle();
        viewModel.PropertyChanged += OnViewModelChanged;
        Opened += (_, _) =>
        {
            // 前回のリンクが残っていても、そのまま貼り付ければ上書きされるよう全選択しておく
            UrlBox.Focus();
            UrlBox.SelectAll();
        };
        Closed += (_, _) => viewModel.PropertyChanged -= OnViewModelChanged;
    }

    /// <summary>入力できる状態か（処理中は入力欄を止める）</summary>
    public bool IsIdle => _viewModel?.IsBusy != true;

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(YouTubeImportViewModel.IsBusy))
        {
            UpdateIdle();
        }
    }

    private void UpdateIdle()
    {
        UrlBox.IsEnabled = IsIdle;
        FormatBox.IsEnabled = IsIdle;
    }
}
