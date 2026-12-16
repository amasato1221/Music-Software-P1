using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace MusicSoftware.Sequencer.Export;

/// <summary>PDF の1ページ分の画像。</summary>
/// <param name="PixelWidth">画像の幅（ピクセル）</param>
/// <param name="PixelHeight">画像の高さ（ピクセル）</param>
/// <param name="Rgb">画素（左上から1行ずつ、1画素 R・G・B の3バイト）</param>
/// <param name="PageWidthPoints">用紙の幅（ポイント＝1/72 インチ）</param>
/// <param name="PageHeightPoints">用紙の高さ（ポイント）</param>
public sealed record PdfPageImage(int PixelWidth, int PixelHeight, byte[] Rgb, double PageWidthPoints, double PageHeightPoints);

/// <summary>
/// 各ページを1枚の画像として並べた PDF を書く（Windows 版の楽譜の「PDF に書き出す」用。外部の部品を使わない）。
/// 画像は Flate（zlib）で圧縮する。文字は画像の一部になるので、PDF の中で選んだり検索したりはできない。
/// </summary>
public static class ImagePdfWriter
{
    /// <summary>PDF のファイルの種類（保存のダイアログ用）</summary>
    public const string Filter = "PDF ファイル (*.pdf)|*.pdf";

    /// <summary>1/96 インチ（WPF の単位）をポイントに直す。</summary>
    public static double DipToPoints(double dip) => dip * 72.0 / 96.0;

    /// <summary>
    /// 32 ビットの BGRA（WPF の Pbgra32 など）の画素を、白い紙に重ねた RGB にする。
    /// </summary>
    /// <param name="bgra">画素（1画素4バイト、乗算済みのアルファ）</param>
    /// <param name="pixelCount">画素の数</param>
    public static byte[] BgraToRgbOnWhite(ReadOnlySpan<byte> bgra, int pixelCount)
    {
        if (bgra.Length < pixelCount * 4)
        {
            throw new ArgumentException("画素の数に対して BGRA のバイトが足りません。", nameof(bgra));
        }

        var rgb = new byte[pixelCount * 3];
        for (int i = 0; i < pixelCount; i++)
        {
            int a = bgra[(i * 4) + 3];
            int white = 255 - a;
            rgb[i * 3] = (byte)Math.Min(255, bgra[(i * 4) + 2] + white);
            rgb[(i * 3) + 1] = (byte)Math.Min(255, bgra[(i * 4) + 1] + white);
            rgb[(i * 3) + 2] = (byte)Math.Min(255, bgra[i * 4] + white);
        }

        return rgb;
    }

    /// <summary>PDF を書く。ページがなければ <see cref="ArgumentException"/>。</summary>
    /// <param name="pages">ページ（順に）</param>
    /// <param name="stream">書き込む先（閉じない）</param>
    public static void Write(IReadOnlyList<PdfPageImage> pages, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(stream);
        if (pages.Count == 0)
        {
            throw new ArgumentException("ページがありません。", nameof(pages));
        }

        foreach (PdfPageImage page in pages)
        {
            if (page.PixelWidth <= 0 || page.PixelHeight <= 0 || page.Rgb.Length != page.PixelWidth * page.PixelHeight * 3)
            {
                throw new ArgumentException("画像の大きさと画素の数が合いません。", nameof(pages));
            }
        }

        var offsets = new List<long>();
        long start = stream.Position;
        void Raw(string text)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
        }

        void BeginObject(int number)
        {
            offsets.Add(stream.Position - start);
            Raw($"{number} 0 obj\n");
        }

        // 2行目は「中身がバイナリ」と知らせるための 128 以上のバイトのコメント
        Raw("%PDF-1.4\n");
        stream.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A });

        // 1: カタログ、2: ページの一覧、そのあとページごとに ページ・内容・画像 の3つ
        BeginObject(1);
        Raw("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        BeginObject(2);
        string kids = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{PageObject(i)} 0 R"));
        Raw($"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>\nendobj\n");
        for (int i = 0; i < pages.Count; i++)
        {
            PdfPageImage page = pages[i];
            string w = Number(page.PageWidthPoints);
            string h = Number(page.PageHeightPoints);
            BeginObject(PageObject(i));
            Raw($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] /Resources << /XObject << /Im0 {PageObject(i) + 2} 0 R >> >> /Contents {PageObject(i) + 1} 0 R >>\nendobj\n");

            byte[] content = Encoding.ASCII.GetBytes($"q {w} 0 0 {h} 0 0 cm /Im0 Do Q\n");
            BeginObject(PageObject(i) + 1);
            Raw($"<< /Length {content.Length} >>\nstream\n");
            stream.Write(content, 0, content.Length);
            Raw("endstream\nendobj\n");

            byte[] image = Compress(page.Rgb);
            BeginObject(PageObject(i) + 2);
            Raw($"<< /Type /XObject /Subtype /Image /Width {page.PixelWidth} /Height {page.PixelHeight} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {image.Length} >>\nstream\n");
            stream.Write(image, 0, image.Length);
            Raw("\nendstream\nendobj\n");
        }

        long xref = stream.Position - start;
        var table = new StringBuilder();
        table.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets)
        {
            table.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Raw(table.ToString());
    }

    private static int PageObject(int index) => 3 + (index * 3);

    private static string Number(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data, 0, data.Length);
        }

        return output.ToArray();
    }
}
