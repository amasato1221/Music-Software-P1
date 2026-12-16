using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// レベルメーター。Level（0～1）までを、位置に応じて緑→黄→赤に塗り分けて表示する（DAW 風）。
/// PeakLevel の位置に保持しているピークの細い線を引き、帯の端（横向きは右、縦向きは上）に音割れの印を出す。
/// 印が点いているときにメーターを押すと IsClipped を false にする（双方向のバインドで ViewModel の印を消す）。
/// 配置は <see cref="MeterLayout"/>（Mac 版と共用、docs/02_詳細設計書.md 7.8）。
/// </summary>
public sealed class LevelMeterView : FrameworkElement
{
    /// <summary>レベル（0～1）</summary>
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeterView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>保持しているピーク（0～1。0 以下は線を出さない）</summary>
    public static readonly DependencyProperty PeakLevelProperty = DependencyProperty.Register(
        nameof(PeakLevel), typeof(double), typeof(LevelMeterView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>音割れの印が点いているか（既定で双方向）</summary>
    public static readonly DependencyProperty IsClippedProperty = DependencyProperty.Register(
        nameof(IsClipped), typeof(bool), typeof(LevelMeterView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    /// <summary>向き</summary>
    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation), typeof(Orientation), typeof(LevelMeterView),
        new FrameworkPropertyMetadata(Orientation.Horizontal, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Background = ThemeBrushes.LcdBackground;
    private static readonly Brush LampOff = ThemeBrushes.Border;
    private static readonly Brush LampOn = ThemeBrushes.MeterHigh;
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

    /// <summary>保持しているピーク（0～1）</summary>
    public double PeakLevel
    {
        get => (double)GetValue(PeakLevelProperty);
        set => SetValue(PeakLevelProperty, value);
    }

    /// <summary>音割れの印が点いているか</summary>
    public bool IsClipped
    {
        get => (bool)GetValue(IsClippedProperty);
        set => SetValue(IsClippedProperty, value);
    }

    /// <summary>向き</summary>
    public Orientation Orientation
    {
        get => (Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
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
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (ClearClip())
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        bool horizontal = Orientation == Orientation.Horizontal;
        dc.DrawRectangle(Background, null, new Rect(RenderSize));
        MeterBox bar = MeterLayout.BarArea(RenderSize.Width, RenderSize.Height, horizontal);
        foreach (MeterSegment seg in MeterZones.Split(Level))
        {
            dc.DrawRectangle(ZoneBrushes[(int)seg.Zone], null, ToRect(MeterLayout.Segment(bar, seg, horizontal)));
        }

        if (MeterLayout.PeakLine(bar, PeakLevel, horizontal) is MeterBox line)
        {
            dc.DrawRectangle(ZoneBrushes[(int)MeterLayout.ZoneAt(PeakLevel)], null, ToRect(line));
        }

        if (MeterLayout.LampArea(RenderSize.Width, RenderSize.Height, horizontal) is MeterBox lamp)
        {
            dc.DrawRectangle(IsClipped ? LampOn : LampOff, null, ToRect(lamp));
        }
    }
}
