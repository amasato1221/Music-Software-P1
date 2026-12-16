using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Core.Controls;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// 曲全体の波形と再生位置を描く。クリック・ドラッグすると SeekCommand に位置（0～1）を渡す。
/// LoopRangeCommand を渡したときは、ドラッグで A-B の区間を決め（区間の端をつかむとその端を直す）、クリックだけで移動する。
/// </summary>
public sealed class WaveformView : FrameworkElement
{
    /// <summary>波形（区間ごとの最大振幅 0～1）</summary>
    public static readonly DependencyProperty PeaksProperty = DependencyProperty.Register(
        nameof(Peaks), typeof(float[]), typeof(WaveformView),
        new FrameworkPropertyMetadata(Array.Empty<float>(), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>再生位置（0～1）</summary>
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(WaveformView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>シークの命令（引数は 0～1 の double）</summary>
    public static readonly DependencyProperty SeekCommandProperty = DependencyProperty.Register(
        nameof(SeekCommand), typeof(ICommand), typeof(WaveformView));

    /// <summary>A 地点（0～1、なければ NaN）</summary>
    public static readonly DependencyProperty LoopStartProperty = DependencyProperty.Register(
        nameof(LoopStart), typeof(double), typeof(WaveformView),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>B 地点（0～1、なければ NaN）</summary>
    public static readonly DependencyProperty LoopEndProperty = DependencyProperty.Register(
        nameof(LoopEnd), typeof(double), typeof(WaveformView),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>区間を決める命令（引数は <see cref="LoopRange"/>）。null ならドラッグはシークのまま。</summary>
    public static readonly DependencyProperty LoopRangeCommandProperty = DependencyProperty.Register(
        nameof(LoopRangeCommand), typeof(ICommand), typeof(WaveformView));

    private static readonly Brush LoopBrush = ThemeBrushes.AccentSoft;
    private static readonly Pen LoopEdgePen = ThemeBrushes.CreatePen(DawPalette.Accent2, 2);
    private static readonly Brush PlayedBrush = ThemeBrushes.Accent;
    private static readonly Brush RestBrush = ThemeBrushes.Create(DawPalette.TextDim.Mix(DawPalette.Surface, 0.45));
    private static readonly Pen CursorPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private readonly LoopRangeDrag _drag = new();

    /// <summary>波形</summary>
    public float[] Peaks
    {
        get => (float[])GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    /// <summary>再生位置（0～1）</summary>
    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>シークの命令</summary>
    public ICommand? SeekCommand
    {
        get => (ICommand?)GetValue(SeekCommandProperty);
        set => SetValue(SeekCommandProperty, value);
    }

    /// <summary>A 地点（0～1、なければ NaN）</summary>
    public double LoopStart
    {
        get => (double)GetValue(LoopStartProperty);
        set => SetValue(LoopStartProperty, value);
    }

    /// <summary>B 地点（0～1、なければ NaN）</summary>
    public double LoopEnd
    {
        get => (double)GetValue(LoopEndProperty);
        set => SetValue(LoopEndProperty, value);
    }

    /// <summary>区間を決める命令</summary>
    public ICommand? LoopRangeCommand
    {
        get => (ICommand?)GetValue(LoopRangeCommandProperty);
        set => SetValue(LoopRangeCommandProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(ThemeBrushes.LcdBackground, null, area);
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
                dc.DrawRectangle(x < cursorX ? PlayedBrush : RestBrush, null, new Rect(x, mid - h, Math.Max(1, step), h * 2));
            }
        }

        DrawLoop(dc, area);
        dc.DrawLine(CursorPen, new Point(cursorX, 0), new Point(cursorX, area.Height));
    }

    private void DrawLoop(DrawingContext dc, Rect area)
    {
        double start = LoopStart;
        double end = LoopEnd;
        if (!double.IsNaN(start))
        {
            double a = Math.Clamp(start, 0, 1) * area.Width;
            if (!double.IsNaN(end))
            {
                double b = Math.Clamp(end, 0, 1) * area.Width;
                dc.DrawRectangle(LoopBrush, null, new Rect(a, 0, Math.Max(0, b - a), area.Height));
                dc.DrawLine(LoopEdgePen, new Point(b, 0), new Point(b, area.Height));
            }

            dc.DrawLine(LoopEdgePen, new Point(a, 0), new Point(a, area.Height));
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        Point point = e.GetPosition(this);
        if (LoopRangeCommand is null)
        {
            Seek(point);
        }
        else
        {
            _drag.Press(point.X, ActualWidth, LoopStart, LoopEnd);
        }
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point point = e.GetPosition(this);
        if (LoopRangeCommand is not null)
        {
            // 区間の端の上では左右の矢印のカーソルにして、つかめることを知らせる
            Cursor = _drag.Kind is LoopDragKind.MoveStart or LoopDragKind.MoveEnd
                     || LoopRangeDrag.IsOverEdge(point.X, ActualWidth, LoopStart, LoopEnd)
                ? Cursors.SizeWE
                : null;
        }

        if (!IsMouseCaptured)
        {
            return;
        }

        if (LoopRangeCommand is null)
        {
            Seek(point);
        }
        else if (_drag.Move(point.X) is LoopRange range && LoopRangeCommand.CanExecute(range))
        {
            LoopRangeCommand.Execute(range);
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_drag.Release() is double ratio)
        {
            SeekRatio(ratio);
        }

        ReleaseMouseCapture();
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag.Cancel();
    }

    private void Seek(Point point)
    {
        if (ActualWidth <= 0)
        {
            return;
        }

        SeekRatio(Math.Clamp(point.X / ActualWidth, 0, 1));
    }

    private void SeekRatio(double ratio)
    {
        if (SeekCommand?.CanExecute(ratio) == true)
        {
            SeekCommand.Execute(ratio);
        }
    }
}
