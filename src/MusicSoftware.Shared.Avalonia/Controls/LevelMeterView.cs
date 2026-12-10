using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>レベルメーター。Level（0～1）までを、位置に応じて緑→黄→赤に塗り分けて表示する（WPF 版と同じ）。</summary>
public sealed class LevelMeterView : Control
{
    /// <summary>レベル（0～1）</summary>
    public static readonly StyledProperty<double> LevelProperty =
        AvaloniaProperty.Register<LevelMeterView, double>(nameof(Level));

    /// <summary>向き</summary>
    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<LevelMeterView, Orientation>(nameof(Orientation), Orientation.Horizontal);

    private static readonly IBrush[] ZoneBrushes =
    {
        ThemeBrushes.Create(MeterZones.ColorOf(MeterZone.Low)),
        ThemeBrushes.Create(MeterZones.ColorOf(MeterZone.Mid)),
        ThemeBrushes.Create(MeterZones.ColorOf(MeterZone.High)),
    };

    static LevelMeterView()
    {
        AffectsRender<LevelMeterView>(LevelProperty, OrientationProperty);
    }

    /// <summary>レベル（0～1）</summary>
    public double Level
    {
        get => GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>向き</summary>
    public Orientation Orientation
    {
        get => GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>区間 1 つ分の塗る四角を求める（横向きは左から、縦向きは下から伸びる）。</summary>
    public static Rect SegmentRect(Size area, MeterSegment segment, Orientation orientation) =>
        orientation == Orientation.Horizontal
            ? new Rect(area.Width * segment.Start, 0, area.Width * (segment.End - segment.Start), area.Height)
            : new Rect(0, area.Height * (1 - segment.End), area.Width, area.Height * (segment.End - segment.Start));

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.DrawRectangle(ThemeBrushes.LcdBackground, null, area);
        foreach (MeterSegment segment in MeterZones.Split(Level))
        {
            context.DrawRectangle(ZoneBrushes[(int)segment.Zone], null, SegmentRect(area.Size, segment, Orientation));
        }
    }
}
