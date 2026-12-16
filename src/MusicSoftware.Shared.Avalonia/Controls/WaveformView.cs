using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using MusicSoftware.Core.Controls;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// 曲全体の波形と再生位置を描く（WPF 版と同じ）。クリック・ドラッグすると SeekCommand に位置（0～1）を渡す。
/// LoopRangeCommand を渡したときは、ドラッグで A-B の区間を決め（区間の端をつかむとその端を直す）、クリックだけで移動する。
/// </summary>
public sealed class WaveformView : Control
{
    /// <summary>波形（区間ごとの最大振幅 0～1）</summary>
    public static readonly StyledProperty<float[]?> PeaksProperty =
        AvaloniaProperty.Register<WaveformView, float[]?>(nameof(Peaks), Array.Empty<float>());

    /// <summary>再生位置（0～1）</summary>
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<WaveformView, double>(nameof(Progress));

    /// <summary>シークの命令（引数は 0～1 の double）</summary>
    public static readonly StyledProperty<ICommand?> SeekCommandProperty =
        AvaloniaProperty.Register<WaveformView, ICommand?>(nameof(SeekCommand));

    /// <summary>A 地点（0～1、なければ NaN）</summary>
    public static readonly StyledProperty<double> LoopStartProperty =
        AvaloniaProperty.Register<WaveformView, double>(nameof(LoopStart), double.NaN);

    /// <summary>B 地点（0～1、なければ NaN）</summary>
    public static readonly StyledProperty<double> LoopEndProperty =
        AvaloniaProperty.Register<WaveformView, double>(nameof(LoopEnd), double.NaN);

    /// <summary>区間を決める命令（引数は <see cref="LoopRange"/>）。null ならドラッグはシークのまま。</summary>
    public static readonly StyledProperty<ICommand?> LoopRangeCommandProperty =
        AvaloniaProperty.Register<WaveformView, ICommand?>(nameof(LoopRangeCommand));

    private static readonly IBrush LoopBrush = ThemeBrushes.AccentSoft;
    private static readonly IPen LoopEdgePen = ThemeBrushes.CreatePen(DawPalette.Accent2, 2);
    private static readonly Cursor EdgeCursor = new(StandardCursorType.SizeWestEast);
    private static readonly IBrush PlayedBrush = ThemeBrushes.Accent;
    private static readonly IBrush RestBrush = ThemeBrushes.Create(DawPalette.TextDim.Mix(DawPalette.Surface, 0.45));
    private static readonly IPen CursorPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private readonly LoopRangeDrag _drag = new();
    private bool _seeking;

    static WaveformView()
    {
        AffectsRender<WaveformView>(PeaksProperty, ProgressProperty, LoopStartProperty, LoopEndProperty);
    }

    /// <summary>波形</summary>
    public float[]? Peaks
    {
        get => GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    /// <summary>再生位置（0～1）</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>シークの命令</summary>
    public ICommand? SeekCommand
    {
        get => GetValue(SeekCommandProperty);
        set => SetValue(SeekCommandProperty, value);
    }

    /// <summary>A 地点（0～1、なければ NaN）</summary>
    public double LoopStart
    {
        get => GetValue(LoopStartProperty);
        set => SetValue(LoopStartProperty, value);
    }

    /// <summary>B 地点（0～1、なければ NaN）</summary>
    public double LoopEnd
    {
        get => GetValue(LoopEndProperty);
        set => SetValue(LoopEndProperty, value);
    }

    /// <summary>区間を決める命令</summary>
    public ICommand? LoopRangeCommand
    {
        get => GetValue(LoopRangeCommandProperty);
        set => SetValue(LoopRangeCommandProperty, value);
    }

    /// <summary>横位置を 0～1 の割合にする。幅がないときは null（シークしない）。</summary>
    public static double? RatioAt(double x, double width) =>
        width <= 0 ? null : Math.Clamp(x / width, 0, 1);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.DrawRectangle(ThemeBrushes.LcdBackground, null, area);
        float[] peaks = Peaks ?? Array.Empty<float>();
        double mid = area.Height / 2;
        double cursorX = Math.Clamp(Progress, 0, 1) * area.Width;

        if (peaks.Length > 0 && area.Width > 0)
        {
            double step = area.Width / peaks.Length;
            for (int i = 0; i < peaks.Length; i++)
            {
                double x = i * step;
                double h = Math.Max(1, Math.Clamp(peaks[i], 0f, 1f) * mid);
                context.DrawRectangle(x < cursorX ? PlayedBrush : RestBrush, null, new Rect(x, mid - h, Math.Max(1, step), h * 2));
            }
        }

        DrawLoop(context, area);
        context.DrawLine(CursorPen, new Point(cursorX, 0), new Point(cursorX, area.Height));
    }

    private void DrawLoop(DrawingContext context, Rect area)
    {
        double start = LoopStart;
        double end = LoopEnd;
        if (!double.IsNaN(start))
        {
            double a = Math.Clamp(start, 0, 1) * area.Width;
            if (!double.IsNaN(end))
            {
                double b = Math.Clamp(end, 0, 1) * area.Width;
                context.DrawRectangle(LoopBrush, null, new Rect(a, 0, Math.Max(0, b - a), area.Height));
                context.DrawLine(LoopEdgePen, new Point(b, 0), new Point(b, area.Height));
            }

            context.DrawLine(LoopEdgePen, new Point(a, 0), new Point(a, area.Height));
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

        _seeking = true;
        e.Pointer.Capture(this);
        double x = e.GetPosition(this).X;
        if (LoopRangeCommand is null)
        {
            Seek(x);
        }
        else
        {
            _drag.Press(x, Bounds.Width, LoopStart, LoopEnd);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        double x = e.GetPosition(this).X;
        if (LoopRangeCommand is not null)
        {
            // 区間の端の上では左右の矢印のカーソルにして、つかめることを知らせる
            Cursor = _drag.Kind is LoopDragKind.MoveStart or LoopDragKind.MoveEnd
                     || LoopRangeDrag.IsOverEdge(x, Bounds.Width, LoopStart, LoopEnd)
                ? EdgeCursor
                : null;
        }

        if (!_seeking)
        {
            return;
        }

        if (LoopRangeCommand is null)
        {
            Seek(x);
        }
        else if (_drag.Move(x) is LoopRange range && LoopRangeCommand.CanExecute(range))
        {
            LoopRangeCommand.Execute(range);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _seeking = false;
        if (_drag.Release() is double ratio)
        {
            SeekRatio(ratio);
        }

        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _seeking = false;
        _drag.Cancel();
    }

    private void Seek(double x)
    {
        if (RatioAt(x, Bounds.Width) is double r)
        {
            SeekRatio(r);
        }
    }

    private void SeekRatio(double ratio)
    {
        if (SeekCommand?.CanExecute(ratio) == true)
        {
            SeekCommand.Execute(ratio);
        }
    }
}
