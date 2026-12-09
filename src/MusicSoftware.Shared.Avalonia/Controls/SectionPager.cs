using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Metadata;
using MusicSoftware.Core.Layout;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// 切替パネル（WPF 版と同じ動き）。中に置いた部品（セクション）を横に並べ、横幅に収まらないときは
/// 上に切替ボタンを出してページごとに表示する。横スクロールは使わない（縦は必要なときだけ出る）。
/// </summary>
/// <remarks>
/// 切替ボタンの名前は、セクションの <see cref="TitleProperty"/>、なければ HeaderedContentControl などの見出し（文字列のとき）を使う。
/// </remarks>
public sealed class SectionPager : DockPanel
{
    /// <summary>切替ボタンに出すセクションの名前（添付プロパティ）。</summary>
    public static readonly AttachedProperty<string?> TitleProperty =
        AvaloniaProperty.RegisterAttached<SectionPager, Control, string?>("Title");

    /// <summary>縦スクロールバーの分として先に引いておく幅</summary>
    public const double ScrollBarReserve = 12;

    private readonly WrapPanel _switcher;
    private readonly PagedSectionPanel _panel;
    private readonly string _groupName = "SectionPager" + Guid.NewGuid().ToString("N");
    private bool _updatingButtons;

    /// <summary>切替パネルを作る。</summary>
    public SectionPager()
    {
        LastChildFill = true;
        _switcher = new WrapPanel { Margin = new Thickness(4, 2, 4, 2), IsVisible = false };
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

        // セクションを足す・外したときは、ページ分けからやり直す（中のパネルだけを測り直すとページ分けが古いままになるため）
        _panel.Children.CollectionChanged += (_, _) => InvalidateMeasure();
    }

    /// <summary>並べるセクション。</summary>
    [Content]
    public global::Avalonia.Controls.Controls Sections => _panel.Children;

    /// <summary>今のページ数。</summary>
    public int PageCount => _panel.Pages.Count;

    /// <summary>表示中のページ番号（0 から）。</summary>
    public int CurrentPage => _panel.CurrentPage;

    /// <summary>切替ボタン（テスト用）。</summary>
    internal IReadOnlyList<RadioButton> PageButtons => _switcher.Children.OfType<RadioButton>().ToList();

    /// <summary>切替ボタンが出ているか。</summary>
    public bool IsSwitcherVisible => _switcher.IsVisible;

    /// <summary>セクションの名前を取得する。</summary>
    public static string? GetTitle(Control element) => element.GetValue(TitleProperty);

    /// <summary>セクションの名前を設定する。</summary>
    public static void SetTitle(Control element, string? value) => element.SetValue(TitleProperty, value);

    /// <summary>切替ボタンに出す名前。Title、なければ文字列の見出し、どちらもなければ「項目n」。</summary>
    public static string TitleOf(Control section, int index)
    {
        string? title = GetTitle(section);
        if (string.IsNullOrEmpty(title) && section is HeaderedContentControl { Header: string header })
        {
            title = header;
        }

        return string.IsNullOrEmpty(title) ? $"項目{index + 1}" : title;
    }

    /// <summary>指定のページを表示する。</summary>
    public void ShowPage(int page)
    {
        _panel.ShowPage(page);
        _updatingButtons = true;
        try
        {
            foreach (RadioButton button in PageButtons)
            {
                button.IsChecked = (int)button.Tag! == _panel.CurrentPage;
            }
        }
        finally
        {
            _updatingButtons = false;
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        // 縦スクロールバーが出ても出なくても同じページ分けになるよう、その幅を先に引いておく
        if (_panel.UpdatePages(availableSize.Width - ScrollBarReserve))
        {
            RebuildButtons();
        }

        return base.MeasureOverride(availableSize);
    }

    private void RebuildButtons()
    {
        _updatingButtons = true;
        try
        {
            _switcher.Children.Clear();
            IReadOnlyList<IReadOnlyList<int>> pages = _panel.Pages;
            for (int p = 0; p < pages.Count; p++)
            {
                IEnumerable<string> titles = pages[p].Select(i => TitleOf(_panel.Children[i], i));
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
                button.Classes.Add("pager");
                button.IsCheckedChanged += OnPageButtonChecked;
                _switcher.Children.Add(button);
            }

            _switcher.IsVisible = pages.Count > 1;
        }
        finally
        {
            _updatingButtons = false;
        }
    }

    private void OnPageButtonChecked(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!_updatingButtons && sender is RadioButton { IsChecked: true, Tag: int page })
        {
            _panel.ShowPage(page);
        }
    }

