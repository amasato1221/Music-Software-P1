using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>レベルメーター。Level（0～1）までを、位置に応じて緑→黄→赤に塗り分けて表示する（DAW 風）。</summary>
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

    private static readonly Brush Background = ThemeBrushes.LcdBackground;
    private static readonly Brush[] ZoneBrushes =
    {
        ThemeBrushes.Create(MeterZones.ColorOf(MeterZone.Low)),
        ThemeBrushes.Create(MeterZones.ColorOf(MeterZone.Mid)),
        ThemeBrushes.Create(MeterZones.ColorOf(MeterZone.High)),
    };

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
        foreach (MeterSegment seg in MeterZones.Split(Level))
        {
            Rect bar = Orientation == Orientation.Horizontal
                ? new Rect(area.Width * seg.Start, 0, area.Width * (seg.End - seg.Start), area.Height)
                : new Rect(0, area.Height * (1 - seg.End), area.Width, area.Height * (seg.End - seg.Start));
            dc.DrawRectangle(ZoneBrushes[(int)seg.Zone], null, bar);
        }
    }
}
