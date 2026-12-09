using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>スペクトラム（棒グラフ）を描く。Values は 0～1 の配列（WPF 版と同じ）。</summary>
public sealed class SpectrumView : Control
{
    /// <summary>棒の値（0～1）</summary>
    public static readonly StyledProperty<float[]?> ValuesProperty =
        AvaloniaProperty.Register<SpectrumView, float[]?>(nameof(Values), Array.Empty<float>());

    /// <summary>棒の色</summary>
    public static readonly StyledProperty<IBrush> BarBrushProperty =
        AvaloniaProperty.Register<SpectrumView, IBrush>(nameof(BarBrush), ThemeBrushes.Accent);

    /// <summary>背景色</summary>
    public static readonly StyledProperty<IBrush> BackgroundProperty =
        AvaloniaProperty.Register<SpectrumView, IBrush>(nameof(Background), ThemeBrushes.LcdBackground);

    static SpectrumView()
    {
        AffectsRender<SpectrumView>(ValuesProperty, BarBrushProperty, BackgroundProperty);
    }

    /// <summary>棒の値（0～1）</summary>
    public float[]? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    /// <summary>棒の色</summary>
    public IBrush BarBrush
    {
        get => GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    /// <summary>背景色</summary>
    public IBrush Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>
    /// 棒の四角を求める。値は 0～1 に収め、棒の間に 1 ピクセルずつすき間を空ける（幅は最低 1）。
    /// 値がないとき・幅がないときは空。
    /// </summary>
    public static IReadOnlyList<Rect> BarRects(float[]? values, Size area)
    {
        if (values is null || values.Length == 0 || area.Width <= 0)
        {
            return Array.Empty<Rect>();
        }

        double barWidth = area.Width / values.Length;
        var rects = new Rect[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            double h = Math.Clamp(values[i], 0f, 1f) * area.Height;
            rects[i] = new Rect(i * barWidth + 1, area.Height - h, Math.Max(1, barWidth - 2), h);
        }

        return rects;
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.DrawRectangle(Background, null, area);
        foreach (Rect bar in BarRects(Values, area.Size))
        {
            context.DrawRectangle(BarBrush, null, bar);
        }
    }
}
