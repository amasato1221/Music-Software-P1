using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Slicing;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Avalonia;

/// <summary>
/// 「パート分離」の窓（Avalonia 版）。閉じても分離は続く（ViewModel はプレイヤーが持っている。進み具合はステータスバーに出し、終わったら知らせる）。
/// </summary>
public partial class StemSeparationWindow : Window
{
    private readonly StemSeparationViewModel? _viewModel;
    private readonly Func<string?> _selectedTrackPath = () => null;

    /// <summary>XAML の読み込み用（画面の部品だけを作る）。</summary>
    public StemSeparationWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    /// <param name="viewModel">パート分離の ViewModel</param>
    /// <param name="selectedTrackPath">プレイヤーで選んでいる曲（無ければ再生中の曲）のパスを返す処理</param>
    public StemSeparationWindow(StemSeparationViewModel viewModel, Func<string?> selectedTrackPath)
        : this()
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _selectedTrackPath = selectedTrackPath ?? throw new ArgumentNullException(nameof(selectedTrackPath));
        DataContext = viewModel;
        UpdateIdle();
        viewModel.PropertyChanged += OnViewModelChanged;
        viewModel.IsWindowOpen = true;
        viewModel.RefreshResults();   // ほかの窓やファイル操作で増減していることがあるので、開くたびに探し直す
        Closed += (_, _) =>
        {
            viewModel.PropertyChanged -= OnViewModelChanged;
            viewModel.IsWindowOpen = false;
        };
    }

    /// <summary>入力できる状態か（処理中は曲の切り替えを止める）</summary>
    public bool IsIdle => _viewModel?.IsBusy != true;

    /// <summary>開いている「トラックに変換」の窓（テスト用）</summary>
    internal StemToTracksWindow? ConversionWindow { get; private set; }

    /// <summary>プレイヤーで選んでいる曲を分離する曲にする。</summary>
    internal void UseSelectedTrack() => _viewModel?.SetSource(_selectedTrackPath());

    /// <summary>
    /// 「トラックに変換」の窓を、閉じるまで操作できない形で開く。変換を作れないとき（パートがない等）は開かない。
    /// 閉じたら変換の部品を片付ける。
    /// </summary>
    internal async Task ConvertToTracksAsync()
    {
        using StemToTracksViewModel? conversion = _viewModel?.CreateTrackConversion();
        if (conversion is null)
        {
            return;
        }

        ConversionWindow = new StemToTracksWindow(conversion);
        try
        {
            await ConversionWindow.ShowDialog(this);
        }
        finally
        {
            ConversionWindow = null;
        }
    }

    /// <summary>開いている「音の切り出し」の窓（テスト用）</summary>
    internal SampleSlicerWindow? SlicerWindow { get; private set; }

    /// <summary>
    /// 「音の切り出し」の窓を、閉じるまで操作できない形で開く。切り出せないとき（パートがない等）は開かない。
    /// 閉じたら切り出しの部品を片付ける（試聴も止まる）。
    /// </summary>
    internal async Task SliceSamplesAsync()
    {
        using SampleSlicerViewModel? slicer = _viewModel?.CreateSampleSlicer();
        if (slicer is null)
        {
            return;
        }

        SlicerWindow = new SampleSlicerWindow(slicer);
        try
        {
            await SlicerWindow.ShowDialog(this);
        }
        finally
        {
            SlicerWindow = null;
        }
    }

    /// <summary>一覧で選んだ分離済みの曲を開く（ダブルクリック）。選んでいない・処理中なら何もしない。</summary>
    internal void OpenSelectedResult()
    {
        if (_viewModel?.OpenSelectedResultCommand.CanExecute(null) == true)
        {
            _viewModel.OpenSelectedResultCommand.Execute(null);
        }
    }

    private void OnResultDoubleTapped(object? sender, TappedEventArgs e) => OpenSelectedResult();

    private void OnSliceSamples(object? sender, RoutedEventArgs e) => _ = SliceSamplesAsync();

    private void OnUseSelectedTrack(object? sender, RoutedEventArgs e) => UseSelectedTrack();

    private void OnConvertToTracks(object? sender, RoutedEventArgs e) => _ = ConvertToTracksAsync();

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StemSeparationViewModel.IsBusy))
        {
            UpdateIdle();
        }
    }

    private void UpdateIdle() => UseSelectedButton.IsEnabled = IsIdle;
}
