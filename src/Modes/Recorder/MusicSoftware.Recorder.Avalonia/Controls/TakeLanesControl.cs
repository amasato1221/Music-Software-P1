using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Recorder.Comping;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Avalonia.Controls;

/// <summary>
/// テイクフォルダの表示（Avalonia 版。WPF 版の TakeLanesControl と同じ見た目・操作）。
/// いちばん上が完成版、その下にテイクを1本ずつ並べる。
/// テイクのレーンを横にドラッグすると、その区間に AssignCommand（CompRangeRequest）を送る。
/// 幅は画面に合わせて縮むので横スクロールは出ない。
/// </summary>
public sealed class TakeLanesControl : Control
{
    /// <summary>テイクのレーン（TakeLaneViewModel の並び）</summary>
    public static readonly StyledProperty<IEnumerable?> LanesProperty =
        AvaloniaProperty.Register<TakeLanesControl, IEnumerable?>(nameof(Lanes));

    /// <summary>完成版の区間</summary>
    public static readonly StyledProperty<IReadOnlyList<CompSegment>?> SegmentsProperty =
        AvaloniaProperty.Register<TakeLanesControl, IReadOnlyList<CompSegment>?>(nameof(Segments), Array.Empty<CompSegment>());

    /// <summary>完成版の波形</summary>
    public static readonly StyledProperty<float[]?> CompPeaksProperty =
        AvaloniaProperty.Register<TakeLanesControl, float[]?>(nameof(CompPeaks), Array.Empty<float>());

    /// <summary>全体の長さ（フレーム）</summary>
    public static readonly StyledProperty<long> LengthFramesProperty =
        AvaloniaProperty.Register<TakeLanesControl, long>(nameof(LengthFrames));

    /// <summary>1拍のフレーム数（グリッド）</summary>
    public static readonly StyledProperty<long> BeatFramesProperty =
        AvaloniaProperty.Register<TakeLanesControl, long>(nameof(BeatFrames));

    /// <summary>1小節の拍数（グリッド）</summary>
    public static readonly StyledProperty<int> BeatsPerBarProperty =
        AvaloniaProperty.Register<TakeLanesControl, int>(nameof(BeatsPerBar), 4);

    /// <summary>試聴の位置（0～1）</summary>
    public static readonly StyledProperty<double> PlayheadRatioProperty =
        AvaloniaProperty.Register<TakeLanesControl, double>(nameof(PlayheadRatio));

    /// <summary>試聴中のもの（-1 なし、0 完成版、1～ テイク）</summary>
    public static readonly StyledProperty<int> PreviewTakeProperty =
        AvaloniaProperty.Register<TakeLanesControl, int>(nameof(PreviewTake), -1);

    /// <summary>区間を選んだときの命令（引数は CompRangeRequest）</summary>
    public static readonly StyledProperty<ICommand?> AssignCommandProperty =
        AvaloniaProperty.Register<TakeLanesControl, ICommand?>(nameof(AssignCommand));

    /// <summary>レーン名の欄の幅</summary>
    public const double HeaderWidth = 64;

    /// <summary>完成版の行の高さ</summary>
    public const double CompRowHeight = 52;

    /// <summary>テイクの行の高さ</summary>
    public const double RowHeight = 42;

    /// <summary>行の間</summary>
    public const double RowGap = 4;

    /// <summary>幅が決まっていないときの幅</summary>
    public const double FallbackWidth = 400;

