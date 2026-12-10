using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.ViewModels;
using SkiaSharp;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// 譜面を PDF に書き出す（WPF 版の「印刷」の代わり。Mac では書き出した PDF をプレビューで開いて印刷する）。
/// 用紙（A4 縦）の幅に合わせて段を折り返し、ページに入るだけ段を並べる（並べ方は WPF 版の印刷と同じ）。
/// 各ページを画面と同じ描き方で 300dpi の画像にし、SkiaSharp（Avalonia が使っている描画ライブラリ）で PDF にまとめる。
/// </summary>
public static class ScorePdfExporter
{
    /// <summary>PDF のファイルの種類</summary>
    public const string Filter = "PDF ファイル (*.pdf)|*.pdf";

    /// <summary>用紙の余白（1/96 インチ単位。約 12.7mm）</summary>
    public const double PageMargin = 48;

    /// <summary>PDF の五線の間隔（約 1.85mm）</summary>
    public const double PrintStaffSpace = 7;

    /// <summary>画像にするときの解像度（dpi）</summary>
    public const double Dpi = 300;

    /// <summary>1ページ目の題名の高さ</summary>
    public const double TitleHeight = 44;

    /// <summary>ページ番号の欄の高さ</summary>
    public const double FooterHeight = 22;

    /// <summary>A4 縦（1/96 インチ単位）</summary>
    public static Size A4 { get; } = new(210 / 25.4 * 96, 297 / 25.4 * 96);

    /// <summary>題名（ファイル名の「*」を除き、トラック名を添える）。</summary>
    public static string TitleOf(string projectTitle, string? trackName) => $"{projectTitle.TrimEnd(' ', '*')} － {trackName}";

    /// <summary>
    /// ページに分けた譜面を作る。表示できる譜面がなければ null。
    /// </summary>
    public static IReadOnlyList<ScorePage>? CreatePages(ScoreViewModel score, string title, Size pageSize)
    {
        ArgumentNullException.ThrowIfNull(score);
        return CreatePages(score.LayoutFor(ContentWidth(pageSize), PrintStaffSpace), title, pageSize);
    }

    /// <summary>譜面を置く幅（用紙の幅から余白を除く。最低 200）。</summary>
    public static double ContentWidth(Size pageSize) => Math.Max(200, pageSize.Width - (PageMargin * 2));

    /// <summary>配置済みの譜面をページに分ける。配置がない・段がなければ null。</summary>
    internal static IReadOnlyList<ScorePage>? CreatePages(ScoreLayout? layout, string title, Size pageSize)
    {
        if (layout is null || layout.Systems.Count == 0)
        {
            return null;
        }

        double bodyHeight = pageSize.Height - (PageMargin * 2) - FooterHeight;
        IReadOnlyList<(int First, int Count)> pages = ScoreLayout.Paginate(layout.Systems.Select(s => s.Height).ToList(), bodyHeight - TitleHeight, bodyHeight);
        var result = new List<ScorePage>();
        for (int p = 0; p < pages.Count; p++)
        {
            (int first, int count) = pages[p];
            string footer = string.Create(CultureInfo.InvariantCulture, $"{p + 1} / {pages.Count}");
            result.Add(new ScorePage(layout, first, count, p == 0 ? title : null, footer) { Width = pageSize.Width, Height = pageSize.Height });
        }

        return result;
    }

    /// <summary>PDF を書き出す。書いたページ数を返す（表示できる譜面がなければ 0 で、何も書かない）。</summary>
    public static int Export(ScoreViewModel score, string title, Stream output, Size pageSize)
    {
        ArgumentNullException.ThrowIfNull(output);
        IReadOnlyList<ScorePage>? pages = CreatePages(score, title, pageSize);
        if (pages is null)
        {
            return 0;
        }

        double scale = Dpi / 96;
        var pixels = new PixelSize((int)Math.Ceiling(pageSize.Width * scale), (int)Math.Ceiling(pageSize.Height * scale));
        float pointWidth = (float)(pageSize.Width * 72 / 96);
        float pointHeight = (float)(pageSize.Height * 72 / 96);
        using var document = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata { Title = title, Creator = "MusicSoftware", RasterDpi = (float)Dpi });
        foreach (ScorePage page in pages)
        {
            page.Measure(pageSize);
            page.Arrange(new Rect(pageSize));
            using var bitmap = new RenderTargetBitmap(pixels, new Vector(Dpi, Dpi));
            bitmap.Render(page);
            using var png = new MemoryStream();
            bitmap.Save(png, new PngBitmapEncoderOptions());
            using SKImage image = SKImage.FromEncodedData(png.ToArray());
            SKCanvas canvas = document.BeginPage(pointWidth, pointHeight);
            canvas.DrawImage(image, new SKRect(0, 0, pointWidth, pointHeight));
            document.EndPage();
        }

        document.Close();
        return pages.Count;
    }
}

/// <summary>PDF の1ページ（題名・段・ページ番号）。</summary>
public sealed class ScorePage : Control
{
    private static readonly Typeface TitleFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
    private static readonly Typeface FooterFace = new(FontFamily.Default);

    /// <summary>作成する。</summary>
    /// <param name="layout">配置</param>
    /// <param name="first">このページの最初の段</param>
    /// <param name="count">段の数</param>
    /// <param name="title">題名（1ページ目だけ。ほかは null）</param>
    /// <param name="footer">ページ番号</param>
    public ScorePage(ScoreLayout layout, int first, int count, string? title, string footer)
    {
        Layout = layout;
        First = first;
        Count = count;
        Title = title;
        Footer = footer;
    }

    /// <summary>配置</summary>
    public ScoreLayout Layout { get; }

    /// <summary>このページの最初の段</summary>
    public int First { get; }

    /// <summary>段の数</summary>
    public int Count { get; }

    /// <summary>題名（1ページ目だけ）</summary>
    public string? Title { get; }

    /// <summary>ページ番号</summary>
    public string Footer { get; }

    /// <inheritdoc />
    public override void Render(DrawingContext dc)
    {
        Size size = Bounds.Size;
        double margin = ScorePdfExporter.PageMargin;
        double contentWidth = size.Width - (margin * 2);
        dc.DrawRectangle(Brushes.White, null, new Rect(size));
        double top = margin;
        if (Title is not null)
        {
            DrawCentered(dc, Title, 18, TitleFace, margin + (contentWidth / 2), margin);
            top += ScorePdfExporter.TitleHeight;
        }

        SystemLayout firstSystem = Layout.Systems[First];
        using (dc.PushTransform(Matrix.CreateTranslation(margin, top)))
        {
            ScoreRenderer.Draw(dc, Layout, First, Count, firstSystem.Top, Array.Empty<NoteEvent>(), null);
        }

        DrawCentered(dc, Footer, 10, FooterFace, margin + (contentWidth / 2), size.Height - margin - ScorePdfExporter.FooterHeight + 6);
    }

    private static void DrawCentered(DrawingContext dc, string text, double size, Typeface face, double centerX, double top)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, Brushes.Black);
        dc.DrawText(ft, new Point(centerX - (ft.Width / 2), top));
    }
}
