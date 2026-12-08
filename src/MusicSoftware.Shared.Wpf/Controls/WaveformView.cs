using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// 曲全体の波形と再生位置を描く。クリック・ドラッグすると SeekCommand に位置（0～1）を渡す。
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

    private static readonly Brush PlayedBrush = ThemeBrushes.Accent;
    private static readonly Brush RestBrush = ThemeBrushes.Create(DawPalette.TextDim.Mix(DawPalette.Surface, 0.45));
    private static readonly Pen CursorPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);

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

        dc.DrawLine(CursorPen, new Point(cursorX, 0), new Point(cursorX, area.Height));
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        Seek(e.GetPosition(this));
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured)
        {
            Seek(e.GetPosition(this));
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    private void Seek(Point point)
    {
        if (ActualWidth <= 0)
        {
            return;
        }

        double ratio = Math.Clamp(point.X / ActualWidth, 0, 1);
        if (SeekCommand?.CanExecute(ratio) == true)
        {
            SeekCommand.Execute(ratio);
        }
    }
}
