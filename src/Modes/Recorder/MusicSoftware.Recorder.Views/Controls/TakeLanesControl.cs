using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Recorder.Comping;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Views.Controls;

/// <summary>
/// テイクフォルダの表示。いちばん上が完成版、その下にテイクを1本ずつ並べる。
/// テイクのレーンを横にドラッグすると、その区間に AssignCommand（CompRangeRequest）を送る。
/// 幅は画面に合わせて縮むので横スクロールは出ない。
/// </summary>
public sealed class TakeLanesControl : FrameworkElement
{
    /// <summary>テイクのレーン（TakeLaneViewModel の並び）</summary>
    public static readonly DependencyProperty LanesProperty = DependencyProperty.Register(
        nameof(Lanes), typeof(IEnumerable), typeof(TakeLanesControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, OnLanesChanged));

    /// <summary>完成版の区間</summary>
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IReadOnlyList<CompSegment>), typeof(TakeLanesControl),
        new FrameworkPropertyMetadata(Array.Empty<CompSegment>(), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>完成版の波形</summary>
    public static readonly DependencyProperty CompPeaksProperty = DependencyProperty.Register(
        nameof(CompPeaks), typeof(float[]), typeof(TakeLanesControl),
        new FrameworkPropertyMetadata(Array.Empty<float>(), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>全体の長さ（フレーム）</summary>
    public static readonly DependencyProperty LengthFramesProperty = DependencyProperty.Register(
        nameof(LengthFrames), typeof(long), typeof(TakeLanesControl),
        new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>1拍のフレーム数（グリッド）</summary>
    public static readonly DependencyProperty BeatFramesProperty = DependencyProperty.Register(
        nameof(BeatFrames), typeof(long), typeof(TakeLanesControl),
        new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>1小節の拍数（グリッド）</summary>
    public static readonly DependencyProperty BeatsPerBarProperty = DependencyProperty.Register(
        nameof(BeatsPerBar), typeof(int), typeof(TakeLanesControl),
        new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>試聴の位置（0～1）</summary>
    public static readonly DependencyProperty PlayheadRatioProperty = DependencyProperty.Register(
        nameof(PlayheadRatio), typeof(double), typeof(TakeLanesControl),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>試聴中のもの（-1 なし、0 完成版、1～ テイク）</summary>
    public static readonly DependencyProperty PreviewTakeProperty = DependencyProperty.Register(
        nameof(PreviewTake), typeof(int), typeof(TakeLanesControl),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>区間を選んだときの命令（引数は CompRangeRequest）</summary>
    public static readonly DependencyProperty AssignCommandProperty = DependencyProperty.Register(
        nameof(AssignCommand), typeof(ICommand), typeof(TakeLanesControl));

    private const double HeaderWidth = 64;
    private const double CompRowHeight = 52;
    private const double RowHeight = 42;
    private const double RowGap = 4;

    private static readonly Brush[] TakeBrushes = CreateTakeBrushes();
    private static readonly Brush RowBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x20, 0x24, 0x2A)));
    private static readonly Brush UnusedWaveBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x5A, 0x62, 0x6E)));
    private static readonly Brush DragBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)));
    private static readonly Pen BeatPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1));
    private static readonly Pen BarPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), 1));
    private static readonly Pen PlayheadPen = Freeze(new Pen(Brushes.White, 1.5));
    private static readonly Pen SegmentPen = Freeze(new Pen(Brushes.White, 1));

    private int _dragTake = -1;
    private double _dragStart;
    private double _dragEnd;

    /// <summary>作成する。</summary>
    public TakeLanesControl()
    {
        Cursor = Cursors.IBeam;
        ToolTip = "テイクのレーンを横にドラッグすると、その区間にそのテイクを使います";
    }

    /// <summary>テイクのレーン</summary>
    public IEnumerable? Lanes
    {
        get => (IEnumerable?)GetValue(LanesProperty);
        set => SetValue(LanesProperty, value);
    }

    /// <summary>完成版の区間</summary>
    public IReadOnlyList<CompSegment> Segments
    {
        get => (IReadOnlyList<CompSegment>)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    /// <summary>完成版の波形</summary>
    public float[] CompPeaks
    {
        get => (float[])GetValue(CompPeaksProperty);
        set => SetValue(CompPeaksProperty, value);
    }

    /// <summary>全体の長さ（フレーム）</summary>
    public long LengthFrames
    {
        get => (long)GetValue(LengthFramesProperty);
        set => SetValue(LengthFramesProperty, value);
    }

    /// <summary>1拍のフレーム数</summary>
    public long BeatFrames
    {
        get => (long)GetValue(BeatFramesProperty);
        set => SetValue(BeatFramesProperty, value);
    }

    /// <summary>1小節の拍数</summary>
    public int BeatsPerBar
    {
        get => (int)GetValue(BeatsPerBarProperty);
        set => SetValue(BeatsPerBarProperty, value);
    }

    /// <summary>試聴の位置（0～1）</summary>
    public double PlayheadRatio
    {
        get => (double)GetValue(PlayheadRatioProperty);
        set => SetValue(PlayheadRatioProperty, value);
    }

    /// <summary>試聴中のもの</summary>
    public int PreviewTake
    {
        get => (int)GetValue(PreviewTakeProperty);
        set => SetValue(PreviewTakeProperty, value);
    }

    /// <summary>区間を選んだときの命令</summary>
    public ICommand? AssignCommand
    {
        get => (ICommand?)GetValue(AssignCommandProperty);
        set => SetValue(AssignCommandProperty, value);
    }

    /// <summary>テイクの色（完成版の区間もこの色で塗る）</summary>
    public static Brush BrushFor(int take) => TakeBrushes[(Math.Max(1, take) - 1) % TakeBrushes.Length];

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        int count = LaneList().Count;
        double width = double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width;
        return new Size(width, CompRowHeight + (count * (RowHeight + RowGap)) + RowGap);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        double width = RenderSize.Width;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        double waveWidth = Math.Max(1, width - HeaderWidth);
        List<TakeLaneViewModel> lanes = LaneList();
        IReadOnlyList<CompSegment> segments = Segments ?? Array.Empty<CompSegment>();
        long length = LengthFrames;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // 完成版の行
        var compRect = new Rect(HeaderWidth, 0, waveWidth, CompRowHeight);
        dc.DrawRectangle(RowBrush, null, compRect);
        DrawLabel(dc, "完成版", 0, CompRowHeight, dpi, bold: true);
        foreach (CompSegment s in segments)
        {
            Rect r = SegmentRect(s, compRect, length);
            dc.DrawRectangle(BrushFor(s.Take), null, new Rect(r.X, r.Y, r.Width, 6));
            if (r.Width > 24)
            {
                var text = MakeText("T" + s.Take.ToString(CultureInfo.InvariantCulture), dpi, 10, false);
                dc.DrawText(text, new Point(r.X + 3, r.Y + 7));
            }

            dc.DrawLine(SegmentPen, new Point(r.X, compRect.Top), new Point(r.X, compRect.Bottom));
        }

        DrawWave(dc, CompPeaks ?? Array.Empty<float>(), compRect, segments, length, takeFilter: null);

        // テイクの行
        for (int i = 0; i < lanes.Count; i++)
        {
            TakeLaneViewModel lane = lanes[i];
            double top = CompRowHeight + RowGap + (i * (RowHeight + RowGap));
            var rect = new Rect(HeaderWidth, top, waveWidth, RowHeight);
            dc.DrawRectangle(RowBrush, null, rect);
            DrawLabel(dc, lane.Name, top, RowHeight, dpi, bold: lane.IsUsed);
            foreach (CompSegment s in segments.Where(s => s.Take == lane.Take))
            {
                Rect r = SegmentRect(s, rect, length);
                Brush b = BrushFor(lane.Take).Clone();
                b.Opacity = 0.25;
                dc.DrawRectangle(b, null, r);
            }

            DrawWave(dc, lane.Peaks, rect, segments, length, lane.Take);
            if (_dragTake == lane.Take)
            {
                double x1 = HeaderWidth + (Math.Min(_dragStart, _dragEnd) * waveWidth);
                double x2 = HeaderWidth + (Math.Max(_dragStart, _dragEnd) * waveWidth);
                dc.DrawRectangle(DragBrush, null, new Rect(x1, top, Math.Max(1, x2 - x1), RowHeight));
            }
        }

        DrawGrid(dc, waveWidth, length);
        if (PreviewTake >= 0)
        {
            double x = HeaderWidth + (Math.Clamp(PlayheadRatio, 0, 1) * waveWidth);
            dc.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, RenderSize.Height));
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Point p = e.GetPosition(this);
        int take = TakeAtY(p.Y);
        if (take <= 0 || p.X < HeaderWidth)
        {
            return;
        }

        _dragTake = take;
        _dragStart = _dragEnd = RatioAtX(p.X);
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragTake <= 0)
        {
            return;
        }

        _dragEnd = RatioAtX(e.GetPosition(this).X);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragTake <= 0)
        {
            return;
        }

        var request = new CompRangeRequest(_dragTake, _dragStart, RatioAtX(e.GetPosition(this).X));
        _dragTake = -1;
        ReleaseMouseCapture();
        InvalidateVisual();
        if (AssignCommand?.CanExecute(request) == true)
        {
            AssignCommand.Execute(request);
        }

        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragTake > 0)
        {
            _dragTake = -1;
            InvalidateVisual();
        }
    }

    private static void OnLanesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (TakeLanesControl)d;
        if (e.OldValue is INotifyCollectionChanged oldList)
        {
            oldList.CollectionChanged -= control.OnLanesCollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newList)
        {
            newList.CollectionChanged += control.OnLanesCollectionChanged;
        }
    }

    private void OnLanesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    private List<TakeLaneViewModel> LaneList() => Lanes?.OfType<TakeLaneViewModel>().ToList() ?? new List<TakeLaneViewModel>();

    private int TakeAtY(double y)
    {
        double rel = y - CompRowHeight - RowGap;
        if (rel < 0)
        {
            return -1;
        }

        int index = (int)(rel / (RowHeight + RowGap));
        List<TakeLaneViewModel> lanes = LaneList();
        return index < lanes.Count ? lanes[index].Take : -1;
    }

    private double RatioAtX(double x) => Math.Clamp((x - HeaderWidth) / Math.Max(1, RenderSize.Width - HeaderWidth), 0, 1);

    private static Rect SegmentRect(CompSegment s, Rect row, long length)
    {
        if (length <= 0)
        {
            return Rect.Empty;
        }

        double x1 = row.X + (s.StartFrame / (double)length * row.Width);
        double x2 = row.X + (s.EndFrame / (double)length * row.Width);
        return new Rect(x1, row.Y, Math.Max(1, x2 - x1), row.Height);
    }

    private static void DrawWave(DrawingContext dc, float[] peaks, Rect rect, IReadOnlyList<CompSegment> segments, long length, int? takeFilter)
    {
        if (peaks.Length == 0 || rect.Width <= 0)
        {
            return;
        }

        double mid = rect.Y + (rect.Height / 2);
        double half = (rect.Height / 2) - 2;
        double step = rect.Width / peaks.Length;
        for (int i = 0; i < peaks.Length; i++)
        {
            double h = Math.Max(0.5, peaks[i] * half);
            long frame = length * i / peaks.Length;
            int take = TakeAt(segments, frame);
            Brush brush = takeFilter is null ? BrushFor(take) : take == takeFilter ? BrushFor(take) : UnusedWaveBrush;
            dc.DrawRectangle(brush, null, new Rect(rect.X + (i * step), mid - h, Math.Max(1, step), h * 2));
        }
    }

    private static int TakeAt(IReadOnlyList<CompSegment> segments, long frame)
    {
        foreach (CompSegment s in segments)
        {
            if (frame < s.EndFrame)
            {
                return s.Take;
            }
        }

        return segments.Count > 0 ? segments[^1].Take : 1;
    }

    private void DrawGrid(DrawingContext dc, double waveWidth, long length)
    {
        long beat = BeatFrames;
        if (beat <= 0 || length <= 0)
        {
            return;
        }

        int beatsPerBar = Math.Max(1, BeatsPerBar);
        long count = length / beat;
        for (long b = 1; b < count; b++)
        {
            double x = HeaderWidth + (b * beat / (double)length * waveWidth);
            dc.DrawLine(b % beatsPerBar == 0 ? BarPen : BeatPen, new Point(x, 0), new Point(x, RenderSize.Height));
        }
    }

    private void DrawLabel(DrawingContext dc, string text, double top, double height, double dpi, bool bold)
    {
        FormattedText formatted = MakeText(text, dpi, 12, bold);
        formatted.MaxTextWidth = HeaderWidth - 4;
        dc.DrawText(formatted, new Point(2, top + ((height - formatted.Height) / 2)));
    }

    private FormattedText MakeText(string text, double dpi, double size, bool bold) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            size, Brushes.White, dpi)
        {
            Trimming = TextTrimming.CharacterEllipsis,
        };

    private static Brush[] CreateTakeBrushes()
    {
        Color[] colors =
        [
            Color.FromRgb(0x3D, 0xA5, 0xF4), Color.FromRgb(0xF4, 0x8F, 0x3D), Color.FromRgb(0x5C, 0xC8, 0x6B), Color.FromRgb(0xE0, 0x5C, 0xC0),
            Color.FromRgb(0xF4, 0xD0, 0x3D), Color.FromRgb(0x9A, 0x7C, 0xF4), Color.FromRgb(0x3D, 0xE0, 0xD8), Color.FromRgb(0xF4, 0x5C, 0x5C),
        ];
        return colors.Select(c => (Brush)Freeze(new SolidColorBrush(c))).ToArray();
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
