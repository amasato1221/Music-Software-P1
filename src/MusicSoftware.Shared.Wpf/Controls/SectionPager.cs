using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using MusicSoftware.Core.Layout;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// 切替パネル。中に置いた部品（セクション）を横に並べ、横幅に収まらないときは
/// 上に切替ボタンを出してページごとに表示する。横スクロールは使わない（縦は必要なときだけ出る）。
/// </summary>
/// <remarks>
/// 切替ボタンの名前は、セクションの <see cref="TitleProperty"/>、なければ GroupBox などの見出し（文字列のとき）を使う。
/// 使い方：&lt;c:SectionPager&gt;&lt;GroupBox Header="…"&gt;…&lt;/GroupBox&gt;…&lt;/c:SectionPager&gt;
/// </remarks>
[ContentProperty(nameof(Sections))]
public sealed class SectionPager : DockPanel
{
    /// <summary>切替ボタンに出すセクションの名前（添付プロパティ）。</summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.RegisterAttached(
        "Title", typeof(string), typeof(SectionPager), new PropertyMetadata(null));

    private readonly WrapPanel _switcher;
    private readonly PagedSectionPanel _panel;
    private readonly string _groupName = "SectionPager" + Guid.NewGuid().ToString("N");
    private bool _updatingButtons;

    /// <summary>切替パネルを作る。</summary>
    public SectionPager()
    {
        LastChildFill = true;
        _switcher = new WrapPanel { Margin = new Thickness(4, 2, 4, 2), Visibility = Visibility.Collapsed };
        SetDock(_switcher, Dock.Top);
        _panel = new PagedSectionPanel();
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
            Content = _panel,
        };
        Children.Add(_switcher);
        Children.Add(scroll);
    }

    /// <summary>並べるセクション。</summary>
    public UIElementCollection Sections => _panel.Children;

    /// <summary>今のページ数。</summary>
    public int PageCount => _panel.Pages.Count;

    /// <summary>表示中のページ番号（0 から）。</summary>
    public int CurrentPage => _panel.CurrentPage;

    /// <summary>セクションの名前を取得する。</summary>
    public static string? GetTitle(DependencyObject element) => (string?)element.GetValue(TitleProperty);

    /// <summary>セクションの名前を設定する。</summary>
    public static void SetTitle(DependencyObject element, string? value) => element.SetValue(TitleProperty, value);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        // 縦スクロールバーが出ても出なくても同じページ分けになるよう、その幅を先に引いておく
        double width = constraint.Width - SystemParameters.VerticalScrollBarWidth;
        if (_panel.UpdatePages(width))
        {
            RebuildButtons();
        }

        return base.MeasureOverride(constraint);
    }

    private void RebuildButtons()
    {
        _updatingButtons = true;
        try
        {
            _switcher.Children.Clear();
            var pages = _panel.Pages;
            for (int p = 0; p < pages.Count; p++)
            {
                var titles = pages[p].Select(i => TitleOf(_panel.Children[i], i));
                var button = new RadioButton
                {
                    Content = $"{p + 1}. {string.Join("・", titles)}",
                    GroupName = _groupName,
                    Tag = p,
                    Margin = new Thickness(0, 0, 4, 2),
                    Padding = new Thickness(8, 2, 8, 2),
                    Focusable = false, // 画面の鍵盤操作（キーボード）を邪魔しない
                    IsChecked = p == _panel.CurrentPage,
                };
                button.SetResourceReference(StyleProperty, typeof(ToggleButton));
                button.Checked += OnPageButtonChecked;
                _switcher.Children.Add(button);
            }

            _switcher.Visibility = pages.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _updatingButtons = false;
        }
    }

    private void OnPageButtonChecked(object sender, RoutedEventArgs e)
    {
        if (!_updatingButtons && sender is RadioButton { Tag: int page })
        {
            _panel.ShowPage(page);
        }
    }

    private static string TitleOf(UIElement section, int index)
    {
        string? title = GetTitle(section);
        if (string.IsNullOrEmpty(title) && section is HeaderedContentControl { Header: string header })
        {
            title = header;
        }

        return string.IsNullOrEmpty(title) ? $"項目{index + 1}" : title;
    }

    /// <summary>今のページのセクションだけを左から並べるパネル。</summary>
    private sealed class PagedSectionPanel : Panel
    {
        private static readonly IReadOnlyList<IReadOnlyList<int>> Empty = Array.Empty<IReadOnlyList<int>>();

        public IReadOnlyList<IReadOnlyList<int>> Pages { get; private set; } = Empty;

        public int CurrentPage { get; private set; }

        private double _pageWidth = double.PositiveInfinity;

        /// <summary>横幅からページ分けをやり直す。ページ分けが変わったら true。</summary>
        public bool UpdatePages(double width)
        {
            _pageWidth = width;
            var widths = new double[Children.Count];
            for (int i = 0; i < Children.Count; i++)
            {
                var child = Children[i];
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                widths[i] = child.DesiredSize.Width;
            }

            var pages = SectionPaging.Paginate(widths, width);
            if (SectionPaging.SameLayout(Pages, pages))
            {
                return false;
            }

            // 今見えている先頭のセクションが含まれるページを表示し続ける
            int firstShown = CurrentPage < Pages.Count && Pages[CurrentPage].Count > 0 ? Pages[CurrentPage][0] : 0;
            Pages = pages;
            CurrentPage = SectionPaging.ClampPage(SectionPaging.FindPageOf(pages, firstShown), pages.Count);
            ApplyVisibility();
            return true;
        }

        public void ShowPage(int page)
        {
            int clamped = SectionPaging.ClampPage(page, Pages.Count);
            if (clamped != CurrentPage)
            {
                CurrentPage = clamped;
                ApplyVisibility();
                InvalidateMeasure();
            }
        }

        private bool IsShown(int index) => CurrentPage < Pages.Count && Pages[CurrentPage].Contains(index);

        private void ApplyVisibility()
        {
            for (int i = 0; i < Children.Count; i++)
            {
                // Collapsed ではなく Hidden にして、隠れている間も本来の幅を測れるようにする
                var visibility = IsShown(i) ? Visibility.Visible : Visibility.Hidden;
                if (Children[i].Visibility != visibility)
                {
                    Children[i].Visibility = visibility;
                }
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double limit = Math.Min(availableSize.Width, _pageWidth);
            double width = 0;
            double height = 0;
            for (int i = 0; i < Children.Count; i++)
            {
                if (!IsShown(i))
                {
                    continue;
                }

                var child = Children[i];
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                if (child.DesiredSize.Width > limit)
                {
                    // 1つで横幅を超えるときは、横幅に合わせて折り返してもらう
                    child.Measure(new Size(Math.Max(0, limit), availableSize.Height));
                }

                width += child.DesiredSize.Width;
                height = Math.Max(height, child.DesiredSize.Height);
            }

            return new Size(double.IsInfinity(limit) ? width : Math.Min(width, Math.Max(0, limit)), height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = 0;
            for (int i = 0; i < Children.Count; i++)
            {
                var child = Children[i];
                if (!IsShown(i))
                {
                    child.Arrange(new Rect(0, 0, 0, 0));
                    continue;
                }

                double w = Math.Min(child.DesiredSize.Width, Math.Max(0, finalSize.Width - x));
                child.Arrange(new Rect(x, 0, w, finalSize.Height));
                x += w;
            }

            return finalSize;
        }
    }
}
