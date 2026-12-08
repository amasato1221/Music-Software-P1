using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// 譜面を印刷する。Windows の印刷画面で用紙とプリンターを選ぶ（「Microsoft Print to PDF」を選べば PDF になる）。
/// 用紙の幅に合わせて段を折り返し、ページに入るだけ段を並べる。
/// </summary>
public static class ScorePrinter
{
    /// <summary>用紙の余白（1/96 インチ単位。約 12.7mm）</summary>
    public const double PageMargin = 48;

    /// <summary>印刷時の五線の間隔（約 1.85mm）</summary>
    public const double PrintStaffSpace = 7;

    private const double TitleHeight = 44;
    private const double FooterHeight = 22;

    /// <summary>印刷画面を出して印刷する。印刷したら true。</summary>
    /// <param name="viewModel">シーケンサーの画面の状態</param>
    public static bool Print(SequencerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var dialog = new PrintDialog { UserPageRangeEnabled = false };
        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        string title = $"{viewModel.Title.TrimEnd(' ', '*')} － {viewModel.SelectedTrack?.Name}";
        FixedDocument? document = CreateDocument(viewModel.Score, title, new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));
        if (document is null)
        {
            return false;
        }

        dialog.PrintDocument(document.DocumentPaginator, title);
        return true;
    }

    /// <summary>印刷する文書を作る。表示できる譜面がなければ null。</summary>
    public static FixedDocument? CreateDocument(ScoreViewModel score, string title, Size pageSize)
    {
        ArgumentNullException.ThrowIfNull(score);
        double contentWidth = Math.Max(200, pageSize.Width - (PageMargin * 2));
        ScoreLayout? layout = score.LayoutFor(contentWidth, PrintStaffSpace);
        if (layout is null || layout.Systems.Count == 0)
        {
            return null;
        }

        double bodyHeight = pageSize.Height - (PageMargin * 2) - FooterHeight;
        var pages = ScoreLayout.Paginate(layout.Systems.Select(s => s.Height).ToList(), bodyHeight - TitleHeight, bodyHeight);
        var document = new FixedDocument();
        document.DocumentPaginator.PageSize = pageSize;
        for (int p = 0; p < pages.Count; p++)
        {
            (int first, int count) = pages[p];
            var page = new FixedPage { Width = pageSize.Width, Height = pageSize.Height, Background = Brushes.White };
            double top = PageMargin;
            if (p == 0)
            {
                var heading = new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Width = contentWidth, TextAlignment = TextAlignment.Center };
                FixedPage.SetLeft(heading, PageMargin);
                FixedPage.SetTop(heading, PageMargin);
                page.Children.Add(heading);
                top += TitleHeight;
            }

            SystemLayout firstSystem = layout.Systems[first];
            SystemLayout lastSystem = layout.Systems[first + count - 1];
            var body = new ScorePageElement(layout, first, count, firstSystem.Top)
            {
                Width = contentWidth,
                Height = lastSystem.Top + lastSystem.Height - firstSystem.Top,
            };
            FixedPage.SetLeft(body, PageMargin);
            FixedPage.SetTop(body, top);
            page.Children.Add(body);

            var footer = new TextBlock { Text = $"{p + 1} / {pages.Count}", FontSize = 10, Width = contentWidth, TextAlignment = TextAlignment.Center };
            FixedPage.SetLeft(footer, PageMargin);
            FixedPage.SetTop(footer, pageSize.Height - PageMargin - FooterHeight + 6);
            page.Children.Add(footer);

            page.Measure(pageSize);
            page.Arrange(new Rect(pageSize));
            var content = new PageContent();
            ((System.Windows.Markup.IAddChild)content).AddChild(page);
            document.Pages.Add(content);
        }

        return document;
    }

    /// <summary>1ページ分の段を描く要素。</summary>
    private sealed class ScorePageElement(ScoreLayout layout, int first, int count, double offsetY) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) =>
            ScoreRenderer.Draw(dc, layout, first, count, offsetY, Array.Empty<NoteEvent>(), null, 1.0);
    }
}
