using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// 機能ツアーで明るく囲む部品の目印（添付プロパティ、WPF 版と同じ）。値は Core の TourTargets の定数と同じ文字列にする。
/// 例：<c>&lt;Button c:CoachMark.Id="player.add" … /&gt;</c>。動きには何も影響しない。
/// </summary>
public static class CoachMark
{
    /// <summary>目印</summary>
    public static readonly AttachedProperty<string?> IdProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Id", typeof(CoachMark));

    /// <summary>目印を読む。</summary>
    public static string? GetId(Control element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(IdProperty);
    }

    /// <summary>目印を付ける。</summary>
    public static void SetId(Control element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IdProperty, value);
    }

    /// <summary>
    /// 見えている部品の中から目印の付いたものを探す（画面の部品の木を上から順に。最初に見つかったもの）。
    /// 隠れている・大きさが 0 の部品は探さない。見つからなければ null。
    /// </summary>
    public static Control? Find(Visual root, string id)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(id);
        if (!root.IsVisible)
        {
            return null;
        }

        if (root is Control control && GetId(control) == id && control.Bounds.Width > 0 && control.Bounds.Height > 0)
        {
            return control;
        }

        foreach (Visual child in root.GetVisualChildren())
        {
            if (Find(child, id) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
