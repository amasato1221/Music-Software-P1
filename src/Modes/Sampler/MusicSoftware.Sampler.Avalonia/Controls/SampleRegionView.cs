using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace MusicSoftware.Sampler.Avalonia.Controls;

/// <summary>
/// 波形と切り出し範囲（開始・終了・ループ）を描き、つまみをドラッグして範囲を変える（WPF 版の SampleRegionView と同じ）。
/// つまみは上の三角が開始・終了、下の三角がループの始まり・終わり。
/// </summary>
public sealed class SampleRegionView : Control
{
    /// <summary>波形（区間ごとの最大振幅 0～1）</summary>
    public static readonly StyledProperty<float[]?> PeaksProperty =
        AvaloniaProperty.Register<SampleRegionView, float[]?>(nameof(Peaks), Array.Empty<float>());

    /// <summary>開始（0～1）</summary>
    public static readonly StyledProperty<double> StartProperty =
        AvaloniaProperty.Register<SampleRegionView, double>(nameof(Start), 0.0, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>終了（0～1）</summary>
    public static readonly StyledProperty<double> EndProperty =
        AvaloniaProperty.Register<SampleRegionView, double>(nameof(End), 1.0, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>ループの始まり（0～1）</summary>
    public static readonly StyledProperty<double> LoopStartProperty =
        AvaloniaProperty.Register<SampleRegionView, double>(nameof(LoopStart), 0.0, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>ループの終わり（0～1）</summary>
    public static readonly StyledProperty<double> LoopEndProperty =
        AvaloniaProperty.Register<SampleRegionView, double>(nameof(LoopEnd), 1.0, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>ループするか</summary>
    public static readonly StyledProperty<bool> LoopEnabledProperty =
        AvaloniaProperty.Register<SampleRegionView, bool>(nameof(LoopEnabled));

    /// <summary>つまみの大きさ（つかめる幅の半分）</summary>
    public const double HandleSize = 9;

    /// <summary>波形がないときに出す文字</summary>
    public const string EmptyText = "音がありません";

    private static readonly IBrush WaveBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x3D, 0xA5, 0xF4));
    private static readonly IBrush OutsideBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xA0, 0x00, 0x00, 0x00));
    private static readonly IBrush LoopBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x40, 0x66, 0xFF, 0x66));
    private static readonly IBrush RegionHandleBrush = new ImmutableSolidColorBrush(Colors.Orange);
    private static readonly IBrush LoopHandleBrush = new ImmutableSolidColorBrush(Colors.LightGreen);
    private static readonly IPen RegionPen = new ImmutablePen(new ImmutableSolidColorBrush(Colors.Orange), 1.5);
    private static readonly IPen LoopPen = new ImmutablePen(new ImmutableSolidColorBrush(Colors.LightGreen), 1, new ImmutableDashStyle(new double[] { 2, 2 }, 0));
    private static readonly Cursor SizeCursor = new(StandardCursorType.SizeWestEast);
    private StyledProperty<double>? _dragging;

    static SampleRegionView()
    {
        AffectsRender<SampleRegionView>(PeaksProperty, StartProperty, EndProperty, LoopStartProperty, LoopEndProperty, LoopEnabledProperty);
    }

    /// <summary>波形</summary>
    public float[]? Peaks
    {
        get => GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    /// <summary>開始</summary>
    public double Start
    {
        get => GetValue(StartProperty);
        set => SetValue(StartProperty, value);
    }

    /// <summary>終了</summary>
    public double End
    {
        get => GetValue(EndProperty);
        set => SetValue(EndProperty, value);
    }

    /// <summary>ループの始まり</summary>
    public double LoopStart
    {
        get => GetValue(LoopStartProperty);
        set => SetValue(LoopStartProperty, value);
    }

    /// <summary>ループの終わり</summary>
    public double LoopEnd
    {
        get => GetValue(LoopEndProperty);
        set => SetValue(LoopEndProperty, value);
    }

    /// <summary>ループするか</summary>
    public bool LoopEnabled
    {
        get => GetValue(LoopEnabledProperty);
        set => SetValue(LoopEnabledProperty, value);
    }

    /// <summary>ドラッグ中のつまみ（テスト用。なければ null）</summary>
    internal AvaloniaProperty? Dragging => _dragging;

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.DrawRectangle(Brushes.Black, null, area);
        float[] peaks = Peaks ?? Array.Empty<float>();
        if (peaks.Length == 0 || area.Width <= 0)
        {
            var text = new FormattedText(EmptyText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 12, Brushes.Gray);
            context.DrawText(text, new Point((area.Width - text.Width) / 2, (area.Height - text.Height) / 2));
            return;
        }

        double mid = area.Height / 2;
        double step = area.Width / peaks.Length;
        for (int i = 0; i < peaks.Length; i++)
        {
            double h = Math.Max(1, Math.Clamp(peaks[i], 0f, 1f) * (mid - HandleSize));
            context.DrawRectangle(WaveBrush, null, new Rect(i * step, mid - h, Math.Max(1, step), h * 2));
        }

        double startX = Start * area.Width;
        double endX = End * area.Width;
        context.DrawRectangle(OutsideBrush, null, new Rect(0, 0, Math.Max(0, startX), area.Height));
        context.DrawRectangle(OutsideBrush, null, new Rect(endX, 0, Math.Max(0, area.Width - endX), area.Height));

        if (LoopEnabled)
        {
            double ls = LoopStart * area.Width;
            double le = LoopEnd * area.Width;
            context.DrawRectangle(LoopBrush, null, new Rect(ls, 0, Math.Max(0, le - ls), area.Height));
            DrawMarker(context, ls, area.Height, LoopPen, LoopHandleBrush, top: false);
            DrawMarker(context, le, area.Height, LoopPen, LoopHandleBrush, top: false);
        }

        DrawMarker(context, startX, area.Height, RegionPen, RegionHandleBrush, top: true);
        DrawMarker(context, endX, area.Height, RegionPen, RegionHandleBrush, top: true);
    }

    /// <summary>つかんだつまみ。上半分は開始・終了、下半分（ループ時）はループのつまみを優先する。つかめなければ null。</summary>
    internal StyledProperty<double>? HitTestHandle(Point p)
    {
        double width = Bounds.Width;
        if ((Peaks?.Length ?? 0) == 0 || width <= 0)
        {
            return null;
        }

        var candidates = new List<(StyledProperty<double> Property, double X)>();
        bool lower = p.Y > Bounds.Height / 2;
        if (LoopEnabled && lower)
        {
            candidates.Add((LoopStartProperty, LoopStart * width));
            candidates.Add((LoopEndProperty, LoopEnd * width));
        }

        candidates.Add((StartProperty, Start * width));
        candidates.Add((EndProperty, End * width));
        foreach (var (property, x) in candidates)
        {
            if (Math.Abs(p.X - x) <= HandleSize)
            {
                return property;
            }
        }

        return null;
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        PointerPoint point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragging = HitTestHandle(point.Position);
        if (_dragging is not null)
        {
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point p = e.GetPosition(this);
        if (_dragging is not null && Bounds.Width > 0)
        {
            // 範囲は 0～1 に収める。バインディング先（ViewModel）へも書き戻す
            SetCurrentValue(_dragging, Math.Clamp(p.X / Bounds.Width, 0, 1));
        }
        else
        {
            Cursor = HitTestHandle(p) is null ? null : SizeCursor;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = null;
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = null;
    }

    private static void DrawMarker(DrawingContext context, double x, double height, IPen pen, IBrush handle, bool top)
    {
        context.DrawLine(pen, new Point(x, 0), new Point(x, height));
        double y = top ? 0 : height;
        double tip = top ? HandleSize : height - HandleSize;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(x - HandleSize, y), true);
            g.LineTo(new Point(x + HandleSize, y));
            g.LineTo(new Point(x, tip));
            g.EndFigure(true);
        }

        context.DrawGeometry(handle, null, geometry);
    }
}