    /// <summary>今のページのセクションだけを左から並べるパネル。隠したセクションも幅を測れるよう、見えない場所へ置く。</summary>
    private sealed class PagedSectionPanel : Panel
    {
        private static readonly IReadOnlyList<IReadOnlyList<int>> Empty = Array.Empty<IReadOnlyList<int>>();
        private double _pageWidth = double.PositiveInfinity;
        private HashSet<int> _shown = new();

        public PagedSectionPanel()
        {
            ClipToBounds = true;
        }

        public IReadOnlyList<IReadOnlyList<int>> Pages { get; private set; } = Empty;

        public int CurrentPage { get; private set; }

        /// <summary>横幅からページ分けをやり直す。ページ分けが変わったら true。</summary>
        public bool UpdatePages(double width)
        {
            _pageWidth = width;
            var widths = new double[Children.Count];
            for (int i = 0; i < Children.Count; i++)
            {
                Control child = Children[i];
                child.Measure(Size.Infinity);
                widths[i] = child.DesiredSize.Width;
            }

            IReadOnlyList<IReadOnlyList<int>> pages = SectionPaging.Paginate(widths, width);
            if (SectionPaging.SameLayout(Pages, pages))
            {
                return false;
            }

            // 今見えている先頭のセクションが含まれるページを表示し続ける
            int firstShown = CurrentPage < Pages.Count && Pages[CurrentPage].Count > 0 ? Pages[CurrentPage][0] : 0;
            Pages = pages;
            CurrentPage = SectionPaging.ClampPage(SectionPaging.FindPageOf(pages, firstShown), pages.Count);
            ApplyShown();
            return true;
        }

        public void ShowPage(int page)
        {
            int clamped = SectionPaging.ClampPage(page, Pages.Count);
            if (clamped != CurrentPage)
            {
                CurrentPage = clamped;
                ApplyShown();
                InvalidateMeasure();
            }
        }

        public bool IsShown(int index) => _shown.Contains(index);

        protected override Size MeasureOverride(Size availableSize)
        {
            double limit = Math.Min(availableSize.Width, _pageWidth);
            double width = 0;
            double height = 0;
            for (int i = 0; i < Children.Count; i++)
            {
                Control child = Children[i];
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                if (!IsShown(i))
                {
                    continue;
                }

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
                Control child = Children[i];
                if (!IsShown(i))
                {
                    // 隠すセクションは見えない場所へ（ClipToBounds で描かれず、押せない）
                    child.Arrange(new Rect(-100000, 0, child.DesiredSize.Width, finalSize.Height));
                    continue;
                }

                double w = Math.Min(child.DesiredSize.Width, Math.Max(0, finalSize.Width - x));
                child.Arrange(new Rect(x, 0, w, finalSize.Height));
                x += w;
            }

            return finalSize;
        }

        // 今のページのセクションを覚え、ほかのセクションは押せないようにする
        private void ApplyShown()
        {
            _shown = Pages.Count == 0 ? new HashSet<int>() : new HashSet<int>(Pages[CurrentPage]);
            for (int i = 0; i < Children.Count; i++)
            {
                Children[i].IsHitTestVisible = IsShown(i);
            }
        }
    }
}
