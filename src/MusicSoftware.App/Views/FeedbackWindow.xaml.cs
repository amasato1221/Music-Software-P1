using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.App.Views;

/// <summary>「意見・要望を送る」画面。</summary>
public partial class FeedbackWindow : Window
{
    private readonly FeedbackViewModel _vm;

    /// <summary>作成する。</summary>
    public FeedbackWindow(FeedbackViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        InitializeComponent();
        DataContext = vm;
        ScreenshotImage.Source = ToImage(vm.Screenshot);
        vm.Sent += (_, _) =>
        {
            MessageBox.Show(this, "送信しました。ご意見ありがとうございます。", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
        };
        Loaded += (_, _) => MessageInput.Focus();
    }

    /// <summary>選ばれている種類のラジオボタンに印を付ける。</summary>
    private void OnKindLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton button && ReferenceEquals(button.Tag, _vm.SelectedKind))
        {
            button.IsChecked = true;
        }
    }

    private void OnKindChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: FeedbackKindOption option })
        {
            _vm.SelectedKind = option;
        }
    }

    private static BitmapImage? ToImage(byte[]? png)
    {
        if (png is null)
        {
            return null;
        }

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
