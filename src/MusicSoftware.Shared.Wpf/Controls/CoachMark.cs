using System.Windows;
using System.Windows.Media;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// 機能ツアーで明るく囲む部品の目印（添付プロパティ）。値は Core の TourTargets の定数と同じ文字列にする。
/// 例：<c>&lt;Button c:CoachMark.Id="player.add" … /&gt;</c>。動きには何も影響しない。
/// </summary>
public static class CoachMark
{
    /// <summary>目印</summary>
    public static readonly DependencyProperty IdProperty = DependencyProperty.RegisterAttached(
        "Id", typeof(string), typeof(CoachMark), new PropertyMetadata(null));

    /// <summary>目印を読む。</summary>
    public static string? GetId(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (string?)element.GetValue(IdProperty);
    }

    /// <summary>目印を付ける。</summary>
    public static void SetId(DependencyObject element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IdProperty, value);
    }

    /// <summary>
    /// 見えている部品の中から目印の付いたものを探す（画面の部品の木を上から順に。最初に見つかったもの）。
    /// 隠れている・大きさが 0 の部品は探さない。見つからなければ null。
    /// </summary>
    public static FrameworkElement? Find(DependencyObject root, string id)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(id);
        if (root is UIElement { IsVisible: false })
        {
            return null;
        }

        if (root is FrameworkElement element && GetId(element) == id && element.ActualWidth > 0 && element.ActualHeight > 0)
        {
            return element;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            if (Find(VisualTreeHelper.GetChild(root, i), id) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
