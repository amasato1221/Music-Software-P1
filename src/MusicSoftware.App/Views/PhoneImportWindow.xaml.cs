using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.ViewModels;
using QRCoder;

namespace MusicSoftware.App.Views;

/// <summary>「スマホから取り込み」画面。QR コードとショートカット用の URL、受け取ったものを表示する。</summary>
public partial class PhoneImportWindow : Window
{
    private readonly PhoneImportViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    /// <summary>作成する。</summary>
    public PhoneImportWindow(PhoneImportViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        StepsList.ItemsSource = ShortcutGuide.Steps.Select((s, i) => $"{i + 1}. {s}").ToList();

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.Received.CollectionChanged += (_, _) => UpdateEmptyText();
        viewModel.Open();
        UpdateQr();
        UpdateEmptyText();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => _viewModel.Tick();
        _timer.Start();
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.Close();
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
        string? url = _viewModel.PageUrl;
        NoNetworkText.Visibility = url is null ? Visibility.Visible : Visibility.Collapsed;
        if (url is null || !_viewModel.IsRunning)
        {
            // 止まっている間は読めない QR を出さない
            QrImage.Source = null;
            return;
        }

        byte[] png = PngByteQRCodeHelper.GetQRCode(url, QRCodeGenerator.ECCLevel.M, 8);
        var image = new BitmapImage();
        using (var stream = new MemoryStream(png))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
        }

        image.Freeze();
        QrImage.Source = image;
    }

    private void UpdateEmptyText() =>
        EmptyText.Visibility = _viewModel.Received.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