    private static readonly ImmutableSolidColorBrush[] TakeBrushes = CreateTakeBrushes();
    private static readonly ImmutableSolidColorBrush[] TakeFillBrushes = TakeBrushes.Select(b => new ImmutableSolidColorBrush(b.Color, 0.25)).ToArray();
    private static readonly IBrush RowBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x20, 0x24, 0x2A));
    private static readonly IBrush UnusedWaveBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x5A, 0x62, 0x6E));
    private static readonly IBrush DragBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF));
    private static readonly IPen BeatPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IPen BarPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IPen PlayheadPen = new ImmutablePen(Brushes.White.ToImmutable(), 1.5);
    private static readonly IPen SegmentPen = new ImmutablePen(Brushes.White.ToImmutable(), 1);

    private INotifyCollectionChanged? _observedLanes;
    private int _dragTake = -1;
    private double _dragStart;
    private double _dragEnd;

    static TakeLanesControl()
    {
        AffectsMeasure<TakeLanesControl>(LanesProperty);
        AffectsRender<TakeLanesControl>(LanesProperty, SegmentsProperty, CompPeaksProperty, LengthFramesProperty, BeatFramesProperty,
            BeatsPerBarProperty, PlayheadRatioProperty, PreviewTakeProperty);
    }

    /// <summary>作成する。</summary>
    public TakeLanesControl()
    {
        Cursor = new Cursor(StandardCursorType.Ibeam);
        ToolTip.SetTip(this, "テイクのレーンを横にドラッグすると、その区間にそのテイクを使います");
    }

    /// <summary>テイクのレーン</summary>
    public IEnumerable? Lanes
    {
        get => GetValue(LanesProperty);
        set => SetValue(LanesProperty, value);
    }

    /// <summary>完成版の区間</summary>
    public IReadOnlyList<CompSegment>? Segments
    {
        get => GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    /// <summary>完成版の波形</summary>
    public float[]? CompPeaks
    {
        get => GetValue(CompPeaksProperty);
        set => SetValue(CompPeaksProperty, value);
    }

    /// <summary>全体の長さ（フレーム）</summary>
    public long LengthFrames
    {
        get => GetValue(LengthFramesProperty);
        set => SetValue(LengthFramesProperty, value);
    }

    /// <summary>1拍のフレーム数</summary>
    public long BeatFrames
    {
        get => GetValue(BeatFramesProperty);
        set => SetValue(BeatFramesProperty, value);
    }

    /// <summary>1小節の拍数</summary>
    public int BeatsPerBar
    {
        get => GetValue(BeatsPerBarProperty);
        set => SetValue(BeatsPerBarProperty, value);
    }

    /// <summary>試聴の位置（0～1）</summary>
    public double PlayheadRatio
    {
        get => GetValue(PlayheadRatioProperty);
        set => SetValue(PlayheadRatioProperty, value);
    }

    /// <summary>試聴中のもの</summary>
    public int PreviewTake
    {
        get => GetValue(PreviewTakeProperty);
        set => SetValue(PreviewTakeProperty, value);
    }

    /// <summary>区間を選んだときの命令</summary>
    public ICommand? AssignCommand
    {
        get => GetValue(AssignCommandProperty);
        set => SetValue(AssignCommandProperty, value);
    }

    /// <summary>ドラッグ中のテイク（なければ -1）</summary>
    public int DragTake => _dragTake;

    /// <summary>テイクの色（完成版の区間もこの色で塗る）</summary>
    public static IBrush BrushFor(int take) => TakeBrushes[(Math.Max(1, take) - 1) % TakeBrushes.Length];

    /// <summary>テイクの行で、そのテイクを使う区間を塗る薄い色</summary>
    public static IBrush FillBrushFor(int take) => TakeFillBrushes[(Math.Max(1, take) - 1) % TakeFillBrushes.Length];

    /// <summary>行の数から必要な高さを求める。</summary>
    public static double HeightFor(int laneCount) => CompRowHeight + (laneCount * (RowHeight + RowGap)) + RowGap;

    /// <summary>完成版の区間から、あるフレームで使うテイクを求める（区間がなければ 1）。</summary>
    public static int TakeAt(IReadOnlyList<CompSegment> segments, long frame)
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

    /// <summary>区間を行の中の四角にする（長さ 0 以下なら空）。</summary>
    public static Rect SegmentRect(CompSegment s, Rect row, long length)
    {
        if (length <= 0)
        {
            return default;
        }

        double x1 = row.X + (s.StartFrame / (double)length * row.Width);
        double x2 = row.X + (s.EndFrame / (double)length * row.Width);
        return new Rect(x1, row.Y, Math.Max(1, x2 - x1), row.Height);
    }

    /// <summary>y の位置にあるテイクの番号（完成版の行・行の外は -1）。</summary>
    public int TakeAtY(double y)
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

    /// <summary>x の位置を波形の幅に対する割合（0～1）にする。</summary>
    public double RatioAtX(double x) => Math.Clamp((x - HeaderWidth) / Math.Max(1, Bounds.Width - HeaderWidth), 0, 1);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? FallbackWidth : availableSize.Width;
        return new Size(width, HeightFor(LaneList().Count));
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        Size size = Bounds.Size;
        context.FillRectangle(Brushes.Transparent, new Rect(size));
        double waveWidth = Math.Max(1, size.Width - HeaderWidth);
        List<TakeLaneViewModel> lanes = LaneList();
        IReadOnlyList<CompSegment> segments = Segments ?? Array.Empty<CompSegment>();
        long length = LengthFrames;

        // 完成版の行
        var compRect = new Rect(HeaderWidth, 0, waveWidth, CompRowHeight);
        context.FillRectangle(RowBrush, compRect);
        DrawLabel(context, "完成版", 0, CompRowHeight, bold: true);
        foreach (CompSegment s in segments)
        {
            Rect r = SegmentRect(s, compRect, length);
            context.FillRectangle(BrushFor(s.Take), new Rect(r.X, r.Y, r.Width, 6));
            if (r.Width > 24)
            {
                FormattedText text = MakeText("T" + s.Take.ToString(CultureInfo.InvariantCulture), 10, false);
                context.DrawText(text, new Point(r.X + 3, r.Y + 7));
            }

            context.DrawLine(SegmentPen, new Point(r.X, compRect.Top), new Point(r.X, compRect.Bottom));
        }

        DrawWave(context, CompPeaks ?? Array.Empty<float>(), compRect, segments, length, takeFilter: null);

        // テイクの行
        for (int i = 0; i < lanes.Count; i++)
        {
            TakeLaneViewModel lane = lanes[i];
            double top = CompRowHeight + RowGap + (i * (RowHeight + RowGap));
            var rect = new Rect(HeaderWidth, top, waveWidth, RowHeight);
            context.FillRectangle(RowBrush, rect);
            DrawLabel(context, lane.Name, top, RowHeight, bold: lane.IsUsed);
            foreach (CompSegment s in segments)
            {
                if (s.Take == lane.Take)
                {
                    context.FillRectangle(FillBrushFor(lane.Take), SegmentRect(s, rect, length));
                }
            }

            DrawWave(context, lane.Peaks, rect, segments, length, lane.Take);
            if (_dragTake == lane.Take)
            {
                double x1 = HeaderWidth + (Math.Min(_dragStart, _dragEnd) * waveWidth);
                double x2 = HeaderWidth + (Math.Max(_dragStart, _dragEnd) * waveWidth);
                context.FillRectangle(DragBrush, new Rect(x1, top, Math.Max(1, x2 - x1), RowHeight));
            }
        }

        DrawGrid(context, waveWidth, length, size.Height);
        if (PreviewTake >= 0)
        {
            double x = HeaderWidth + (Math.Clamp(PlayheadRatio, 0, 1) * waveWidth);
            context.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, size.Height));
        }
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Point p = e.GetPosition(this);
        if (BeginDrag(p.X, p.Y))
        {
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        UpdateDrag(e.GetPosition(this).X);
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (EndDrag(e.GetPosition(this).X))
        {
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        CancelDrag();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LanesProperty)
        {
            if (_observedLanes is not null)
            {
                _observedLanes.CollectionChanged -= OnLanesCollectionChanged;
            }

            _observedLanes = change.NewValue as INotifyCollectionChanged;
            if (_observedLanes is not null)
            {
                _observedLanes.CollectionChanged += OnLanesCollectionChanged;
            }
        }
    }

    /// <summary>ドラッグを始める（テイクの行の波形の上のときだけ）。始めたら true。</summary>
    internal bool BeginDrag(double x, double y)
    {
        int take = TakeAtY(y);
        if (take <= 0 || x < HeaderWidth)
        {
            return false;
        }

        _dragTake = take;
        _dragStart = _dragEnd = RatioAtX(x);
        InvalidateVisual();
        return true;
    }

    /// <summary>ドラッグ中なら選んでいる範囲を広げる。</summary>
    internal void UpdateDrag(double x)
    {
        if (_dragTake <= 0)
        {
            return;
        }

        _dragEnd = RatioAtX(x);
        InvalidateVisual();
    }

    /// <summary>ドラッグを終えて区間を送る。ドラッグ中だったら true。</summary>
    internal bool EndDrag(double x)
    {
        if (_dragTake <= 0)
        {
            return false;
        }

        var request = new CompRangeRequest(_dragTake, _dragStart, RatioAtX(x));
        _dragTake = -1;
        InvalidateVisual();
        if (AssignCommand?.CanExecute(request) == true)
        {
            AssignCommand.Execute(request);
        }

        return true;
    }

    /// <summary>ドラッグをやめる（マウスの捕まえが外れたとき）。</summary>
    internal void CancelDrag()
    {
        if (_dragTake > 0)
        {
            _dragTake = -1;
            InvalidateVisual();
        }
    }

    private void OnLanesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    private List<TakeLaneViewModel> LaneList() => Lanes?.OfType<TakeLaneViewModel>().ToList() ?? new List<TakeLaneViewModel>();

    private static void DrawWave(DrawingContext context, float[] peaks, Rect rect, IReadOnlyList<CompSegment> segments, long length, int? takeFilter)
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
            IBrush brush = takeFilter is null || take == takeFilter ? BrushFor(take) : UnusedWaveBrush;
            context.FillRectangle(brush, new Rect(rect.X + (i * step), mid - h, Math.Max(1, step), h * 2));
        }
    }

    private void DrawGrid(DrawingContext context, double waveWidth, long length, double height)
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
            context.DrawLine(b % beatsPerBar == 0 ? BarPen : BeatPen, new Point(x, 0), new Point(x, height));
        }
    }

    private static void DrawLabel(DrawingContext context, string text, double top, double height, bool bold)
    {
        FormattedText formatted = MakeText(text, 12, bold);
        formatted.MaxTextWidth = HeaderWidth - 4;
        formatted.Trimming = TextTrimming.CharacterEllipsis;
        formatted.MaxLineCount = 1;
        context.DrawText(formatted, new Point(2, top + ((height - formatted.Height) / 2)));
    }

    private static FormattedText MakeText(string text, double size, bool bold) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal),
            size, Brushes.White);

    private static ImmutableSolidColorBrush[] CreateTakeBrushes()
    {
        Color[] colors =
        [
            Color.FromRgb(0x3D, 0xA5, 0xF4), Color.FromRgb(0xF4, 0x8F, 0x3D), Color.FromRgb(0x5C, 0xC8, 0x6B), Color.FromRgb(0xE0, 0x5C, 0xC0),
            Color.FromRgb(0xF4, 0xD0, 0x3D), Color.FromRgb(0x9A, 0x7C, 0xF4), Color.FromRgb(0x3D, 0xE0, 0xD8), Color.FromRgb(0xF4, 0x5C, 0x5C),
        ];
        return colors.Select(c => new ImmutableSolidColorBrush(c)).ToArray();
    }
}
