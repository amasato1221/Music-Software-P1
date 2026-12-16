using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using MusicSoftware.Sequencer.Export;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>ImagePdfWriter（画像を並べた PDF）のテスト（U-MX-80〜）。</summary>
public class ImagePdfWriterTests
{
    private static PdfPageImage Page(int w, int h, byte value = 200) =>
        new(w, h, Enumerable.Repeat(value, w * h * 3).ToArray(), 595.28, 841.89);

    private static string Latin1(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    [Fact]
    public void U_MX_80_ページごとに画像を置いたPDF_相互参照表の位置が合う()
    {
        var ms = new MemoryStream();
        ms.Write(new byte[] { 9, 9, 9 });     // 途中から書いても位置は PDF の先頭から数える
        ImagePdfWriter.Write(new[] { Page(2, 3), Page(4, 1, 0) }, ms);
        byte[] all = ms.ToArray()[3..];
        string text = Latin1(all);

        Assert.StartsWith("%PDF-1.4\n%", text);
        Assert.Equal(0xE2, all[10]);
        Assert.Contains("/Type /Pages /Kids [3 0 R 6 0 R] /Count 2", text);
        Assert.Contains("/MediaBox [0 0 595.28 841.89]", text);
        Assert.Contains("/Width 2 /Height 3 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode", text);
        Assert.Contains("q 595.28 0 0 841.89 0 0 cm /Im0 Do Q", text);
        Assert.EndsWith("%%EOF\n", text);

        // startxref の位置に xref があり、各オブジェクトの位置が表と合う
        long xref = long.Parse(Regex.Match(text, @"startxref\n(\d+)").Groups[1].Value);
        Assert.StartsWith("xref\n0 9\n", text[(int)xref..]);
        MatchCollection offsets = Regex.Matches(text[(int)xref..], @"(\d{10}) 00000 n ");
        Assert.Equal(8, offsets.Count);
        for (int i = 0; i < offsets.Count; i++)
        {
            int at = int.Parse(offsets[i].Groups[1].Value);
            Assert.StartsWith($"{i + 1} 0 obj", text[at..]);
        }

        // 画像は zlib で戻すと元の画素になる
        int streamAt = text.IndexOf("/Width 2", StringComparison.Ordinal);
        int length = int.Parse(Regex.Match(text[streamAt..], @"/Length (\d+)").Groups[1].Value);
        int data = text.IndexOf("stream\n", streamAt, StringComparison.Ordinal) + "stream\n".Length;
        using var z = new ZLibStream(new MemoryStream(all, data, length), CompressionMode.Decompress);
        var raw = new MemoryStream();
        z.CopyTo(raw);
        Assert.Equal(Enumerable.Repeat((byte)200, 18), raw.ToArray());
    }

    [Fact]
    public void U_MX_81_引数の誤り()
    {
        Assert.Throws<ArgumentNullException>(() => ImagePdfWriter.Write(null!, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => ImagePdfWriter.Write(new[] { Page(1, 1) }, null!));
        Assert.Throws<ArgumentException>(() => ImagePdfWriter.Write(Array.Empty<PdfPageImage>(), new MemoryStream()));
        Assert.Throws<ArgumentException>(() => ImagePdfWriter.Write(new[] { new PdfPageImage(0, 1, Array.Empty<byte>(), 1, 1) }, new MemoryStream()));
        Assert.Throws<ArgumentException>(() => ImagePdfWriter.Write(new[] { new PdfPageImage(1, 0, Array.Empty<byte>(), 1, 1) }, new MemoryStream()));
        Assert.Throws<ArgumentException>(() => ImagePdfWriter.Write(new[] { new PdfPageImage(1, 1, new byte[2], 1, 1) }, new MemoryStream()));
    }

    [Fact]
    public void U_MX_82_BGRAを白い紙に重ねたRGBにする()
    {
        // 不透明の青、透明、半透明（乗算済み）の黒
        byte[] bgra = { 255, 0, 0, 255, 0, 0, 0, 0, 0, 0, 0, 128 };
        Assert.Equal(new byte[] { 0, 0, 255, 255, 255, 255, 127, 127, 127 }, ImagePdfWriter.BgraToRgbOnWhite(bgra, 3));
        Assert.Throws<ArgumentException>(() => ImagePdfWriter.BgraToRgbOnWhite(new byte[7], 2));
    }

    [Fact]
    public void U_MX_83_単位の換算() => Assert.Equal(72, ImagePdfWriter.DipToPoints(96), 6);
}
