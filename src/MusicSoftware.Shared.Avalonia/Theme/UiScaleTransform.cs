using Avalonia.Controls;
using Avalonia.Media;

namespace MusicSoftware.Shared.Avalonia.Theme;

/// <summary>
/// 表示の大きさ（Issue #125）を画面にかける（WPF 版の UiScaleTransform と同じ決まり）。
/// RenderTransform ではなく LayoutTransformControl を使うので、拡大した分だけ配置に使える広さが減り、
/// 入りきらない部分は SectionPager の切り替えに落ちる（横スクロールは出ない）。
/// </summary>
public static class UiScaleTransform
{
    /// <summary>倍率をかける。1.0 なら拡大を外す。</summary>
    /// <param name="target">倍率をかける入れ物（メイン画面の一番外側）</param>
    /// <param name="factor">倍率（1.0 = 100%）。0 以下・無限大・非数は例外</param>
    public static void Apply(LayoutTransformControl target, double factor)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!(factor > 0) || double.IsInfinity(factor))
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "倍率は 0 より大きい有限の数にしてください。");
        }

        target.LayoutTransform = factor == 1.0 ? null : new ScaleTransform(factor, factor);
    }

    /// <summary>今かかっている倍率（拡大していなければ 1.0）。</summary>
    /// <param name="target">調べる入れ物</param>
    public static double GetFactor(LayoutTransformControl target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.LayoutTransform is ScaleTransform scale ? scale.ScaleX : 1.0;
    }
}
