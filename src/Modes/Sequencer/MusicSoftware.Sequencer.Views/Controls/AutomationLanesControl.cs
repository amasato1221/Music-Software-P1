using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// オートメーションのレーン（ピアノロールの下に、表示するレーンを縦に並べる）。
/// 時間軸はピアノロールと同じ（左端の幅・スクロール位置・拡大率をそろえる）。
/// 左クリック：点を置く／点をドラッグで移動／空いた所をドラッグで線を描く。右クリック：点を消す。
/// </summary>
public sealed class AutomationLanesControl : FrameworkElement
{
    /// <summary>レーン1本の高さ</summary>
    public const double LaneHeight = 56;

    /// <summary>点に当たったとみなす距離（ピクセル）</summary>
    public const double HitPixels = 6;

    private const double PointRadius = 3.5;

    private static readonly Brush Background = Frozen(new SolidColorBrush(Color.FromRgb(0x22, 0x24, 0x29)));
    private static readonly Brush LabelBackground = Frozen(new SolidColorBrush(Color.FromRgb(0x2E, 0x31, 0x37)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)));
    private static readonly Brush SubTextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9E, 0xA6)));
    private static readonly Brush FillBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x40, 0x4C, 0xC9, 0x8F)));
    private static readonly Brush PointBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x4C, 0xC9, 0x8F)));
    private static readonly Pen LinePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x4C, 0xC9, 0x8F)), 1.5));
    private static readonly Pen EmptyPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x80, 0x84, 0x8C)), 1) { DashStyle = DashStyles.Dash });
    private static readonly Pen SeparatorPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x44, 0x47, 0x4E)), 1));
    private static readonly Pen BarPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x3A, 0x3D, 0x44)), 1));
    private static readonly Pen PlayheadPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly Typeface Font = new("Yu Gothic UI");

    private SequencerViewModel? _vm;
    private bool _dragging;
    private double _dragTop;

    /// <summary>作成する。</summary>
    public AutomationLanesControl()
    {
        ClipToBounds = true;
        DataContextChanged += (_, e) =>
        {
            if (_vm is not null)
            {
                _vm.Automation.Invalidated -= OnInvalidated;
                _vm.PianoRoll.Invalidated -= OnInvalidated;
            }

            _vm = e.NewValue as SequencerViewModel;
            if (_vm is not null)
            {
                _vm.Automation.Invalidated += OnInvalidated;
                _vm.PianoRoll.Invalidated += OnInvalidated;
            }

            OnInvalidated(this, EventArgs.Empty);
        };
    }

    private static double KeyWidth => PianoRollControl.KeyWidth;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        int count = _vm is { Automation.IsPanelVisible: true } vm ? vm.Automation.VisibleLanes.Count : 0;
        return new Size(0, count * LaneHeight);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        if (_vm is not { } vm || ActualWidth <= KeyWidth)
        {
            return;
        }

        IReadOnlyList<AutomationLaneItem> lanes = vm.Automation.VisibleLanes;
        SequencerTrack? track = vm.Document.SelectedTrack;
        double w = ActualWidth - KeyWidth;
        for (int i = 0; i < lanes.Count; i++)
        {
            double top = i * LaneHeight;
            DrawLane(dc, vm, track, lanes[i], top, w);
            dc.DrawLine(SeparatorPen, new Point(0, top + LaneHeight - 0.5), new Point(ActualWidth, top + LaneHeight - 0.5));
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!TryHit(e.GetPosition(this), out AutomationLaneItem? item, out double tick, out double value) || _vm is not { } vm)
        {
            return;
        }

        (double tickTol, double valueTol) = Tolerances(vm);
        if (vm.Automation.MouseDown(item!, tick, value, tickTol, valueTol))
        {
            _dragging = true;
            _dragTop = LaneTop(item!);
            CaptureMouse();
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging || _vm is not { } vm)
        {
            return;
        }

        Point p = e.GetPosition(this);
        vm.Automation.MouseMove(vm.PianoRoll.XToTick(p.X - KeyWidth), ToValue(p.Y - _dragTop));
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        EndDrag();
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndDrag();
    }

    /// <inheritdoc />
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        if (_dragging || _vm is not { } vm || !TryHit(e.GetPosition(this), out AutomationLaneItem? item, out double tick, out double value))
        {
            return;
        }

        (double tickTol, double valueTol) = Tolerances(vm);
        vm.Automation.RemovePointAt(item!, tick, value, tickTol, valueTol);
        e.Handled = true;
    }

    private static double ToValue(double yInLane)
    {
        double inner = LaneHeight - 8;
        return Math.Clamp(1 - ((yInLane - 4) / inner), 0, 1);
    }

    private static double ToY(double value) => 4 + ((1 - value) * (LaneHeight - 8));

    private static (double Tick, double Value) Tolerances(SequencerViewModel vm) =>
        (HitPixels / vm.PianoRoll.PixelsPerTick, HitPixels / (LaneHeight - 8));

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private void EndDrag()
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        _vm?.Automation.MouseUp();
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }
    }

    private double LaneTop(AutomationLaneItem item)
    {
        int index = _vm!.Automation.VisibleLanes.ToList().IndexOf(item);
        return Math.Max(0, index) * LaneHeight;
    }

    private bool TryHit(Point p, out AutomationLaneItem? item, out double tick, out double value)
    {
        item = null;
        tick = 0;
        value = 0;
        if (_vm is not { } vm || p.X < KeyWidth || p.Y < 0)
        {
            return false;
        }

        IReadOnlyList<AutomationLaneItem> lanes = vm.Automation.VisibleLanes;
        int index = (int)(p.Y / LaneHeight);
        if (index >= lanes.Count)
        {
            return false;
        }

        item = lanes[index];
        tick = vm.PianoRoll.XToTick(p.X - KeyWidth);
        value = ToValue(p.Y - (index * LaneHeight));
        return true;
    }

    private void DrawLane(DrawingContext dc, SequencerViewModel vm, SequencerTrack? track, AutomationLaneItem item, double top, double w)
    {
        PianoRollViewModel roll = vm.PianoRoll;
        SequencerProject project = vm.Document.Project;
        dc.DrawRectangle(Background, null, new Rect(KeyWidth, top, w, LaneHeight));

        // 左端：パラメーター名と再生位置の値
        dc.DrawRectangle(LabelBackground, null, new Rect(0, top, KeyWidth, LaneHeight));
        dc.DrawText(Text(item.Name, 11, TextBrush), new Point(4, top + 4));
        IReadOnlyList<AutomationPoint> points = item.Lane.Points;
        double? current = AutomationCurve.ValueAt(points, vm.PositionTick);
        string valueText = current is { } v ? item.Format(v) : "点なし";
        dc.DrawText(Text(valueText, 10, SubTextBrush), new Point(4, top + 22));

        dc.PushClip(new RectangleGeometry(new Rect(KeyWidth, top, w, LaneHeight)));
        dc.PushTransform(new TranslateTransform(KeyWidth, top));

        // 小節線
        long bar = Math.Max(1, project.TicksPerBar);
        for (long t = (long)Math.Floor(roll.ScrollTick / bar) * bar; t <= roll.XToTick(w); t += bar)
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            dc.DrawLine(BarPen, new Point(x, 0), new Point(x, LaneHeight));
        }

        if (points.Count == 0)
        {
            // 点がないときは、つまみの値を点線で示す
            double knob = KnobValue(track, item);
            dc.DrawLine(EmptyPen, new Point(0, ToY(knob)), new Point(w, ToY(knob)));
            dc.DrawText(Text("クリックで点を置く／ドラッグで線を描く（右クリックで点を消す）", 10, SubTextBrush), new Point(6, LaneHeight - 18));
        }
        else
        {
            DrawCurve(dc, roll, points, w);
        }

        double px = roll.TickToX(vm.PositionTick);
        if (px >= 0 && px <= w)
        {
            dc.DrawLine(PlayheadPen, new Point(px, 0), new Point(px, LaneHeight));
        }

        dc.Pop();
        dc.Pop();
    }

    private static void DrawCurve(DrawingContext dc, PianoRollViewModel roll, IReadOnlyList<AutomationPoint> points, double w)
    {
        double startTick = roll.XToTick(0);
        double endTick = roll.XToTick(w);

        // 見えている範囲の線（左端と右端の値は前後の点から求める）
        var line = new List<Point> { new(0, ToY(AutomationCurve.ValueAt(points, startTick)!.Value)) };
        foreach (AutomationPoint p in points)
        {
            if (p.Tick >= startTick && p.Tick <= endTick)
            {
                line.Add(new Point(roll.TickToX(p.Tick), ToY(p.Value)));
            }
        }

        line.Add(new Point(w, ToY(AutomationCurve.ValueAt(points, endTick)!.Value)));

        var fill = new StreamGeometry();
        using (StreamGeometryContext g = fill.Open())
        {
            g.BeginFigure(new Point(0, LaneHeight), true, true);
            g.PolyLineTo(line, true, false);
            g.LineTo(new Point(w, LaneHeight), true, false);
        }

        fill.Freeze();
        dc.DrawGeometry(FillBrush, null, fill);

        var stroke = new StreamGeometry();
        using (StreamGeometryContext g = stroke.Open())
        {
            g.BeginFigure(line[0], false, false);
            g.PolyLineTo(line.Skip(1).ToList(), true, false);
        }

        stroke.Freeze();
        dc.DrawGeometry(null, LinePen, stroke);

        // 点の印（混み合うときは描かない）
        int visible = line.Count - 2;
        if (visible <= w / 4)
        {
            for (int i = 1; i < line.Count - 1; i++)
            {
                dc.DrawEllipse(PointBrush, null, line[i], PointRadius, PointRadius);
            }
        }
    }

    private static double KnobValue(SequencerTrack? track, AutomationLaneItem item) => item.Lane.ParameterId switch
    {
        AutomationParameters.Volume when track is not null => track.Volume,
        AutomationParameters.Pan when track is not null => track.Pan,
        _ => item.Info.DefaultValue,
    };

    private FormattedText Text(string text, double size, Brush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void OnInvalidated(object? sender, EventArgs e)
    {
        InvalidateMeasure();
        InvalidateVisual();
    }
}
