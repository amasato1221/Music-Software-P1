using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// オートメーションのレーン（ピアノロールの下に、表示するレーンを縦に並べる。WPF 版と同じ）。
/// 時間軸はピアノロールと同じ（左端の幅・スクロール位置・拡大率をそろえる）。
/// 左クリック：点を置く／点をドラッグで移動／空いた所をドラッグで線を描く。右クリック：点を消す。
/// </summary>
public sealed class AutomationLanesControl : Control
{
    /// <summary>レーン1本の高さ</summary>
    public const double LaneHeight = 56;

    /// <summary>点に当たったとみなす距離（ピクセル）</summary>
    public const double HitPixels = 6;

    private const double PointRadius = 3.5;

    private static readonly IBrush Background = new ImmutableSolidColorBrush(Color.FromRgb(0x22, 0x24, 0x29));
    private static readonly IBrush LabelBackground = new ImmutableSolidColorBrush(Color.FromRgb(0x2E, 0x31, 0x37));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD));
    private static readonly IBrush SubTextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x9A, 0x9E, 0xA6));
    private static readonly IBrush FillBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x40, 0x4C, 0xC9, 0x8F));
    private static readonly IBrush PointBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x4C, 0xC9, 0x8F));
    private static readonly IPen LinePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x4C, 0xC9, 0x8F)), 1.5);
    private static readonly IPen EmptyPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x80, 0x84, 0x8C)), 1, new ImmutableDashStyle(new double[] { 4, 2 }, 0));
    private static readonly IPen SeparatorPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x44, 0x47, 0x4E)), 1);
    private static readonly IPen BarPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x3A, 0x3D, 0x44)), 1);
    private static readonly IPen PlayheadPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly Typeface Font = new(FontFamily.Default);

    private SequencerViewModel? _vm;
    private bool _dragging;
    private double _dragTop;

    /// <summary>作成する。</summary>
    public AutomationLanesControl()
    {
        ClipToBounds = true;
    }

    /// <summary>ドラッグ中か（テスト用）</summary>
    internal bool IsDragging => _dragging;

    private static double KeyWidth => PianoRollLayout.KeyWidth;

    /// <summary>レーンの中の高さを値（0～1）にする（上下 4 ピクセルの余白を除く。範囲外は 0～1 に収める）。</summary>
    public static double ToValue(double yInLane) => Math.Clamp(1 - ((yInLane - 4) / (LaneHeight - 8)), 0, 1);

    /// <summary>値（0～1）をレーンの中の高さにする。</summary>
    public static double ToY(double value) => 4 + ((1 - value) * (LaneHeight - 8));

    /// <summary>点に当たったとみなす幅（tick と値）。</summary>
    public static (double Tick, double Value) Tolerances(double pixelsPerTick) =>
        (HitPixels / pixelsPerTick, HitPixels / (LaneHeight - 8));

    /// <summary>位置にあるレーンの番号。鍵盤の幅より左・上より外・レーンより下なら null。</summary>
    public static int? LaneIndexAt(Point p, int laneCount)
    {
        if (p.X < KeyWidth || p.Y < 0)
        {
            return null;
        }

        int index = (int)(p.Y / LaneHeight);
        return index < laneCount ? index : null;
    }

    /// <summary>点がないときに点線で示す値（音量・パンはトラックのつまみの値、それ以外は初期値）。</summary>
    public static double KnobValue(SequencerTrack? track, AutomationLaneItem item) => item.Lane.ParameterId switch
    {
        AutomationParameters.Volume when track is not null => track.Volume,
        AutomationParameters.Pan when track is not null => track.Pan,
        _ => item.Info.DefaultValue,
    };

    /// <summary>点の印を描くか（見えている点が 4 ピクセルに 1 つより混み合うときは描かない）。</summary>
    public static bool ShowsPointMarks(int visiblePoints, double width) => visiblePoints <= width / 4;

    /// <inheritdoc />
    public override void Render(DrawingContext dc)
    {
        if (_vm is not { } vm || Bounds.Width <= KeyWidth)
        {
            return;
        }

        IReadOnlyList<AutomationLaneItem> lanes = vm.Automation.VisibleLanes;
        SequencerTrack? track = vm.Document.SelectedTrack;
        double w = Bounds.Width - KeyWidth;
        for (int i = 0; i < lanes.Count; i++)
        {
            double top = i * LaneHeight;
            DrawLane(dc, vm, track, lanes[i], top, w);
            dc.DrawLine(SeparatorPen, new Point(0, top + LaneHeight - 0.5), new Point(Bounds.Width, top + LaneHeight - 0.5));
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        int count = _vm is { } vm && vm.Automation.IsPanelVisible ? vm.Automation.VisibleLanes.Count : 0;
        return new Size(0, count * LaneHeight);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is { } old)
        {
            old.Automation.Invalidated -= OnInvalidated;
            old.PianoRoll.Invalidated -= OnInvalidated;
        }

        _vm = DataContext as SequencerViewModel;
        if (_vm is { } vm)
        {
            vm.Automation.Invalidated += OnInvalidated;
            vm.PianoRoll.Invalidated += OnInvalidated;
        }

        OnInvalidated(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        PointerPointProperties props = e.GetCurrentPoint(this).Properties;
        switch (Press(e.GetPosition(this), props.IsLeftButtonPressed, props.IsRightButtonPressed))
        {
            case PressResult.StartedDrag:
                e.Pointer.Capture(this);
                e.Handled = true;
                break;
            case PressResult.Removed:
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// 押したときの処理。右ボタンは点を消し（ドラッグ中は何もしない）、左ボタンは点を動かすか線を描き始める。
    /// レーンの外・ViewModel がないときは何もしない。
    /// </summary>
    internal PressResult Press(Point p, bool left, bool right)
    {
        if (_vm is not { } vm || !TryHit(vm, p, out AutomationLaneItem? item, out int index, out double tick, out double value))
        {
            return PressResult.None;
        }

        (double tickTol, double valueTol) = Tolerances(vm.PianoRoll.PixelsPerTick);
        if (right)
        {
            if (_dragging)
            {
                return PressResult.None;
            }

            vm.Automation.RemovePointAt(item!, tick, value, tickTol, valueTol);
            return PressResult.Removed;
        }

        if (!left)
        {
            return PressResult.None;
        }

        // 左クリック：点を動かす（点に当たったとき）か、線を描き始める
        vm.Automation.MouseDown(item!, tick, value, tickTol, valueTol);
        _dragging = true;
        _dragTop = index * LaneHeight;
        return PressResult.StartedDrag;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging || _vm is not { } vm)
        {
            return;
        }

        Point p = e.GetPosition(this);
        vm.Automation.MouseMove(vm.PianoRoll.XToTick(p.X - KeyWidth), ToValue(p.Y - _dragTop));
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            EndDrag();
            e.Pointer.Capture(null);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    private static FormattedText Text(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, brush);

    private static bool TryHit(SequencerViewModel vm, Point p, out AutomationLaneItem? item, out int index, out double tick, out double value)
    {
        item = null;
        tick = 0;
        value = 0;
        IReadOnlyList<AutomationLaneItem> lanes = vm.Automation.VisibleLanes;
        int? hit = LaneIndexAt(p, lanes.Count);
        index = hit ?? -1;
        if (hit is not int i)
        {
            return false;
        }

        item = lanes[i];
        tick = vm.PianoRoll.XToTick(p.X - KeyWidth);
        value = ToValue(p.Y - (i * LaneHeight));
        return true;
    }

    private static void DrawLane(DrawingContext dc, SequencerViewModel vm, SequencerTrack? track, AutomationLaneItem item, double top, double w)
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

        using (dc.PushClip(new Rect(KeyWidth, top, w, LaneHeight)))
        using (dc.PushTransform(Matrix.CreateTranslation(KeyWidth, top)))
        {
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
        }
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

        var fill = new List<Point> { new(0, LaneHeight) };
        fill.AddRange(line);
        fill.Add(new Point(w, LaneHeight));
        dc.DrawGeometry(FillBrush, null, new PolylineGeometry(fill, true));
        dc.DrawGeometry(null, LinePen, new PolylineGeometry(line, false));

        // 点の印（混み合うときは描かない）
        if (ShowsPointMarks(line.Count - 2, w))
        {
            for (int i = 1; i < line.Count - 1; i++)
            {
                dc.DrawEllipse(PointBrush, null, line[i], PointRadius, PointRadius);
            }
        }
    }

    private void EndDrag()
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        _vm?.Automation.MouseUp();
    }

    private void OnInvalidated(object? sender, EventArgs e)
    {
        InvalidateMeasure();
        InvalidateVisual();
    }
}

/// <summary>押したときの処理の結果</summary>
internal enum PressResult
{
    /// <summary>何もしない</summary>
    None,

    /// <summary>点を消した（右クリック）</summary>
    Removed,

    /// <summary>ドラッグを始めた（左クリック）</summary>
    StartedDrag,
}
