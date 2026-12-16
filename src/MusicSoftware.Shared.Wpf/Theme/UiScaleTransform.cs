using System.Windows;
using System.Windows.Media;

namespace MusicSoftware.Shared.Wpf.Theme;

/// <summary>
/// 表示の大きさ（Issue #125）を画面にかける。
/// RenderTransform ではなく LayoutTransform を使うので、拡大した分だけ配置に使える広さが減り、
/// 入りきらない部分は SectionPager の切り替えに落ちる（横スクロールは出ない）。
/// </summary>
public static class UiScaleTransform
{
    /// <summary>倍率をかける。1.0 なら拡大を外す。</summary>
    /// <param name="target">倍率をかける画面（メイン画面の一番外側の部品）</param>
    /// <param name="factor">倍率（1.0 = 100%）。0 以下・無限大・非数は例外</param>
    public static void Apply(FrameworkElement target, double factor)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!(factor > 0) || double.IsInfinity(factor))
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "倍率は 0 より大きい有限の数にしてください。");
        }

        target.LayoutTransform = factor == 1.0 ? Transform.Identity : new ScaleTransform(factor, factor);
    }

    /// <summary>今かかっている倍率（拡大していなければ 1.0）。</summary>
    /// <param name="target">調べる画面</param>
    public static double GetFactor(FrameworkElement target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.LayoutTransform is ScaleTransform scale ? scale.ScaleX : 1.0;
    }
}
