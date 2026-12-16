using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Theme;
using static MusicSoftware.Sequencer.Avalonia.Controls.PianoRollLayout;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// 音声トラックを選んだときに、ピアノロールの代わりに出す打ち込み欄（WPF 版と同じ）。クリップを波形で描き、
/// 押して選ぶ・ドラッグで移動／端の伸縮（グリッドに合わせる）・上端でフェードと音量・ダブルクリックで音量を戻すを
/// <see cref="AudioClipEditor"/> に渡す（Delete での削除・Ctrl+T（Mac は ⌘T）での分割はキー操作から）。
/// 右クリックで、曲のテンポに合わせる設定のメニューを出す（Issue #166）。
/// 時間軸（表示位置・拡大率・ルーラー）はピアノロールと同じ寸法・同じ値を使う。
/// </summary>
public sealed class AudioClipLaneControl : Control
{
    /// <summary>クリップの上下の余白</summary>
    public const double ClipPadding = AudioClipEditor.ClipTop;

    private static readonly IBrush Background = new ImmutableSolidColorBrush(Color.FromRgb(0x26, 0x28, 0x2E));
    private static readonly IBrush RulerBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0x36, 0x3D));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD));
    private static readonly IBrush MissingBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0x80, 0x30, 0x30));
    private static readonly IPen BarPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x70, 0x74, 0x7C)), 1);
    private static readonly IPen BeatPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x48, 0x4B, 0x52)), 1);
    private static readonly IPen ClipPen = new ImmutablePen(Brushes.Black.ToImmutable(), 1);
    private static readonly IPen SelectedPen = new ImmutablePen(Brushes.White.ToImmutable(), 2);
    private static readonly IPen WavePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0xE0, 0x10, 0x12, 0x16)), 1);
    private static readonly IPen FadePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IBrush FadeShade = new ImmutableSolidColorBrush(Color.FromArgb(0x50, 0x00, 0x00, 0x00));
    private static readonly IBrush HandleBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
    private static readonly IPen PlayheadPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly Typeface Font = new(FontFamily.Default);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor GainCursor = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor FadeCursor = new(StandardCursorType.Hand);

    private SequencerViewModel? _vm;
    private bool _draggingRuler;
    private bool _draggingClip;

    /// <summary>作成する。</summary>
    public AudioClipLaneControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    /// <summary>Ctrl の判定に使う OS（Mac は ⌘ を Ctrl とみなす）。テストで切り替える。</summary>
    internal OsKind Os { get; set; } = OsInfo.Current;

    /// <summary>クリップの上にいて、移動のカーソルを出しているか（テスト用）</summary>
    internal bool ShowsMoveCursor => ReferenceEquals(Cursor, MoveCursor);

    /// <summary>今のカーソルが表す操作（テスト用。カーソルなしは None、左右の矢印は Move）</summary>
    internal ClipPart CursorPart => Cursor switch
    {
        _ when ReferenceEquals(Cursor, MoveCursor) => ClipPart.Move,
        _ when ReferenceEquals(Cursor, GainCursor) => ClipPart.Gain,
        _ when ReferenceEquals(Cursor, FadeCursor) => ClipPart.FadeIn,
        _ => ClipPart.None,
    };

    private double LaneWidth => Math.Max(0, Bounds.Width - KeyWidth);

    private double LaneHeight => Math.Max(0, Bounds.Height - RulerHeight);

    /// <summary>
    /// ホイールの操作（縦の行はないので、Ctrl（Mac は ⌘）＋縦＝拡大縮小、それ以外は横スクロール）。
    /// 横スクロールの量は縦の量、縦がなければ横の量（Mac のトラックパッド）を使う。動きがなければ None。
    /// </summary>
    public static WheelAction ClassifyWheel(bool ctrl, double deltaX, double deltaY)
    {
        if (ctrl)
        {
            return deltaY != 0 ? WheelAction.Zoom : WheelAction.None;
        }

        return deltaX != 0 || deltaY != 0 ? WheelAction.ScrollTime : WheelAction.None;
    }

    /// <summary>横スクロールの量（WPF の量、1 目盛り＝120）。縦の量があれば縦、なければ横を使う。</summary>
    public static double ScrollAmount(double deltaX, double deltaY) => (deltaY != 0 ? deltaY : deltaX) * 120;

    /// <summary>縦線の間隔（拍が 5 ピクセル以上空くなら拍、それ以外は小節）。</summary>
    public static long LineStep(long beatTicks, long barTicks, double pixelsPerTick) =>
        beatTicks * pixelsPerTick >= 5 ? beatTicks : barTicks;

    /// <summary>tick あたりの秒（テンポは範囲に収める）。</summary>
    public static double SecondsPerTick(SequencerProject project) =>
        60.0 / (SequencerProject.ClampTempo(project.Tempo) * project.TicksPerQuarter);

    /// <summary>クリップの名前の表示（読めないファイルはそのことを添える）。</summary>
    public static string ClipLabel(string name, bool missing) => missing ? $"{name}（ファイルが見つかりません）" : name;

    /// <inheritdoc />
    public override void Render(DrawingContext dc)
    {
        Size size = Bounds.Size;
        dc.DrawRectangle(Background, null, new Rect(size));
        if (_vm is not { } vm || size.Width <= KeyWidth || size.Height <= RulerHeight)
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        SequencerProject project = vm.Document.Project;
        double w = LaneWidth;
        double h = LaneHeight;

        // ── クリップの領域 ──
        using (dc.PushClip(new Rect(KeyWidth, RulerHeight, w, h)))
        using (dc.PushTransform(Matrix.CreateTranslation(KeyWidth, RulerHeight)))
        {
            DrawLines(dc, roll, project, w, h);
            DrawClips(dc, vm, roll, project, w, h);
            DrawPlayhead(dc, roll, vm.PositionTick, h);
        }

        // ── ルーラー ──
        using (dc.PushClip(new Rect(KeyWidth, 0, w, RulerHeight)))
        using (dc.PushTransform(Matrix.CreateTranslation(KeyWidth, 0)))
        {
            dc.DrawRectangle(RulerBrush, null, new Rect(0, 0, w, RulerHeight));
            DrawRuler(dc, roll, project, w);
            DrawPlayhead(dc, roll, vm.PositionTick, RulerHeight);
        }

        // ── 左の欄（ピアノロールの鍵盤の位置）──
        dc.DrawRectangle(RulerBrush, null, new Rect(0, RulerHeight, KeyWidth, h));
        dc.DrawText(Text("音声", 11), new Point(6, RulerHeight + 4));
        int line = 0;
        foreach (string hint in ClipHints.Lines)
        {
            dc.DrawText(Text(hint, 9), new Point(4, RulerHeight + 24 + (14 * line++)));
        }
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is { } old)
        {
            old.PianoRoll.Invalidated -= OnInvalidated;
            old.AudioClipEditor.Invalidated -= OnInvalidated;
        }

        _vm = DataContext as SequencerViewModel;
        if (_vm is { } vm)
        {
            vm.PianoRoll.Invalidated += OnInvalidated;
            vm.AudioClipEditor.Invalidated += OnInvalidated;
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm is { } menuVm && e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            e.Handled = OpenClipMenu(menuVm, e.GetPosition(this));
            return;
        }

        if (_vm is not { } vm || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        Point p = e.GetPosition(this);
        if (p.X < KeyWidth)
        {
            return;
        }

        double x = p.X - KeyWidth;
        if (p.Y < RulerHeight)
        {
            _draggingRuler = true;
            vm.Seek(SnapTick(vm.PianoRoll.XToTick(x), vm.PianoRoll.GridTicks));
        }
        else if (e.ClickCount == 2)
        {
            vm.AudioClipEditor.DoubleClick(x, p.Y - RulerHeight);
        }
        else
        {
            _draggingClip = vm.AudioClipEditor.MouseDown(x, p.Y - RulerHeight);
        }

        if (_draggingRuler || _draggingClip)
        {
            e.Pointer.Capture(this);
        }

        e.Handled = true;
    }

    /// <summary>最後に開いた右クリックのメニュー（テスト用）</summary>
    internal ContextMenu? LastContextMenu { get; private set; }

    /// <summary>
    /// クリップの右クリックで、曲のテンポに合わせる設定のメニューを出す（Issue #166）。
    /// 左の欄・ルーラー・ドラッグ中・クリップの外では何もしない。開いたら true。
    /// </summary>
    internal bool OpenClipMenu(SequencerViewModel vm, Point p)
    {
        if (p.X < KeyWidth || p.Y < RulerHeight || _draggingClip || _draggingRuler)
        {
            return false;
        }

        IReadOnlyList<PianoRollMenuItem> items = vm.ClipMenuAt(p.X - KeyWidth);
        if (items.Count == 0)
        {
            return false;
        }

        var menu = new ContextMenu { ItemsSource = PianoRollControl.ToMenuItems(items), Placement = PlacementMode.Pointer };
        LastContextMenu = menu;
        menu.Open(this);
        return true;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_vm is not { } vm)
        {
            return;
        }

        Point p = e.GetPosition(this);
        double x = p.X - KeyWidth;
        if (_draggingRuler)
        {
            vm.Seek(SnapTick(vm.PianoRoll.XToTick(Math.Max(0, x)), vm.PianoRoll.GridTicks));
        }
        else if (_draggingClip)
        {
            vm.AudioClipEditor.MouseMove(x, p.Y - RulerHeight);
        }
        else
        {
            Cursor = p.Y >= RulerHeight ? CursorFor(vm.AudioClipEditor.PartAt(x, p.Y - RulerHeight)) : null;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndDrag(commit: true);
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag(commit: false);
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_vm is not { } vm)
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        switch (ClassifyWheel(KeyMapping.IsCtrl(e.KeyModifiers, Os), e.Delta.X, e.Delta.Y))
        {
            case WheelAction.Zoom:
                roll.ZoomAt(e.Delta.Y > 0 ? 1.25 : 0.8, Math.Max(0, e.GetPosition(this).X - KeyWidth));
                break;
            case WheelAction.ScrollTime:
                roll.ScrollTick = Math.Max(0, roll.ScrollTick - (ScrollAmount(e.Delta.X, e.Delta.Y) / roll.PixelsPerTick / 4));
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>押した場所に合わせたカーソル（移動・端は左右、音量は上下、フェードは手）。</summary>
    internal static Cursor? CursorFor(ClipPart part) => part switch
    {
        ClipPart.Move or ClipPart.TrimStart or ClipPart.TrimEnd => MoveCursor,
        ClipPart.Gain => GainCursor,
        ClipPart.FadeIn or ClipPart.FadeOut => FadeCursor,
        _ => null,
    };

    private static FormattedText Text(string s, double size) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, TextBrush);

    private static void DrawPlayhead(DrawingContext dc, PianoRollViewModel roll, long tick, double h)
    {
        double x = Math.Round(roll.TickToX(Math.Max(0, tick))) + 0.5;
        dc.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, h));
    }

    private static void DrawLines(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w, double h)
    {
        // 拍子の変化点（Issue #164）でもずれないよう、小節ごとの拍子で線を引く
        foreach ((long t, GridLineKind kind) in project.BuildTimeline().GridLines((long)roll.ScrollTick, (long)roll.XToTick(w), 0, roll.PixelsPerTick))
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            dc.DrawLine(kind == GridLineKind.Bar ? BarPen : BeatPen, new Point(x, 0), new Point(x, h));
        }
    }

    private static void DrawRuler(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w)
    {
        BarTimeline timeline = project.BuildTimeline();
        long labelEvery = LabelEvery(timeline.TicksPerBar, roll.PixelsPerTick);
        foreach ((long index, long t) in timeline.BarsBetween((long)roll.ScrollTick, (long)roll.XToTick(w)))
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            dc.DrawLine(BarPen, new Point(x, RulerHeight / 2), new Point(x, RulerHeight));
            if (index % labelEvery == 0)
            {
                dc.DrawText(Text((index + 1).ToString(CultureInfo.InvariantCulture), 11), new Point(x + 3, 2));
            }
        }

        // テンポ・拍子の変化の印（Issue #164）
        TimeMarkPainter.Draw(dc, project, roll.TickToX, (long)roll.ScrollTick, (long)roll.XToTick(w), RulerHeight);
        TimeMarkPainter.DrawMarkers(dc, project, roll.TickToX, (long)roll.ScrollTick, (long)roll.XToTick(w));
    }

    /// <summary>クリップを描く（四角の中に波形と名前。読めないファイルは赤くして知らせる）。</summary>
    private static void DrawClips(DrawingContext dc, SequencerViewModel vm, PianoRollViewModel roll, SequencerProject project, double w, double h)
    {
        AudioClipEditor editor = vm.AudioClipEditor;
        if (editor.Track is not { } track)
        {
            return;
        }

        IBrush fill = TrackColorConverter.BrushFor(project.ColorIndexOf(Math.Max(0, project.Tracks.IndexOf(track))), TrackColorShade.Base);
        double clipHeight = Math.Max(10, h - (ClipPadding * 2));
        foreach (AudioClipRegion clip in track.Clips)
        {
            AudioClipState state = editor.Display(clip);
            long start = state.StartTick;
            long end = editor.DisplayEndTick(clip);
            double x1 = roll.TickToX(start);
            double x2 = Math.Max(x1 + 2, roll.TickToX(end));
            if (!ChordLaneControl.IsInView(x1, x2, w))
            {
                continue;
            }

            AudioClipData? data = vm.AudioClips.Get(clip.FilePath);

            // テンポの変化点（Issue #164）がクリップの中にあっても、クリップの四角に合わせて波形を描く
            double secondsPerTick = project.SecondsPerTick(clip, start, state.DurationSeconds);
            var rect = new Rect(x1, ClipPadding, x2 - x1, clipHeight);
            bool selected = ReferenceEquals(clip, editor.Selected);
            dc.DrawRectangle(data is null ? MissingBrush : fill, selected ? SelectedPen : ClipPen, rect, 3, 3);
            using (dc.PushClip(rect))
            {
                if (data is not null)
                {
                    double half = (clipHeight / 2) - 2;
                    DrawWave(dc, roll, data, start, state.OffsetSeconds, secondsPerTick, Math.Max(0, x1), Math.Min(w, x2), ClipPadding + (clipHeight / 2), half * ClipHints.WaveScale(state.GainDb), half);
                }

                DrawFades(dc, state, x1, x2, ClipPadding, clipHeight, roll.PixelsPerTick / secondsPerTick, selected);
                dc.DrawText(Text(ClipHints.Label(ClipHints.TempoMark(clip, ClipLabel(clip.Name, data is null)), state.GainDb), 11), new Point(x1 + 4, ClipPadding + 2));
            }
        }
    }

    /// <summary>フェードの線（端から上端のつまみまで）と影、選択中はつまみの四角を描く。</summary>
    private static void DrawFades(DrawingContext dc, AudioClipState state, double x1, double x2, double top, double height, double pixelsPerSecond, bool selected)
    {
        double bottom = top + height;
        double fadeIn = x1 + (state.FadeInSeconds * pixelsPerSecond);
        double fadeOut = x2 - (state.FadeOutSeconds * pixelsPerSecond);
        if (state.FadeInSeconds > 0)
        {
            dc.DrawGeometry(FadeShade, null, Triangle(new Point(x1, top), new Point(fadeIn, top), new Point(x1, bottom)));
            dc.DrawLine(FadePen, new Point(x1, bottom), new Point(fadeIn, top));
        }

        if (state.FadeOutSeconds > 0)
        {
            dc.DrawGeometry(FadeShade, null, Triangle(new Point(x2, top), new Point(fadeOut, top), new Point(x2, bottom)));
            dc.DrawLine(FadePen, new Point(fadeOut, top), new Point(x2, bottom));
        }

        if (selected)
        {
            const double size = 7;
            dc.DrawRectangle(HandleBrush, ClipPen, new Rect(fadeIn - (size / 2), top, size, size));
            dc.DrawRectangle(HandleBrush, ClipPen, new Rect(fadeOut - (size / 2), top, size, size));
        }
    }

    private static StreamGeometry Triangle(Point a, Point b, Point c)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(a, true);
            g.LineTo(b);
            g.LineTo(c);
            g.EndFigure(true);
        }

        return geometry;
    }

    /// <summary>見えている範囲だけ、1ピクセルごとのピークを縦線で描く（使い始めの分ずらし、音量に合わせて高さを変える）。</summary>
    private static void DrawWave(DrawingContext dc, PianoRollViewModel roll, AudioClipData data, long startTick, double offsetSeconds, double secondsPerTick, double from, double to, double center, double half, double limit)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            for (double x = Math.Floor(from); x < to; x++)
            {
                double s0 = offsetSeconds + ((roll.XToTick(x) - startTick) * secondsPerTick);
                double s1 = offsetSeconds + ((roll.XToTick(x + 1) - startTick) * secondsPerTick);
                float peak = data.PeakBetween(s0, s1);
                if (peak <= 0)
                {
                    continue;
                }

                double dy = Math.Max(0.5, Math.Min(peak * half, limit));
                g.BeginFigure(new Point(x + 0.5, center - dy), false);
                g.LineTo(new Point(x + 0.5, center + dy));
                g.EndFigure(false);
            }
        }

        dc.DrawGeometry(null, WavePen, geometry);
    }

    private void OnInvalidated(object? sender, EventArgs e) => InvalidateVisual();

    private void EndDrag(bool commit)
    {
        if (_vm is { } vm && _draggingClip)
        {
            if (commit)
            {
                vm.AudioClipEditor.MouseUp();
            }
            else
            {
                vm.AudioClipEditor.CancelDrag();
            }
        }

        _draggingRuler = false;
        _draggingClip = false;
    }
}
