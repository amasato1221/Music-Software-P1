using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Audio.Music;
using MusicSoftware.AudioEdit.Pitch;

namespace MusicSoftware.AudioEdit.Views.Pitch;

/// <summary>
/// 音程ページのピアノロール。1音ずつの帯（編集後の音程の位置）と、元の音程の線（灰色）・編集後の線（橙色）を描く。
/// 帯をクリックで選び、上下にドラッグすると半音単位で音程を動かす。横は音全体を幅いっぱいに描く（横スクロールなし）。
/// </summary>
public sealed class PitchRollView : FrameworkElement
{
    /// <summary>表示する音程ページ</summary>
    public static readonly DependencyProperty PageProperty = DependencyProperty.Register(
        nameof(Page), typeof(PitchEditPage), typeof(PitchRollView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnPageChanged));

    private static readonly Brush Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x28));
    private static readonly Brush BlackKeyRow = new SolidColorBrush(Color.FromRgb(0x18, 0x1B, 0x20));
    private static readonly Pen RowLine = new(new SolidColorBrush(Color.FromRgb(0x2C, 0x31, 0x38)), 1);
    private static readonly Pen OctaveLine = new(new SolidColorBrush(Color.FromRgb(0x45, 0x4C, 0x57)), 1);
    private static readonly Brush NoteFill = new SolidColorBrush(Color.FromArgb(0x90, 0x3D, 0xA5, 0xF4));
    private static readonly Brush SelectedFill = new SolidColorBrush(Color.FromArgb(0xC0, 0xF4, 0xB4, 0x3D));
    private static readonly Pen NoteBorder = new(new SolidColorBrush(Color.FromRgb(0x8C, 0xCB, 0xFF)), 1);
    private static readonly Pen GhostPen = new(new SolidColorBrush(Color.FromRgb(0x80, 0x88, 0x94)), 1) { DashStyle = DashStyles.Dash };
    private static readonly Pen OriginalCurvePen = new(new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xA8)), 1.2);
    private static readonly Pen EditedCurvePen = new(new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x40)), 1.8);
    private static readonly Typeface LabelFace = new("Yu Gothic UI");

    private PitchNoteViewModel? _dragging;
    private PitchEditPage? _dragPage;
    private double _dragStartY;
    private int _dragStartShift;

    /// <summary>作成する。</summary>
    public PitchRollView()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    /// <summary>表示する音程ページ</summary>
    public PitchEditPage? Page
    {
        get => (PitchEditPage?)GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    private PitchRollLayout Layout()
    {
        PitchEditPage? page = Page;
        return page is null
            ? new PitchRollLayout(ActualWidth, ActualHeight, 0, 57, 81)
            : new PitchRollLayout(ActualWidth, ActualHeight, page.DurationSeconds, page.LowestNote, page.HighestNote);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        dc.DrawRectangle(Background, null, area);
        PitchRollLayout layout = Layout();
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // 行（黒鍵は暗く）と C の音名
        for (int note = layout.LowestNote; note <= layout.HighestNote; note++)
        {
            double top = layout.Y(note) - layout.RowHeight / 2;
            if (NoteUtil.IsBlackKey(note))
            {
                dc.DrawRectangle(BlackKeyRow, null, new Rect(0, top, area.Width, layout.RowHeight));
            }

            bool isC = ((note % 12) + 12) % 12 == 0;
            dc.DrawLine(isC ? OctaveLine : RowLine, new Point(0, top + layout.RowHeight), new Point(area.Width, top + layout.RowHeight));
            if (isC && layout.RowHeight >= 8)
            {
                var text = new FormattedText(NoteUtil.ToName(note), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    LabelFace, Math.Min(11, layout.RowHeight), Brushes.Gray, dpi);
                dc.DrawText(text, new Point(2, top + (layout.RowHeight - text.Height) / 2));
            }
        }

        PitchEditPage? page = Page;
        if (page?.Track is null)
        {
            return;
        }

        foreach (PitchNoteViewModel note in page.Notes)
        {
            double x1 = layout.X(note.StartSeconds);
            double x2 = Math.Max(x1 + 2, layout.X(note.EndSeconds));
            double h = Math.Max(3, layout.RowHeight * 0.8);

            // 動かしたときは元の位置を点線で残す
            if (Math.Abs(note.EditedCenter - note.OriginalCenter) > 0.05)
            {
                dc.DrawRoundedRectangle(null, GhostPen, new Rect(x1, layout.Y(note.OriginalCenter) - h / 2, x2 - x1, h), 3, 3);
            }

            dc.DrawRoundedRectangle(note.IsSelected ? SelectedFill : NoteFill, NoteBorder,
                new Rect(x1, layout.Y(note.EditedCenter) - h / 2, x2 - x1, h), 3, 3);

            var points = page.CurvePoints(note);
            DrawCurve(dc, layout, points.Select(p => (p.Seconds, p.Original)), OriginalCurvePen);
            DrawCurve(dc, layout, points.Select(p => (p.Seconds, p.Edited)), EditedCurvePen);
        }
    }

    /// <summary>折れ線を描く（NaN の所で線を切る）。</summary>
    private static void DrawCurve(DrawingContext dc, PitchRollLayout layout, IEnumerable<(double Seconds, double Note)> points, Pen pen)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            bool open = false;
            foreach ((double seconds, double note) in points)
            {
                if (double.IsNaN(note))
                {
                    open = false;
                    continue;
                }

                var p = new Point(layout.X(seconds), layout.Y(note));
                if (open)
                {
                    g.LineTo(p, true, false);
                }
                else
                {
                    g.BeginFigure(p, false, false);
                    open = true;
                }
            }
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        PitchEditPage? page = Page;
        if (page is null)
        {
            return;
        }

        Point p = e.GetPosition(this);
        PitchNoteViewModel? note = page.NoteAt(Layout().SecondsAt(p.X));
        page.SelectedNote = note;
        if (note is not null)
        {
            EndDrag();
            _dragging = note;
            _dragPage = page;
            page.BeginNoteDrag();   // 離すまでを1手として元に戻せるようにする
            _dragStartY = p.Y;
            _dragStartShift = note.Shift;
            CaptureMouse();
        }

        InvalidateVisual();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging is not null && IsMouseCaptured)
        {
            int delta = Layout().SemitonesForDrag(e.GetPosition(this).Y - _dragStartY);
            _dragging.Shift = _dragStartShift + delta;
        }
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
        _dragging = null;
        PitchEditPage? page = _dragPage;
        _dragPage = null;
        page?.EndNoteDrag();
    }

    private static void OnPageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (PitchRollView)d;
        if (e.OldValue is PitchEditPage oldPage)
        {
            oldPage.PropertyChanged -= view.OnPagePropertyChanged;
        }

        if (e.NewValue is PitchEditPage newPage)
        {
            newPage.PropertyChanged += view.OnPagePropertyChanged;
        }
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PitchEditPage.CurveVersion) or nameof(PitchEditPage.SelectedNote) or nameof(PitchEditPage.Track))
        {
            InvalidateVisual();
        }
    }
}
