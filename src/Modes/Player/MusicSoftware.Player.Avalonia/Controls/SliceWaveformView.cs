using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Player.Separation.Slicing;

namespace MusicSoftware.Player.Avalonia.Controls;

/// <summary>
/// 切り出す音の波形（前後を含む）と範囲を描き、開始・終了の線をドラッグして範囲を直せるようにする（WPF 版と同じ見た目）。
/// 計算は <see cref="SampleSlicerViewModel"/> が行い、ここでは描くこととマウスの受け渡しだけをする。
/// </summary>
public sealed class SliceWaveformView : Control
{
    /// <summary>画面の状態</summary>
    public static readonly StyledProperty<SampleSlicerViewModel?> ViewModelProperty =
        AvaloniaProperty.Register<SliceWaveformView, SampleSlicerViewModel?>(nameof(ViewModel));

    private static readonly IBrush Back = new ImmutableSolidColorBrush(Color.FromRgb(0x1A, 0x1F, 0x26));
    private static readonly IBrush Region = new ImmutableSolidColorBrush(Color.FromArgb(0x50, 0x4F, 0x9D, 0xDE));
    private static readonly IPen WavePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x9F, 0xC8, 0xEA)), 1);
    private static readonly IPen EdgePen = new ImmutablePen(Brushes.White, 2);

    private bool _dragging;

    static SliceWaveformView()
    {
        AffectsRender<SliceWaveformView>(ViewModelProperty);
    }

    /// <summary>作成する。</summary>
    public SliceWaveformView()
    {
        // 端をつかめることが分かるよう、左右の矢印にする
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    /// <summary>画面の状態</summary>
    public SampleSlicerViewModel? ViewModel
    {
        get => GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        double width = Bounds.Width, height = Bounds.Height;
        context.DrawRectangle(Back, null, new Rect(0, 0, width, height));
        if (ViewModel is not { } vm || vm.SelectedCandidate is not { } c)
        {
            return;
        }

        double start = vm.XAt(c.StartSeconds, width);
        double end = vm.XAt(c.EndSeconds, width);
        context.DrawRectangle(Region, null, new Rect(start, 0, Math.Max(0, end - start), height));

        IReadOnlyList<(float Min, float Max)> wave = vm.GetWaveform((int)width);
        double middle = height / 2;
        for (int x = 0; x < wave.Count; x++)
        {
            context.DrawLine(WavePen, new Point(x + 0.5, middle - wave[x].Max * middle), new Point(x + 0.5, middle - wave[x].Min * middle + 0.5));
        }

        context.DrawLine(EdgePen, new Point(start, 0), new Point(start, height));
        context.DrawLine(EdgePen, new Point(end, 0), new Point(end, height));
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewModelProperty)
        {
            if (change.OldValue is SampleSlicerViewModel old)
            {
                old.WaveformChanged -= OnWaveformChanged;
            }

            if (change.NewValue is SampleSlicerViewModel vm)
            {
                vm.WaveformChanged += OnWaveformChanged;
            }
        }
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            && ViewModel?.BeginDrag(e.GetPosition(this).X, Bounds.Width) is SliceEdge.Start or SliceEdge.End)
        {
            _dragging = true;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging)
        {
            ViewModel?.DragTo(e.GetPosition(this).X, Bounds.Width);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            _dragging = false;
            e.Pointer.Capture(null);
            ViewModel?.EndDrag();
        }
    }

    private void OnWaveformChanged(object? sender, EventArgs e) => InvalidateVisual();
}
