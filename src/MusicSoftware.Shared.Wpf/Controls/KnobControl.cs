using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Wpf.Automation;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// つまみ。上下ドラッグまたはホイールで値を変える（Shift で細かく）。ダブルクリックで既定値に戻す。
/// Minimum・Maximum・Value・SmallChange は RangeBase のものを使う。
/// </summary>
public sealed class KnobControl : RangeBase
{
    /// <summary>既定値（ダブルクリックで戻る値）</summary>
    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(KnobControl), new PropertyMetadata(0.0));

    private const double StartAngle = -135;
    private const double SweepAngle = 270;
    private const double PixelsForFullRange = 200;
    private Point _dragStart;
    private double _valueAtDragStart;

    /// <summary>指定がないときの大きさ（幅・高さ）</summary>
    public const double DefaultSize = 48;

    /// <summary>指定がないときの最大値</summary>
    public const double DefaultMaximum = 1;

    /// <summary>指定がないときのホイール1回の量（範囲に対する割合）</summary>
    public const double DefaultSmallChange = 0.01;

    static KnobControl()
    {
        FocusableProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(true));

        // 初期値は「既定値」として持つ。コンストラクターで直接代入（ローカル値）すると、
        // DataTemplate の中で指定した Maximum="{Binding Max}" や Width、スタイルの Setter より優先されてしまい、
        // 最大が常に 1 になる不具合があった（ローカル値はテンプレート・スタイルより強いため）。
        MaximumProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(DefaultMaximum));
        SmallChangeProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(DefaultSmallChange));
        WidthProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(DefaultSize, FrameworkPropertyMetadataOptions.AffectsMeasure));
        HeightProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(DefaultSize, FrameworkPropertyMetadataOptions.AffectsMeasure));
    }

    /// <summary>既定値</summary>
    public double DefaultValue
    {
        get => (double)GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    /// <summary>読み上げソフト用（名前と値を読めるスライダーとして見せる。Issue #126）</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new KnobAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double radius = size / 2 - 3;
        if (radius <= 0)
        {
            return;
        }

        // DAW 風：外側に溝の輪（全範囲）と値までの輪（アクセント色）、内側に暗いつまみと指示線
        double ring = Math.Max(1.5, radius * 0.16);
        double ratio = KnobMath.Ratio(Value, Minimum, Maximum);
        DrawArc(dc, center, radius - ring / 2, StartAngle, SweepAngle, TrackPen(ring));
        if (ratio > 0)
        {
            DrawArc(dc, center, radius - ring / 2, StartAngle, SweepAngle * ratio, ValuePen(ring));
        }

        double body = radius - ring - 1.5;
        if (body <= 0)
        {
            return;
        }

        dc.DrawEllipse(ThemeBrushes.Control, BodyPen, center, body, body);
        (double x, double y) = KnobMath.PointOnCircle(center.X, center.Y, body * 0.85, StartAngle + SweepAngle * ratio);
        dc.DrawLine(PointerPen, center, new Point(x, y));
    }

    private static readonly Pen BodyPen = ThemeBrushes.CreatePen(DawPalette.Border, 1);
    private static readonly Pen PointerPen = CreatePointerPen();

    private static Pen CreatePointerPen()
    {
        var pen = new Pen(ThemeBrushes.Text, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static Pen TrackPen(double thickness)
    {
        var pen = new Pen(ThemeBrushes.Input, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static Pen ValuePen(double thickness)
    {
        var pen = new Pen(ThemeBrushes.Accent, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static void DrawArc(DrawingContext dc, Point center, double radius, double startDegrees, double sweepDegrees, Pen pen)
    {
        (double sx, double sy) = KnobMath.PointOnCircle(center.X, center.Y, radius, startDegrees);
        (double ex, double ey) = KnobMath.PointOnCircle(center.X, center.Y, radius, startDegrees + sweepDegrees);
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(sx, sy), false, false);
            g.ArcTo(new Point(ex, ey), new Size(radius, radius), 0, KnobMath.IsLargeArc(sweepDegrees), SweepDirection.Clockwise, true, false);
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (e.ClickCount == 2)
        {
            Value = DefaultValue;
            return;
        }

        _dragStart = e.GetPosition(this);
        _valueAtDragStart = Value;
        CaptureMouse();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured)
        {
            return;
        }

        double dy = _dragStart.Y - e.GetPosition(this).Y;
        double scale = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1;
        Value = Math.Clamp(_valueAtDragStart + dy / PixelsForFullRange * (Maximum - Minimum) * scale, Minimum, Maximum);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    /// <inheritdoc />
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double step = SmallChange * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1);
        Value = Math.Clamp(Value + Math.Sign(e.Delta) * step * (Maximum - Minimum), Minimum, Maximum);
        e.Handled = true;
    }
}
