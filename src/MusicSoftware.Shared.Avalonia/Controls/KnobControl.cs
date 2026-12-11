using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Automation;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// つまみ（WPF 版と同じ動き）。上下ドラッグまたはホイールで値を変える（Shift で細かく）。ダブルクリックで既定値に戻す。
/// Minimum・Maximum・Value・SmallChange は RangeBase のものを使う。
/// </summary>
public sealed class KnobControl : RangeBase
{
    /// <summary>既定値（ダブルクリックで戻る値）</summary>
    public static readonly StyledProperty<double> DefaultValueProperty =
        AvaloniaProperty.Register<KnobControl, double>(nameof(DefaultValue));

    /// <summary>指定がないときの大きさ（幅・高さ）</summary>
    public const double DefaultSize = 48;

    /// <summary>指定がないときの最大値</summary>
    public const double DefaultMaximum = 1;

    /// <summary>指定がないときのホイール1回の量（範囲に対する割合）</summary>
    public const double DefaultSmallChange = 0.01;

    /// <summary>端から端まで動かすのに必要なドラッグ量（ピクセル）</summary>
    public const double PixelsForFullRange = 200;

    private const double StartAngle = -135;
    private const double SweepAngle = 270;
    private static readonly IPen BodyPen = ThemeBrushes.CreatePen(DawPalette.Border, 1);
    private static readonly IPen PointerPen = ThemeBrushes.CreatePen(DawPalette.Text, 2, PenLineCap.Round);
    private Point _dragStart;
    private double _valueAtDragStart;
    private bool _dragging;

    static KnobControl()
    {
        FocusableProperty.OverrideDefaultValue<KnobControl>(true);

        // 初期値は「既定値」として持つ（ローカル値で代入するとスタイルやテンプレートの指定より優先されてしまうため。WPF 版の不具合 PR #57 と同じ）
        MaximumProperty.OverrideDefaultValue<KnobControl>(DefaultMaximum);
        SmallChangeProperty.OverrideDefaultValue<KnobControl>(DefaultSmallChange);
        WidthProperty.OverrideDefaultValue<KnobControl>(DefaultSize);
        HeightProperty.OverrideDefaultValue<KnobControl>(DefaultSize);
        AffectsRender<KnobControl>(ValueProperty, MinimumProperty, MaximumProperty);
    }

    /// <summary>既定値</summary>
    public double DefaultValue
    {
        get => GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    /// <summary>ドラッグ中か</summary>
    public bool IsDragging => _dragging;

    /// <summary>ドラッグで動かした量（上が正、ピクセル）から値を求める。Shift なら 10 分の 1 の細かさにする。</summary>
    public static double ValueFromDrag(double startValue, double deltaUp, double minimum, double maximum, bool fine)
    {
        double scale = fine ? 0.1 : 1;
        return Math.Clamp(startValue + deltaUp / PixelsForFullRange * (maximum - minimum) * scale, minimum, maximum);
    }

    /// <summary>ホイール1回分で値を求める（上向きが正）。Shift なら 10 分の 1 の細かさにする。</summary>
    public static double ValueFromWheel(double value, double wheelDelta, double smallChange, double minimum, double maximum, bool fine)
    {
        double step = smallChange * (fine ? 0.1 : 1);
        return Math.Clamp(value + Math.Sign(wheelDelta) * step * (maximum - minimum), minimum, maximum);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        Size size = Bounds.Size;
        double diameter = Math.Min(size.Width, size.Height);
        var center = new Point(size.Width / 2, size.Height / 2);
        double radius = diameter / 2 - 3;
        if (radius <= 0)
        {
            return;
        }

        // DAW 風：外側に溝の輪（全範囲）と値までの輪（アクセント色）、内側に暗いつまみと指示線
        double ring = Math.Max(1.5, radius * 0.16);
        double ratio = KnobMath.Ratio(Value, Minimum, Maximum);
        DrawArc(context, center, radius - ring / 2, StartAngle, SweepAngle, ThemeBrushes.CreatePen(DawPalette.Input, ring, PenLineCap.Round));
        if (ratio > 0)
        {
            DrawArc(context, center, radius - ring / 2, StartAngle, SweepAngle * ratio, ThemeBrushes.CreatePen(DawPalette.Accent, ring, PenLineCap.Round));
        }

        double body = radius - ring - 1.5;
        if (body <= 0)
        {
            return;
        }

        context.DrawEllipse(ThemeBrushes.Control, BodyPen, center, body, body);
        (double x, double y) = KnobMath.PointOnCircle(center.X, center.Y, body * 0.85, StartAngle + SweepAngle * ratio);
        context.DrawLine(PointerPen, center, new Point(x, y));
    }

    /// <summary>読み上げソフト用（名前と値を読めるスライダーとして見せる。Issue #126）</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new KnobAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        e.Handled = true;
        if (e.ClickCount == 2)
        {
            Value = DefaultValue;
            return;
        }

        _dragStart = e.GetPosition(this);
        _valueAtDragStart = Value;
        _dragging = true;
        e.Pointer.Capture(this);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
        {
            return;
        }

        double deltaUp = _dragStart.Y - e.GetPosition(this).Y;
        Value = ValueFromDrag(_valueAtDragStart, deltaUp, Minimum, Maximum, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Value = ValueFromWheel(Value, e.Delta.Y, SmallChange, Minimum, Maximum, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        e.Handled = true;
    }

    private static void DrawArc(DrawingContext context, Point center, double radius, double startDegrees, double sweepDegrees, IPen pen)
    {
        (double sx, double sy) = KnobMath.PointOnCircle(center.X, center.Y, radius, startDegrees);
        (double ex, double ey) = KnobMath.PointOnCircle(center.X, center.Y, radius, startDegrees + sweepDegrees);
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(sx, sy), false);
            g.ArcTo(new Point(ex, ey), new Size(radius, radius), 0, KnobMath.IsLargeArc(sweepDegrees), SweepDirection.Clockwise);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }
}
