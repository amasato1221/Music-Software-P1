using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>テスト用の画像。</summary>
internal static class TestImages
{
    /// <summary>指定した大きさの PNG のデータ（画面のスレッドで呼ぶ）。</summary>
    public static byte[] Png(int width, int height)
    {
        using var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }
}
