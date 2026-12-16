using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// 楽譜を PDF に書き出す（印刷の画面を通さない）。並べ方は「印刷」と同じ（<see cref="ScorePrinter.CreateDocument"/>）で、用紙は A4 縦。
/// 各ページを 300dpi の画像にして PDF にまとめる（Mac 版の「PDF に書き出す」と同じ作り。PDF の中の文字は選べない）。
/// </summary>
public static class ScorePdfExporter
{
    /// <summary>画像にするときの解像度（dpi）</summary>
    public const double Dpi = 300;

    /// <summary>A4 縦（1/96 インチ単位）</summary>
    public static Size A4 { get; } = new(210 / 25.4 * 96, 297 / 25.4 * 96);

    /// <summary>PDF の1ページ目の題名（ファイル名の「*」を除き、トラック名を添える。印刷と同じ）。</summary>
    public static string TitleOf(SequencerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        return $"{viewModel.Title.TrimEnd(' ', '*')} － {viewModel.SelectedTrack?.Name}";
    }

    /// <summary>保存先を選んで PDF に書き出す。書き出したら true。</summary>
    public static bool Export(SequencerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        return viewModel.ExportScorePdf(stream => Write(viewModel.Score, TitleOf(viewModel), stream));
    }

    /// <summary>PDF を書き込み、ページ数を返す。表示できる譜面がなければ <see cref="InvalidDataException"/>。</summary>
    /// <param name="score">楽譜欄の状態</param>
    /// <param name="title">1ページ目の題名</param>
    /// <param name="stream">書き込む先（閉じない）</param>
    public static int Write(ScoreViewModel score, string title, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(stream);
        FixedDocument document = ScorePrinter.CreateDocument(score, title, A4)
            ?? throw new InvalidDataException("書き出せる譜面がありません。");
        int width = (int)Math.Ceiling(A4.Width * Dpi / 96);
        int height = (int)Math.Ceiling(A4.Height * Dpi / 96);
        var pages = new List<PdfPageImage>(document.Pages.Count);
        foreach (PageContent content in document.Pages)
        {
            FixedPage page = content.Child;
            var bitmap = new RenderTargetBitmap(width, height, Dpi, Dpi, PixelFormats.Pbgra32);
            bitmap.Render(page);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            pages.Add(new PdfPageImage(
                width,
                height,
                ImagePdfWriter.BgraToRgbOnWhite(pixels, width * height),
                ImagePdfWriter.DipToPoints(A4.Width),
                ImagePdfWriter.DipToPoints(A4.Height)));
        }

        ImagePdfWriter.Write(pages, stream);
        return pages.Count;
    }
}
