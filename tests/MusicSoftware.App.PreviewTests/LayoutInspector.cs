using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MusicSoftware.App.PreviewTests;

/// <summary>
/// 表示中の画面の部品をたどり、配置の決まり（詳細設計書 2.7）に反している所を探す。
/// 手動テストの「横スクロールバーが出ない」「ボタンや入力欄が切れて見えなくならない」を自動で確かめるために使う。
/// </summary>
internal static class LayoutInspector
{
    /// <summary>
    /// 時間軸で横に動かす部品（型の名前）。中の部品がはみ出していても違反にしない（本人が決めた例外。ui-layout の決まり）。
    /// </summary>
    internal static readonly IReadOnlySet<string> TimelineTypeNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "PianoRollControl",
        "AudioClipLaneControl",
        "AutomationLanesControl",
        "ChordLaneControl",
        "ScoreControl",
        "TakeLanesControl",
        "MiniNotesControl",
    };

    /// <summary>
    /// 横スクロールバーを出してよい ScrollViewer（自分か、中身を持つ部品の Name）。今は例外なし。
    /// </summary>
    internal static readonly IReadOnlySet<string> AllowedHorizontalScrollers = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// 画面の部品を調べ、決まりに反している所の説明を返す。
    /// </summary>
    /// <param name="root">調べる画面（ウィンドウの中身）。</param>
    /// <param name="label">説明の頭に付ける場所の名前（例「800x600 シンセ」）。</param>
    /// <returns>違反の説明。なければ空。</returns>
    public static IReadOnlyList<string> Inspect(FrameworkElement root, string label)
    {
        root.UpdateLayout();
        var problems = new List<string>();
        // 中身が窓より大きいと root 自体も窓の大きさで切られるので、その範囲から始める
        var bounds = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
        Visit(root, root, Intersect(bounds, LayoutClipOf(root, root) ?? bounds), false, label, problems);
        return problems;
    }

    private static void Visit(DependencyObject node, FrameworkElement root, Rect clip, bool inTimeline, string label, List<string> problems)
    {
        if (node is UIElement { IsVisible: false })
        {
            // 隠れているページや閉じた欄の中は見えないので調べない
            return;
        }

        if (node is ScrollBar)
        {
            // スクロールバーの中のボタンは調べない（ピアノロールの時間軸のバーも含む）
            return;
        }

        if (node is FrameworkElement element && !ReferenceEquals(element, root))
        {
            inTimeline |= TimelineTypeNames.Contains(element.GetType().Name);
            Rect bounds = BoundsOf(element, root);

            if (element is ScrollViewer scroller
                && LayoutRules.IsHorizontalScrollViolation(
                    scroller.IsVisible,
                    scroller.ComputedHorizontalScrollBarVisibility == Visibility.Visible,
                    IsAllowedScroller(scroller)))
            {
                problems.Add($"{label}: 横スクロールバーが出ています: {Describe(scroller)}");
            }

            if (IsControl(element) && !IsPartOfControl(element) && !IsPaddingHeader(element) && element.ActualWidth > 0)
            {
                // 自分が配置の枠より大きく、枠で切られているときは、その枠も見える範囲に入れる
                Rect own = Intersect(clip, LayoutClipOf(element, root) ?? bounds);
                if (LayoutRules.IsCutOff(element.IsVisible, inTimeline, bounds.Left, bounds.Right, own.Left, own.Right))
                {
                    // 最初の1つには、原因（幅を広げている親）を探せるよう親の幅を添える
                    string chain = problems.Count == 0 ? "\n    親の幅: " + WidthChain(element) : string.Empty;
                    problems.Add($"{label}: 部品が見える範囲（{own.Left:0}〜{own.Right:0}）からはみ出しています（{bounds.Left:0}〜{bounds.Right:0}）: {Describe(element)}{chain}");
                }
            }

            if (ClipsChildren(element))
            {
                clip = Intersect(clip, LayoutClipOf(element, root) ?? bounds);
            }

            if (clip.Width <= 0)
            {
                // 幅のない所の中は、そもそも描かれないので調べない
                return;
            }
        }

        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
        {
            Visit(VisualTreeHelper.GetChild(node, i), root, clip, inTimeline, label, problems);
        }
    }

    /// <summary>ボタン・入力欄・一覧の選択・スライダー（はみ出すと使えなくなる部品）か。</summary>
    private static bool IsControl(FrameworkElement element)
        => element is ButtonBase or TextBoxBase or ComboBox or Slider;

    /// <summary>コンボの中の開くボタンなど、ほかの部品の作りの一部か（その部品の方で調べるので重ねて数えない）。</summary>
    private static bool IsPartOfControl(FrameworkElement element)
        => element.TemplatedParent is FrameworkElement owner && IsControl(owner);

    /// <summary>一覧の見出しの右端の余白（GridView が自動で足す見出し。右へ伸びているのが普通）か。</summary>
    private static bool IsPaddingHeader(FrameworkElement element)
        => element is GridViewColumnHeader { Role: GridViewColumnHeaderRole.Padding };

    /// <summary>親を8つまで「型#名前 幅（求めた幅）」で並べる。</summary>
    private static string WidthChain(FrameworkElement element)
    {
        var parts = new List<string>();
        DependencyObject? current = VisualTreeHelper.GetParent(element);
        while (current is not null && parts.Count < 8)
        {
            if (current is FrameworkElement fe)
            {
                string name = fe.Name.Length > 0 ? "#" + fe.Name : string.Empty;
                parts.Add($"{fe.GetType().Name}{name} {fe.ActualWidth:0}（{fe.DesiredSize.Width:0}）");
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return string.Join(" < ", parts);
    }

    /// <summary>中身を自分の範囲で切る部品か（スクロールの中身、ClipToBounds、配置の枠で切られている部品）。</summary>
    private static bool ClipsChildren(FrameworkElement element)
        => element is ScrollContentPresenter || element.ClipToBounds || LayoutInformation.GetLayoutClip(element) is not null;

    private static bool IsAllowedScroller(ScrollViewer scroller)
        => AllowedHorizontalScrollers.Contains(scroller.Name)
            || (scroller.TemplatedParent is FrameworkElement owner && AllowedHorizontalScrollers.Contains(owner.Name));

    private static Rect BoundsOf(FrameworkElement element, FrameworkElement root)
        => element.TransformToAncestor(root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    private static Rect? LayoutClipOf(FrameworkElement element, FrameworkElement root)
    {
        Geometry? clip = LayoutInformation.GetLayoutClip(element);
        return clip is null || clip.Bounds.IsEmpty ? null : element.TransformToAncestor(root).TransformBounds(clip.Bounds);
    }

    /// <summary>横方向だけ重なる範囲にする（縦はスクロールで見られるので調べない）。</summary>
    private static Rect Intersect(Rect a, Rect b)
    {
        double left = Math.Max(a.Left, b.Left);
        double right = Math.Min(a.Right, b.Right);
        return new Rect(left, a.Top, Math.Max(0, right - left), a.Height);
    }

    /// <summary>違反の場所が分かるよう、部品の種類・名前・文字と、名前の付いた親を3つまで並べる。</summary>
    internal static string Describe(FrameworkElement element)
    {
        string text = element switch
        {
            ContentControl { Content: string s } => s,
            TextBox box => box.Text,
            HeaderedItemsControl { Header: string h } => h,
            _ => string.Empty,
        };
        if (text.Length > 20)
        {
            text = text[..20] + "…";
        }

        var parents = new List<string>();
        DependencyObject? current = VisualTreeHelper.GetParent(element);
        while (current is not null && parents.Count < 3)
        {
            if (current is FrameworkElement { Name.Length: > 0 } named)
            {
                parents.Add($"{named.GetType().Name}#{named.Name}");
            }

            current = VisualTreeHelper.GetParent(current);
        }

        string name = element.Name.Length > 0 ? "#" + element.Name : string.Empty;
        string where = parents.Count > 0 ? $"（{string.Join(" < ", parents)}）" : string.Empty;
        return $"{element.GetType().Name}{name} 「{text}」{where}";
    }
}
