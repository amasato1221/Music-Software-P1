using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Audio.Music;
using MusicSoftware.AudioEdit.Pitch;

namespace MusicSoftware.AudioEdit.Avalonia.Pitch;

/// <summary>
/// 音程ページのピアノロール（Avalonia 版。WPF 版の PitchRollView と同じ見た目・操作）。
/// 1音ずつの帯（編集後の音程の位置）と、元の音程の線（灰色）・編集後の線（橙色）を描く。
/// 帯をクリックで選び、上下にドラッグすると半音単位で音程を動かす。横は音全体を幅いっぱいに描く（横スクロールなし）。
/// </summary>
public sealed class PitchRollView : Control
{
    /// <summary>表示する音程ページ</summary>
    public static readonly StyledProperty<PitchEditPage?> PageProperty =
        AvaloniaProperty.Register<PitchRollView, PitchEditPage?>(nameof(Page));

    /// <summary>ページがないときに出す音の範囲（下）</summary>
    public const int EmptyLowestNote = 57;

    /// <summary>ページがないときに出す音の範囲（上）</summary>
    public const int EmptyHighestNote = 81;

    private static readonly IBrush BackgroundBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x28));
    private static readonly IBrush BlackKeyRow = new ImmutableSolidColorBrush(Color.FromRgb(0x18, 0x1B, 0x20));
    private static readonly IPen RowLine = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x2C, 0x31, 0x38)), 1);
    private static readonly IPen OctaveLine = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x45, 0x4C, 0x57)), 1);
    private static readonly IBrush NoteFill = new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0x3D, 0xA5, 0xF4));
    private static readonly IBrush SelectedFill = new ImmutableSolidColorBrush(Color.FromArgb(0xC0, 0xF4, 0xB4, 0x3D));
    private static readonly IPen NoteBorder = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x8C, 0xCB, 0xFF)), 1);
    private static readonly IPen GhostPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x80, 0x88, 0x94)), 1, new ImmutableDashStyle(DashStyle.Dash.Dashes, 0));
    private static readonly IPen OriginalCurvePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xA8)), 1.2);
    private static readonly IPen EditedCurvePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x40)), 1.8);

    private PitchEditPage? _observedPage;
    private PitchNoteViewModel? _dragging;
    private PitchEditPage? _dragPage;
    private double _dragStartY;
    private int _dragStartShift;

    static PitchRollView()
    {
        FocusableProperty.OverrideDefaultValue<PitchRollView>(true);
        ClipToBoundsProperty.OverrideDefaultValue<PitchRollView>(true);
        AffectsRender<PitchRollView>(PageProperty);
    }

    /// <summary>表示する音程ページ</summary>
    public PitchEditPage? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    /// <summary>ドラッグ中の音（なければ null）</summary>
    public PitchNoteViewModel? Dragging => _dragging;

    /// <summary>今の大きさとページから、描く位置の計算を作る。</summary>
    public PitchRollLayout CurrentLayout()
    {
        PitchEditPage? page = Page;
        return page is null
            ? new PitchRollLayout(Bounds.Width, Bounds.Height, 0, EmptyLowestNote, EmptyHighestNote)
            : new PitchRollLayout(Bounds.Width, Bounds.Height, page.DurationSeconds, page.LowestNote, page.HighestNote);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.FillRectangle(BackgroundBrush, area);
        PitchRollLayout layout = CurrentLayout();

        // 行（黒鍵は暗く）と C の音名
        for (int note = layout.LowestNote; note <= layout.HighestNote; note++)
        {
            double top = layout.Y(note) - layout.RowHeight / 2;
            if (NoteUtil.IsBlackKey(note))
            {
                context.FillRectangle(BlackKeyRow, new Rect(0, top, area.Width, layout.RowHeight));
            }

            bool isC = ((note % 12) + 12) % 12 == 0;
            context.DrawLine(isC ? OctaveLine : RowLine, new Point(0, top + layout.RowHeight), new Point(area.Width, top + layout.RowHeight));
            if (isC && layout.RowHeight >= 8)
            {
                var text = new FormattedText(NoteUtil.ToName(note), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    Typeface.Default, Math.Min(11, layout.RowHeight), Brushes.Gray);
                context.DrawText(text, new Point(2, top + (layout.RowHeight - text.Height) / 2));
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
                context.DrawRectangle(null, GhostPen, new Rect(x1, layout.Y(note.OriginalCenter) - h / 2, x2 - x1, h), 3, 3);
            }

            context.DrawRectangle(note.IsSelected ? SelectedFill : NoteFill, NoteBorder,
                new Rect(x1, layout.Y(note.EditedCenter) - h / 2, x2 - x1, h), 3, 3);

            var points = page.CurvePoints(note);
            DrawCurve(context, layout, points.Select(p => (p.Seconds, p.Original)), OriginalCurvePen);
            DrawCurve(context, layout, points.Select(p => (p.Seconds, p.Edited)), EditedCurvePen);
        }
    }

    /// <summary>折れ線の図形を作る（NaN の所で線を切る）。</summary>
    public static StreamGeometry BuildCurve(PitchRollLayout layout, IEnumerable<(double Seconds, double Note)> points)
    {
        var geometry = new StreamGeometry();
        using StreamGeometryContext g = geometry.Open();
        bool open = false;
        foreach ((double seconds, double note) in points)
        {
            if (double.IsNaN(note))
            {
                if (open)
                {
                    g.EndFigure(false);
                }

                open = false;
                continue;
            }

            var p = new Point(layout.X(seconds), layout.Y(note));
            if (open)
            {
                g.LineTo(p);
            }
            else
            {
                g.BeginFigure(p, false);
                open = true;
            }
        }

        if (open)
        {
            g.EndFigure(false);
        }

        return geometry;
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        Point p = e.GetPosition(this);
        if (PressAt(p.X, p.Y))
        {
            if (_dragging is not null)
            {
                e.Pointer.Capture(this);
            }

            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (ReferenceEquals(e.Pointer.Captured, this))
        {
            DragTo(e.GetPosition(this).Y);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndDrag();
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PageProperty)
        {
            if (_observedPage is not null)
            {
                _observedPage.PropertyChanged -= OnPagePropertyChanged;
            }

            _observedPage = change.NewValue as PitchEditPage;
            if (_observedPage is not null)
            {
                _observedPage.PropertyChanged += OnPagePropertyChanged;
            }
        }
    }

    /// <summary>押した位置の音を選ぶ（音がなければ選択を外す）。音があればドラッグを始める。ページがなければ false。</summary>
    internal bool PressAt(double x, double y)
    {
        PitchEditPage? page = Page;
        if (page is null)
        {
            return false;
        }

        PitchNoteViewModel? note = page.NoteAt(CurrentLayout().SecondsAt(x));
        page.SelectedNote = note;
        if (note is not null)
        {
            EndDrag();
            _dragging = note;
            _dragPage = page;
            page.BeginNoteDrag();   // 離すまでを1手として元に戻せるようにする
            _dragStartY = y;
            _dragStartShift = note.Shift;
        }

        InvalidateVisual();
        return true;
    }

    /// <summary>ドラッグ中なら、押した位置からの上下の量に合わせて半音単位で音程を動かす。</summary>
    internal void DragTo(double y)
    {
        if (_dragging is null)
        {
            return;
        }

        int delta = CurrentLayout().SemitonesForDrag(y - _dragStartY);
        _dragging.Shift = _dragStartShift + delta;
    }

    /// <summary>ドラッグを終える。</summary>
    internal void EndDrag()
    {
        _dragging = null;
        PitchEditPage? page = _dragPage;
        _dragPage = null;
        page?.EndNoteDrag();
    }

    /// <summary>描き直しが必要な変更か（音程の線・選択・音の解析結果）。</summary>
    internal static bool NeedsRedraw(string? propertyName) =>
        propertyName is nameof(PitchEditPage.CurveVersion) or nameof(PitchEditPage.SelectedNote) or nameof(PitchEditPage.Track);

    private static void DrawCurve(DrawingContext context, PitchRollLayout layout, IEnumerable<(double Seconds, double Note)> points, IPen pen) =>
        context.DrawGeometry(null, pen, BuildCurve(layout, points));

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (NeedsRedraw(e.PropertyName))
        {
            InvalidateVisual();
        }
    }
}
