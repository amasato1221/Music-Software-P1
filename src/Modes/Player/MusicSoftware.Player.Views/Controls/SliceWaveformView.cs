using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Player.Separation.Slicing;

namespace MusicSoftware.Player.Views.Controls;

/// <summary>
/// 切り出す音の波形（前後を含む）と範囲を描き、開始・終了の線をドラッグして範囲を直せるようにする。
/// 計算は <see cref="SampleSlicerViewModel"/> が行い、ここでは描くこととマウスの受け渡しだけをする。
/// </summary>
public sealed class SliceWaveformView : FrameworkElement
{
    /// <summary>画面の状態</summary>
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(SampleSlicerViewModel), typeof(SliceWaveformView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnViewModelChanged));

    private static readonly Brush Back = Frozen(new SolidColorBrush(Color.FromRgb(0x1A, 0x1F, 0x26)));
    private static readonly Brush Region = Frozen(new SolidColorBrush(Color.FromArgb(0x50, 0x4F, 0x9D, 0xDE)));
    private static readonly Pen WavePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x9F, 0xC8, 0xEA)), 1));
    private static readonly Pen EdgePen = Frozen(new Pen(Brushes.White, 2));

    /// <summary>画面の状態</summary>
    public SampleSlicerViewModel? ViewModel
    {
        get => (SampleSlicerViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        dc.DrawRectangle(Back, null, new Rect(0, 0, width, height));
        if (ViewModel is not { } vm || vm.SelectedCandidate is not { } c)
        {
            return;
        }

        double start = vm.XAt(c.StartSeconds, width);
        double end = vm.XAt(c.EndSeconds, width);
        dc.DrawRectangle(Region, null, new Rect(start, 0, Math.Max(0, end - start), height));

        IReadOnlyList<(float Min, float Max)> wave = vm.GetWaveform((int)width);
        double middle = height / 2;
        for (int x = 0; x < wave.Count; x++)
        {
            dc.DrawLine(WavePen, new Point(x + 0.5, middle - wave[x].Max * middle), new Point(x + 0.5, middle - wave[x].Min * middle + 0.5));
        }

        dc.DrawLine(EdgePen, new Point(start, 0), new Point(start, height));
        dc.DrawLine(EdgePen, new Point(end, 0), new Point(end, height));
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (ViewModel?.BeginDrag(e.GetPosition(this).X, ActualWidth) is SliceEdge.Start or SliceEdge.End)
        {
            CaptureMouse();
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured)
        {
            ViewModel?.DragTo(e.GetPosition(this).X, ActualWidth);
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
            ViewModel?.EndDrag();
        }
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (SliceWaveformView)d;
        if (e.OldValue is SampleSlicerViewModel old)
        {
            old.WaveformChanged -= view.OnWaveformChanged;
        }

        if (e.NewValue is SampleSlicerViewModel vm)
        {
            vm.WaveformChanged += view.OnWaveformChanged;
        }
    }

    private void OnWaveformChanged(object? sender, EventArgs e) => InvalidateVisual();

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
