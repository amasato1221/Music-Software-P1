using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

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

    static KnobControl()
    {
        FocusableProperty.OverrideMetadata(typeof(KnobControl), new FrameworkPropertyMetadata(true));
    }

    /// <summary>作成する。</summary>
    public KnobControl()
    {
        Width = 48;
        Height = 48;
        Maximum = 1;
        SmallChange = 0.01;
    }

    /// <summary>既定値</summary>
    public double DefaultValue
    {
        get => (double)GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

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

        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x33, 0x36, 0x3C)), new Pen(Brushes.Gray, 1), center, radius, radius);
        double ratio = Maximum > Minimum ? (Value - Minimum) / (Maximum - Minimum) : 0;
        double angle = (StartAngle + SweepAngle * ratio) * Math.PI / 180;
        var tip = new Point(center.X + Math.Sin(angle) * radius * 0.85, center.Y - Math.Cos(angle) * radius * 0.85);
        dc.DrawLine(new Pen(Brushes.DeepSkyBlue, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, center, tip);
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
