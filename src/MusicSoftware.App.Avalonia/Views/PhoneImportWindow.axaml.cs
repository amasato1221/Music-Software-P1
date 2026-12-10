using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.ViewModels;
using QRCoder;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>「スマホから取り込み」画面（開いたまま他の画面も使える）。</summary>
public partial class PhoneImportWindow : Window
{
    private readonly PhoneImportViewModel? _viewModel;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>デザイナー用。</summary>
    public PhoneImportWindow()
    {
        InitializeComponent();
        StepsList.ItemsSource = ShortcutGuide.Steps.Select((s, i) => $"{i + 1}. {s}").ToList();
    }

    /// <summary>作成する（受け付けの状態を見始める）。</summary>
    public PhoneImportWindow(PhoneImportViewModel viewModel)
        : this()
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.Received.CollectionChanged += (_, _) => UpdateEmptyText();
        viewModel.Open();
        UpdateQr();
        UpdateEmptyText();
        _timer.Tick += (_, _) => _viewModel.Tick();
        _timer.Start();
    }

    /// <summary>QR コードを出しているか</summary>
    internal bool HasQr => QrImage.Source is not null;

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.Close();
        }

        base.OnClosed(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PhoneImportViewModel.PageUrl) or nameof(PhoneImportViewModel.IsRunning))
        {
            UpdateQr();
        }
    }

    private void UpdateQr()
    {
        string? url = _viewModel!.PageUrl;
        NoNetworkText.IsVisible = url is null;

        QrImage.Source = CreateQr(url, _viewModel.IsRunning);
    }

    /// <summary>取り込み用の QR コードを作る。アドレスがないときと、止まっている間（読めない QR になる）は null。</summary>
    internal static Bitmap? CreateQr(string? url, bool isRunning) =>
        url is not null && isRunning
            ? new Bitmap(new MemoryStream(PngByteQRCodeHelper.GetQRCode(url, QRCodeGenerator.ECCLevel.M, 8)))
            : null;

    private void UpdateEmptyText() => EmptyText.IsVisible = _viewModel!.Received.Count == 0;

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
