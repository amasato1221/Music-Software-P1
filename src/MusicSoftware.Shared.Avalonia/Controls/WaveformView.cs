using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// 曲全体の波形と再生位置を描く（WPF 版と同じ）。クリック・ドラッグすると SeekCommand に位置（0～1）を渡す。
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

    private static readonly IBrush PlayedBrush = ThemeBrushes.Accent;
    private static readonly IBrush RestBrush = ThemeBrushes.Create(DawPalette.TextDim.Mix(DawPalette.Surface, 0.45));
    private static readonly IPen CursorPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private bool _seeking;

    static WaveformView()
    {
        AffectsRender<WaveformView>(PeaksProperty, ProgressProperty);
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

        context.DrawLine(CursorPen, new Point(cursorX, 0), new Point(cursorX, area.Height));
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
        Seek(e.GetPosition(this).X);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_seeking)
        {
            Seek(e.GetPosition(this).X);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _seeking = false;
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _seeking = false;
    }

    private void Seek(double x)
    {
        double? ratio = RatioAt(x, Bounds.Width);
        if (ratio is double r && SeekCommand?.CanExecute(r) == true)
        {
            SeekCommand.Execute(r);
        }
    }
}
