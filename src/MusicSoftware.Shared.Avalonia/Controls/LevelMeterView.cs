using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// レベルメーター。Level（0～1）までを、位置に応じて緑→黄→赤に塗り分けて表示する（WPF 版と同じ）。
/// PeakLevel の位置に保持しているピークの細い線を引き、帯の端（横向きは右、縦向きは上）に音割れの印を出す。
/// 印が点いているときにメーターを押すと IsClipped を false にする（双方向のバインドで ViewModel の印を消す）。
/// 配置は <see cref="MeterLayout"/>（WPF 版と共用、docs/02_詳細設計書.md 7.8）。
/// </summary>
public sealed class LevelMeterView : Control
{
    /// <summary>レベル（0～1）</summary>
    public static readonly StyledProperty<double> LevelProperty =
        AvaloniaProperty.Register<LevelMeterView, double>(nameof(Level));

    /// <summary>保持しているピーク（0～1。0 以下は線を出さない）</summary>
    public static readonly StyledProperty<double> PeakLevelProperty =
        AvaloniaProperty.Register<LevelMeterView, double>(nameof(PeakLevel));

    /// <summary>音割れの印が点いているか（既定で双方向）</summary>
    public static readonly StyledProperty<bool> IsClippedProperty =
        AvaloniaProperty.Register<LevelMeterView, bool>(nameof(IsClipped), defaultBindingMode: BindingMode.TwoWay);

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
        AffectsRender<LevelMeterView>(LevelProperty, PeakLevelProperty, IsClippedProperty, OrientationProperty);
    }

    /// <summary>レベル（0～1）</summary>
    public double Level
    {
        get => GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>保持しているピーク（0～1）</summary>
    public double PeakLevel
    {
        get => GetValue(PeakLevelProperty);
        set => SetValue(PeakLevelProperty, value);
    }

    /// <summary>音割れの印が点いているか</summary>
    public bool IsClipped
    {
        get => GetValue(IsClippedProperty);
        set => SetValue(IsClippedProperty, value);
    }

    /// <summary>向き</summary>
    public Orientation Orientation
    {
        get => GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>区間 1 つ分の塗る四角を求める（印を除いた帯の範囲の中。横向きは左から、縦向きは下から伸びる）。</summary>
    public static Rect SegmentRect(Size area, MeterSegment segment, Orientation orientation)
    {
        bool horizontal = orientation == Orientation.Horizontal;
        return ToRect(MeterLayout.Segment(MeterLayout.BarArea(area.Width, area.Height, horizontal), segment, horizontal));
    }

    /// <summary>MeterLayout の四角を Rect にする。</summary>
    public static Rect ToRect(MeterBox box) => new(box.X, box.Y, box.Width, box.Height);

    /// <summary>押されたら音割れの印を消す（点いていないときは何もしない）。消したら true。</summary>
    public bool ClearClip()
    {
        if (!IsClipped)
        {
            return false;
        }

        SetCurrentValue(IsClippedProperty, false);
        return true;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton == MouseButton.Left && ClearClip())
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        bool horizontal = Orientation == Orientation.Horizontal;
        Size size = Bounds.Size;
        context.DrawRectangle(ThemeBrushes.LcdBackground, null, new Rect(size));
        MeterBox bar = MeterLayout.BarArea(size.Width, size.Height, horizontal);
        foreach (MeterSegment segment in MeterZones.Split(Level))
        {
            context.DrawRectangle(ZoneBrushes[(int)segment.Zone], null, ToRect(MeterLayout.Segment(bar, segment, horizontal)));
        }

        if (MeterLayout.PeakLine(bar, PeakLevel, horizontal) is MeterBox line)
        {
            context.DrawRectangle(ZoneBrushes[(int)MeterLayout.ZoneAt(PeakLevel)], null, ToRect(line));
        }

        if (MeterLayout.LampArea(size.Width, size.Height, horizontal) is MeterBox lamp)
        {
            context.DrawRectangle(IsClipped ? ThemeBrushes.MeterHigh : ThemeBrushes.Border, null, ToRect(lamp));
        }
    }
}
