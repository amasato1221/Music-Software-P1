using System.Windows;
using System.Windows.Media;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>スペクトラム（棒グラフ）を描く。Values は 0～1 の配列。</summary>
public sealed class SpectrumView : FrameworkElement
{
    /// <summary>棒の値（0～1）</summary>
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(float[]), typeof(SpectrumView),
        new FrameworkPropertyMetadata(Array.Empty<float>(), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>棒の色</summary>
    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(SpectrumView),
        new FrameworkPropertyMetadata(ThemeBrushes.Accent, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>背景色</summary>
    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(
        nameof(Background), typeof(Brush), typeof(SpectrumView),
        new FrameworkPropertyMetadata(ThemeBrushes.LcdBackground, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>棒の値（0～1）</summary>
    public float[] Values
    {
        get => (float[])GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    /// <summary>棒の色</summary>
    public Brush BarBrush
    {
        get => (Brush)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    /// <summary>背景色</summary>
    public Brush Background
    {
        get => (Brush)GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(Background, null, area);
        float[] values = Values ?? Array.Empty<float>();
        if (values.Length == 0 || area.Width <= 0)
        {
            return;
        }

        double barWidth = area.Width / values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            double h = Math.Clamp(values[i], 0f, 1f) * area.Height;
            dc.DrawRectangle(BarBrush, null, new Rect(i * barWidth + 1, area.Height - h, Math.Max(1, barWidth - 2), h));
        }
    }
}
