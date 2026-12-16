using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Timing;

namespace MusicSoftware.AudioEdit.Views.Timing;

/// <summary>
/// タイミング編集の波形。表示範囲の波形・拍のグリッド・打点の印を描き、印のドラッグで動かす。
/// 操作：印をドラッグで移動（Ctrl+クリックで複数選択）、何もない所をダブルクリックで印を足す、
/// ホイールで拡大縮小、Shift+ホイールで左右に移動、Delete で選んだ印を消す、←→ で選んだ印を 5ms ずつ動かす。
/// 横スクロールバーは使わない。
/// </summary>
public sealed class TimingEditorView : FrameworkElement
{
    /// <summary>ページの ViewModel</summary>
    public static readonly DependencyProperty PageProperty = DependencyProperty.Register(
        nameof(Page), typeof(TimingPageViewModel), typeof(TimingEditorView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnPageChanged));

    private const double HitPixels = 6;

    private static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1C)));
    private static readonly Brush WaveBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0x6A, 0x78)));
    private static readonly Pen BeatPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0x9A, 0xA4, 0xB0)), 1));
    private static readonly Pen SubPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0x9A, 0xA4, 0xB0)), 1));
    private static readonly Pen MarkerPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x3D, 0xA5, 0xF4)), 1.5));
    private static readonly Pen MovedPen = Freeze(new Pen(Brushes.Orange, 1.5));
    private static readonly Pen SelectedPen = Freeze(new Pen(Brushes.White, 2.5));
    private static readonly Pen OriginPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xA5, 0x00)), 1) { DashStyle = DashStyles.Dash });
    private static readonly Typeface LabelFace = new("Segoe UI");

    private int _dragIndex = -1;
    private TimingPageViewModel? _dragPage;

    /// <summary>作成する。</summary>
    public TimingEditorView()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        Cursor = Cursors.Arrow;
    }

    /// <summary>ページの ViewModel</summary>
    public TimingPageViewModel? Page
    {
        get => (TimingPageViewModel?)GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(Background, null, area);
        TimingPageViewModel? page = Page;
        AudioClip? clip = page?.Clip;
        if (page is null || clip is null || area.Width < 2 || page.ViewEnd <= page.ViewStart)
        {
            return;
        }

        int width = (int)area.Width;
        double mid = area.Height / 2;

        // 波形（元の音）
        float[] peaks = clip.ComputePeaks(page.ViewStart, page.ViewEnd, width);
        var wave = new StreamGeometry();
        using (StreamGeometryContext g = wave.Open())
        {
            for (int x = 0; x < peaks.Length; x++)
            {
                double h = Math.Max(0.5, peaks[x] * (mid - 4));
                g.BeginFigure(new Point(x, mid - h), false, false);
                g.LineTo(new Point(x, mid + h), true, false);
            }
        }

        wave.Freeze();
        dc.DrawGeometry(null, new Pen(WaveBrush, 1), wave);

        DrawGrid(dc, page, area);

        // 印：動かしたものは元の位置（点線）と動かした先（オレンジ）を結ぶ
        IReadOnlyCollection<int> selected = page.SelectedIndices;
        for (int i = 0; i < page.Markers.Count; i++)
        {
            TimingMarker m = page.Markers[i];
            double xt = ToX(m.TargetFrame);
            if (m.IsMoved)
            {
                double xs = ToX(m.SourceFrame);
                dc.DrawLine(OriginPen, new Point(xs, 0), new Point(xs, area.Height));
                dc.DrawLine(OriginPen, new Point(xs, 8), new Point(xt, 8));
            }

            Pen pen = selected.Contains(i) ? SelectedPen : m.IsMoved ? MovedPen : MarkerPen;
            dc.DrawLine(pen, new Point(xt, 0), new Point(xt, area.Height));
            dc.DrawRectangle(pen.Brush, null, new Rect(xt - 3, 0, 6, 6));
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        TimingPageViewModel? page = Page;
        if (page?.Clip is null)
        {
            return;
        }

        double x = e.GetPosition(this).X;
        int hit = HitTest(page, x);
        bool additive = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (e.ClickCount == 2 && hit < 0)
        {
            page.AddMarker(ToFrame(x));
        }
        else if (hit >= 0)
        {
            page.SelectMarker(hit, additive);
            if (!additive)
            {
                _dragIndex = hit;
                _dragPage = page;
                page.BeginMarkerDrag();   // 離すまでを1手として元に戻せるようにする
                CaptureMouse();
            }
        }
        else if (!additive)
        {
            page.ClearSelection();
        }

        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        TimingPageViewModel? page = Page;
        if (page is null)
        {
            return;
        }

        double x = e.GetPosition(this).X;
        if (_dragIndex >= 0 && e.LeftButton == MouseButtonState.Pressed)
        {
            page.MoveMarker(_dragIndex, ToFrame(x));
        }

        Cursor = _dragIndex >= 0 || HitTest(page, x) >= 0 ? Cursors.SizeWE : Cursors.Arrow;
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        EndDrag();
        ReleaseMouseCapture();
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndDrag();
    }

    /// <summary>ドラッグを終える（動かしていれば1手として履歴に積む）。</summary>
    private void EndDrag()
    {
        _dragIndex = -1;
        TimingPageViewModel? page = _dragPage;
        _dragPage = null;
        page?.EndMarkerDrag();
    }

    /// <inheritdoc />
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        TimingPageViewModel? page = Page;
        if (page?.Clip is null)
        {
            return;
        }

        int width = page.ViewEnd - page.ViewStart;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            page.Pan(-Math.Sign(e.Delta) * width / 8);
        }
        else
        {
            page.Zoom(ToFrame(e.GetPosition(this).X), e.Delta > 0 ? 0.8 : 1.25);
        }

        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        TimingPageViewModel? page = Page;
        if (page is null)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Delete:
                page.RemoveSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Left:
                page.NudgeSelected(-5);
                e.Handled = true;
                break;
            case Key.Right:
                page.NudgeSelected(5);
                e.Handled = true;
                break;
        }
    }

    private static T Freeze<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static void OnPageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (TimingEditorView)d;
        if (e.OldValue is TimingPageViewModel oldPage)
        {
            oldPage.PropertyChanged -= view.OnPagePropertyChanged;
        }

        if (e.NewValue is TimingPageViewModel newPage)
        {
            newPage.PropertyChanged += view.OnPagePropertyChanged;
        }
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    private void DrawGrid(DrawingContext dc, TimingPageViewModel page, Rect area)
    {
        BeatGrid grid = page.Grid;
        double step = grid.StepSeconds(page.SelectedGrid.Division, page.Triplet);
        double startSec = (double)page.ViewStart / AudioClip.SampleRate;
        double endSec = (double)page.ViewEnd / AudioClip.SampleRate;

        // 線が混み合う（4px 未満）ときは拍の線だけにする
        double pxPerSec = area.Width / (endSec - startSec);
        double drawStep = step * pxPerSec >= 4 ? step : grid.BeatSeconds;
        if (drawStep * pxPerSec < 2)
        {
            return;
        }

        long first = (long)Math.Ceiling((startSec - grid.FirstBeatSeconds) / drawStep);
        for (long k = first; ; k++)
        {
            double t = grid.FirstBeatSeconds + k * drawStep;
            if (t > endSec)
            {
                break;
            }

            double beats = (t - grid.FirstBeatSeconds) / grid.BeatSeconds;
            bool onBeat = Math.Abs(beats - Math.Round(beats)) < 1e-6;
            double x = (t - startSec) * pxPerSec;
            dc.DrawLine(onBeat ? BeatPen : SubPen, new Point(x, 0), new Point(x, area.Height));
            if (onBeat && Math.Round(beats) % 4 == 0 && pxPerSec * grid.BeatSeconds * 4 > 30)
            {
                // 小節（4拍ごと）の番号
                var text = new FormattedText(
                    (Math.Round(beats) / 4 + 1).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    LabelFace,
                    10,
                    Brushes.Gray,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(text, new Point(x + 2, area.Height - 14));
            }
        }
    }

    private double ToX(int frame)
    {
        TimingPageViewModel page = Page!;
        return (double)(frame - page.ViewStart) / (page.ViewEnd - page.ViewStart) * ActualWidth;
    }

    private int ToFrame(double x)
    {
        TimingPageViewModel page = Page!;
        return page.ViewStart + (int)Math.Round(x / Math.Max(1, ActualWidth) * (page.ViewEnd - page.ViewStart));
    }

    /// <summary>x の近くにある印（動かした先）の番号。なければ -1。</summary>
    private int HitTest(TimingPageViewModel page, double x)
    {
        int best = -1;
        double bestDistance = HitPixels;
        for (int i = 0; i < page.Markers.Count; i++)
        {
            double distance = Math.Abs(ToX(page.Markers[i].TargetFrame) - x);
            if (distance <= bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }
}
