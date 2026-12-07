using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>レベルメーター。Level（0～1）を緑→黄→赤の帯で表示する。</summary>
public sealed class LevelMeterView : FrameworkElement
{
    /// <summary>レベル（0～1）</summary>
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeterView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>向き</summary>
    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation), typeof(Orientation), typeof(LevelMeterView),
        new FrameworkPropertyMetadata(Orientation.Horizontal, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));

    /// <summary>レベル（0～1）</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>向き</summary>
    public Orientation Orientation
    {
        get => (Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(Background, null, area);
        double level = Math.Clamp(Level, 0, 1);
        Brush brush = level > 0.9 ? Brushes.Red : level > 0.7 ? Brushes.Gold : Brushes.LimeGreen;
        Rect bar = Orientation == Orientation.Horizontal
            ? new Rect(0, 0, area.Width * level, area.Height)
            : new Rect(0, area.Height * (1 - level), area.Width, area.Height * level);
        dc.DrawRectangle(brush, null, bar);
    }
}
