using System.ComponentModel;
using System.Windows;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Slicing;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Views;

/// <summary>
/// 「パート分離」の窓。閉じても分離は続く（ViewModel はプレイヤーが持っている。進み具合はステータスバーに出し、終わったら知らせる）。
/// </summary>
public partial class StemSeparationWindow : Window
{
    /// <summary>入力できる状態か（処理中は曲の切り替えを止める）</summary>
    public static readonly DependencyProperty IsIdleProperty =
        DependencyProperty.Register(nameof(IsIdle), typeof(bool), typeof(StemSeparationWindow), new PropertyMetadata(true));

    private readonly StemSeparationViewModel _viewModel;
    private readonly Func<string?> _selectedTrackPath;

    /// <summary>作成する。</summary>
    /// <param name="viewModel">パート分離の ViewModel</param>
    /// <param name="selectedTrackPath">プレイヤーで選んでいる曲（無ければ再生中の曲）のパスを返す処理</param>
    public StemSeparationWindow(StemSeparationViewModel viewModel, Func<string?> selectedTrackPath)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _selectedTrackPath = selectedTrackPath ?? throw new ArgumentNullException(nameof(selectedTrackPath));
        InitializeComponent();
        DataContext = viewModel;
        IsIdle = !viewModel.IsBusy;
        viewModel.PropertyChanged += OnViewModelChanged;
        viewModel.IsWindowOpen = true;
        viewModel.RefreshResults();   // ほかの窓やエクスプローラーで増減していることがあるので、開くたびに探し直す
        Closed += (_, _) =>
        {
            viewModel.PropertyChanged -= OnViewModelChanged;
            viewModel.IsWindowOpen = false;
        };
    }

    /// <summary>入力できる状態か</summary>
    public bool IsIdle
    {
        get => (bool)GetValue(IsIdleProperty);
        set => SetValue(IsIdleProperty, value);
    }

    private void OnResultDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_viewModel.OpenSelectedResultCommand.CanExecute(null))
        {
            _viewModel.OpenSelectedResultCommand.Execute(null);
        }
    }

    private void OnUseSelectedTrack(object sender, RoutedEventArgs e) => _viewModel.SetSource(_selectedTrackPath());

    private void OnConvertToTracks(object sender, RoutedEventArgs e)
    {
        using StemToTracksViewModel? conversion = _viewModel.CreateTrackConversion();
        if (conversion is null)
        {
            return;
        }

        new StemToTracksWindow(conversion) { Owner = this }.ShowDialog();
    }

    private void OnSliceSamples(object sender, RoutedEventArgs e)
    {
        using SampleSlicerViewModel? slicer = _viewModel.CreateSampleSlicer();
        if (slicer is null)
        {
            return;
        }

        new SampleSlicerWindow(slicer) { Owner = this }.ShowDialog();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StemSeparationViewModel.IsBusy))
        {
            IsIdle = !_viewModel.IsBusy;
        }
    }
}
