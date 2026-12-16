using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Cut;

namespace MusicSoftware.AudioEdit.Views.Cut;

/// <summary>
/// 切り貼りの波形（Issue #170）。操作をかけた後の音の表示範囲の波形と選んだ範囲を描き、ドラッグで範囲を選ぶ。
/// 操作：ドラッグで範囲を選ぶ（クリックだけなら選択を外す）、ホイールで拡大縮小、Shift+ホイールで左右に移動、Delete で範囲を消して詰める。
/// 横スクロールバーは使わない。
/// </summary>
public sealed class CutEditorView : FrameworkElement
{
    /// <summary>ページの ViewModel</summary>
    public static readonly DependencyProperty PageProperty = DependencyProperty.Register(
        nameof(Page), typeof(CutPageViewModel), typeof(CutEditorView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnPageChanged));

    private static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1C)));
    private static readonly Brush WaveBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0x6A, 0x78)));
    private static readonly Brush SelectionBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x50, 0x3D, 0xA5, 0xF4)));
    private static readonly Pen SelectionPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x3D, 0xA5, 0xF4)), 1));

    private int _anchor = -1;

    /// <summary>作成する。</summary>
    public CutEditorView()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        Cursor = Cursors.IBeam;
    }

    /// <summary>ページの ViewModel</summary>
    public CutPageViewModel? Page
    {
        get => (CutPageViewModel?)GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(Background, null, area);
        CutPageViewModel? page = Page;
        AudioClip? clip = page?.Result;
        if (page is null || clip is null || area.Width < 2 || page.ViewEnd <= page.ViewStart)
        {
            return;
        }

        if (page.HasSelection)
        {
            double x1 = Math.Max(0, ToX(page.SelectionStart));
            double x2 = Math.Min(area.Width, ToX(page.SelectionEnd));
            if (x2 > x1)
            {
                dc.DrawRectangle(SelectionBrush, null, new Rect(x1, 0, Math.Max(1, x2 - x1), area.Height));
                dc.DrawLine(SelectionPen, new Point(x1, 0), new Point(x1, area.Height));
                dc.DrawLine(SelectionPen, new Point(x2, 0), new Point(x2, area.Height));
            }
        }

        double mid = area.Height / 2;
        float[] peaks = clip.ComputePeaks(page.ViewStart, page.ViewEnd, (int)area.Width);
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
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        CutPageViewModel? page = Page;
        if (page?.Result is null)
        {
            return;
        }

        _anchor = ToFrame(e.GetPosition(this).X);
        page.ClearSelection();
        CaptureMouse();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_anchor >= 0 && e.LeftButton == MouseButtonState.Pressed && Page is { } page)
        {
            page.Select(_anchor, ToFrame(e.GetPosition(this).X));
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _anchor = -1;
        ReleaseMouseCapture();
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _anchor = -1;
    }

    /// <inheritdoc />
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        CutPageViewModel? page = Page;
        if (page?.Result is null)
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
        if (e.Key == Key.Delete && Page is { } page)
        {
            page.DeleteCommand.Execute(null);
            e.Handled = true;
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
        var view = (CutEditorView)d;
        if (e.OldValue is CutPageViewModel oldPage)
        {
            oldPage.PropertyChanged -= view.OnPagePropertyChanged;
        }

        if (e.NewValue is CutPageViewModel newPage)
        {
            newPage.PropertyChanged += view.OnPagePropertyChanged;
        }
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    private double ToX(int frame)
    {
        CutPageViewModel page = Page!;
        return (double)(frame - page.ViewStart) / (page.ViewEnd - page.ViewStart) * ActualWidth;
    }

    private int ToFrame(double x)
    {
        CutPageViewModel page = Page!;
        return page.ViewStart + (int)Math.Round(Math.Clamp(x, 0, ActualWidth) / Math.Max(1, ActualWidth) * (page.ViewEnd - page.ViewStart));
    }
}
