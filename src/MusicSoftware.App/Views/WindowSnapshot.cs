using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.App.Views;

/// <summary>ウィンドウの中身を画像にする（意見に添える画面の画像）。</summary>
public static class WindowSnapshot
{
    /// <summary>
    /// ウィンドウの中身（メニュー・ステータスバーを含む）を PNG にする。ほかのアプリやデスクトップは写らない。
    /// まだ表示されていないなど大きさが 0 のときは null。
    /// </summary>
    public static byte[]? ToPng(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.Content is not FrameworkElement root || root.ActualWidth < 1 || root.ActualHeight < 1)
        {
            return null;
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(window);
        double w = root.ActualWidth;
        double h = root.ActualHeight;
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(w * dpi.DpiScaleX),
            (int)Math.Ceiling(h * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);

        // 背景はウィンドウ側にあるので、先に塗ってから中身を重ねる
        var drawing = new DrawingVisual();
        using (DrawingContext dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(window.Background ?? ThemeBrushes.Background, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, w, h));
        }

        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
