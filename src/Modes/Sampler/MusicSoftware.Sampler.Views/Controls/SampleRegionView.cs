using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MusicSoftware.Sampler.Views.Controls;

/// <summary>
/// 波形と切り出し範囲（開始・終了・ループ）を描き、つまみをドラッグして範囲を変える。
/// つまみは上の三角が開始・終了、下の三角がループの始まり・終わり。
/// </summary>
public sealed class SampleRegionView : FrameworkElement
{
    /// <summary>波形（区間ごとの最大振幅 0～1）</summary>
    public static readonly DependencyProperty PeaksProperty = Register(nameof(Peaks), typeof(float[]), Array.Empty<float>(), twoWay: false);

    /// <summary>開始（0～1）</summary>
    public static readonly DependencyProperty StartProperty = Register(nameof(Start), typeof(double), 0.0, twoWay: true);

    /// <summary>終了（0～1）</summary>
    public static readonly DependencyProperty EndProperty = Register(nameof(End), typeof(double), 1.0, twoWay: true);

    /// <summary>ループの始まり（0～1）</summary>
    public static readonly DependencyProperty LoopStartProperty = Register(nameof(LoopStart), typeof(double), 0.0, twoWay: true);

    /// <summary>ループの終わり（0～1）</summary>
    public static readonly DependencyProperty LoopEndProperty = Register(nameof(LoopEnd), typeof(double), 1.0, twoWay: true);

    /// <summary>ループするか</summary>
    public static readonly DependencyProperty LoopEnabledProperty = Register(nameof(LoopEnabled), typeof(bool), false, twoWay: false);

    private const double HandleSize = 9;
    private static readonly Brush WaveBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x3D, 0xA5, 0xF4)));
    private static readonly Brush OutsideBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xA0, 0x00, 0x00, 0x00)));
    private static readonly Brush LoopBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x66, 0xFF, 0x66)));
    private static readonly Brush RegionHandleBrush = Brushes.Orange;
    private static readonly Brush LoopHandleBrush = Brushes.LightGreen;
    private static readonly Pen RegionPen = FreezePen(new Pen(Brushes.Orange, 1.5));
    private static readonly Pen LoopPen = FreezePen(new Pen(Brushes.LightGreen, 1) { DashStyle = DashStyles.Dash });
    private DependencyProperty? _dragging;

    /// <summary>波形</summary>
    public float[] Peaks
    {
        get => (float[])GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    /// <summary>開始</summary>
    public double Start
    {
        get => (double)GetValue(StartProperty);
        set => SetValue(StartProperty, value);
    }

    /// <summary>終了</summary>
    public double End
    {
        get => (double)GetValue(EndProperty);
        set => SetValue(EndProperty, value);
    }

    /// <summary>ループの始まり</summary>
    public double LoopStart
    {
        get => (double)GetValue(LoopStartProperty);
        set => SetValue(LoopStartProperty, value);
    }

    /// <summary>ループの終わり</summary>
    public double LoopEnd
    {
        get => (double)GetValue(LoopEndProperty);
        set => SetValue(LoopEndProperty, value);
    }

    /// <summary>ループするか</summary>
    public bool LoopEnabled
    {
        get => (bool)GetValue(LoopEnabledProperty);
        set => SetValue(LoopEnabledProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(Brushes.Black, null, area);
        float[] peaks = Peaks ?? Array.Empty<float>();
        if (peaks.Length == 0 || area.Width <= 0)
        {
            var text = new FormattedText("音がありません", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Yu Gothic UI"), 12, Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point((area.Width - text.Width) / 2, (area.Height - text.Height) / 2));
            return;
        }

        double mid = area.Height / 2;
        double step = area.Width / peaks.Length;
        for (int i = 0; i < peaks.Length; i++)
        {
            double h = Math.Max(1, Math.Clamp(peaks[i], 0f, 1f) * (mid - HandleSize));
            dc.DrawRectangle(WaveBrush, null, new Rect(i * step, mid - h, Math.Max(1, step), h * 2));
        }

        double startX = Start * area.Width;
        double endX = End * area.Width;
        dc.DrawRectangle(OutsideBrush, null, new Rect(0, 0, Math.Max(0, startX), area.Height));
        dc.DrawRectangle(OutsideBrush, null, new Rect(endX, 0, Math.Max(0, area.Width - endX), area.Height));

        if (LoopEnabled)
        {
            double ls = LoopStart * area.Width;
            double le = LoopEnd * area.Width;
            dc.DrawRectangle(LoopBrush, null, new Rect(ls, 0, Math.Max(0, le - ls), area.Height));
            DrawMarker(dc, ls, area.Height, LoopPen, LoopHandleBrush, top: false);
            DrawMarker(dc, le, area.Height, LoopPen, LoopHandleBrush, top: false);
        }

        DrawMarker(dc, startX, area.Height, RegionPen, RegionHandleBrush, top: true);
        DrawMarker(dc, endX, area.Height, RegionPen, RegionHandleBrush, top: true);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Point p = e.GetPosition(this);
        _dragging = HitTest(p);
        if (_dragging is not null)
        {
            CaptureMouse();
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point p = e.GetPosition(this);
        if (_dragging is not null && IsMouseCaptured && ActualWidth > 0)
        {
            SetCurrentValue(_dragging, Math.Clamp(p.X / ActualWidth, 0, 1));
        }
        else
        {
            Cursor = HitTest(p) is null ? null : Cursors.SizeWE;
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _dragging = null;
        ReleaseMouseCapture();
    }

    private static DependencyProperty Register(string name, Type type, object defaultValue, bool twoWay)
    {
        var options = FrameworkPropertyMetadataOptions.AffectsRender;
        if (twoWay)
        {
            options |= FrameworkPropertyMetadataOptions.BindsTwoWayByDefault;
        }

        return DependencyProperty.Register(name, type, typeof(SampleRegionView), new FrameworkPropertyMetadata(defaultValue, options));
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private static Pen FreezePen(Pen pen)
    {
        pen.Freeze();
        return pen;
    }

    private static void DrawMarker(DrawingContext dc, double x, double height, Pen pen, Brush handle, bool top)
    {
        dc.DrawLine(pen, new Point(x, 0), new Point(x, height));
        double y = top ? 0 : height;
        double tip = top ? HandleSize : height - HandleSize;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(x - HandleSize, y), true, true);
            g.LineTo(new Point(x + HandleSize, y), true, false);
            g.LineTo(new Point(x, tip), true, false);
        }

        geometry.Freeze();
        dc.DrawGeometry(handle, null, geometry);
    }

    /// <summary>つかんだつまみ。上半分は開始・終了、下半分（ループ時）はループのつまみを優先する。</summary>
    private DependencyProperty? HitTest(Point p)
    {
        if ((Peaks?.Length ?? 0) == 0 || ActualWidth <= 0)
        {
            return null;
        }

        var candidates = new List<(DependencyProperty Property, double X)>();
        bool lower = p.Y > ActualHeight / 2;
        if (LoopEnabled && lower)
        {
            candidates.Add((LoopStartProperty, LoopStart * ActualWidth));
            candidates.Add((LoopEndProperty, LoopEnd * ActualWidth));
        }

        candidates.Add((StartProperty, Start * ActualWidth));
        candidates.Add((EndProperty, End * ActualWidth));
        foreach (var (property, x) in candidates)
        {
            if (Math.Abs(p.X - x) <= HandleSize)
            {
                return property;
            }
        }

        return null;
    }
}
