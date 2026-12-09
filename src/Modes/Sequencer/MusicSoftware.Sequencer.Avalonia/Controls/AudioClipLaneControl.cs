using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Theme;
using static MusicSoftware.Sequencer.Avalonia.Controls.PianoRollLayout;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// 音声トラックを選んだときに、ピアノロールの代わりに出す打ち込み欄（WPF 版と同じ）。クリップを波形で描き、
/// 押して選ぶ・ドラッグで移動（グリッドに合わせる）を <see cref="AudioClipEditor"/> に渡す（Delete での削除はキー操作から）。
/// 時間軸（表示位置・拡大率・ルーラー）はピアノロールと同じ寸法・同じ値を使う。
/// </summary>
public sealed class AudioClipLaneControl : Control
{
    /// <summary>クリップの上下の余白</summary>
    public const double ClipPadding = 6;

    private static readonly IBrush Background = new ImmutableSolidColorBrush(Color.FromRgb(0x26, 0x28, 0x2E));
    private static readonly IBrush RulerBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0x36, 0x3D));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD));
    private static readonly IBrush MissingBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0x80, 0x30, 0x30));
    private static readonly IPen BarPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x70, 0x74, 0x7C)), 1);
    private static readonly IPen BeatPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x48, 0x4B, 0x52)), 1);
    private static readonly IPen ClipPen = new ImmutablePen(Brushes.Black.ToImmutable(), 1);
    private static readonly IPen SelectedPen = new ImmutablePen(Brushes.White.ToImmutable(), 2);
    private static readonly IPen WavePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0xE0, 0x10, 0x12, 0x16)), 1);
    private static readonly IPen PlayheadPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly Typeface Font = new(FontFamily.Default);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeWestEast);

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
        dc.DrawText(Text("ドラッグ：移動", 9), new Point(4, RulerHeight + 24));
        dc.DrawText(Text("Delete：削除", 9), new Point(4, RulerHeight + 38));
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
        else
        {
            _draggingClip = vm.AudioClipEditor.MouseDown(x);
        }

        if (_draggingRuler || _draggingClip)
        {
            e.Pointer.Capture(this);
        }

        e.Handled = true;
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
            vm.AudioClipEditor.MouseMove(x);
        }
        else
        {
            Cursor = p.Y >= RulerHeight && vm.AudioClipEditor.HitTest(x) is not null ? MoveCursor : null;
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

    private static FormattedText Text(string s, double size) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, TextBrush);

    private static void DrawPlayhead(DrawingContext dc, PianoRollViewModel roll, long tick, double h)
    {
        double x = Math.Round(roll.TickToX(Math.Max(0, tick))) + 0.5;
        dc.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, h));
    }

    private static void DrawLines(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w, double h)
    {
        long beat = project.TicksPerBeat;
        long bar = project.TicksPerBar;
        long step = LineStep(beat, bar, roll.PixelsPerTick);
        long first = (long)Math.Floor(roll.ScrollTick / step) * step;
        long last = (long)roll.XToTick(w);
        for (long t = first; t <= last; t += step)
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            dc.DrawLine(t % bar == 0 ? BarPen : BeatPen, new Point(x, 0), new Point(x, h));
        }
    }

    private static void DrawRuler(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w)
    {
        long bar = project.TicksPerBar;
        long first = (long)Math.Floor(roll.ScrollTick / bar) * bar;
        long last = (long)roll.XToTick(w);
        long labelEvery = LabelEvery(bar, roll.PixelsPerTick);
        for (long t = first; t <= last; t += bar)
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            dc.DrawLine(BarPen, new Point(x, RulerHeight / 2), new Point(x, RulerHeight));
            long barNumber = (t / bar) + 1;
            if ((barNumber - 1) % labelEvery == 0)
            {
                dc.DrawText(Text(barNumber.ToString(CultureInfo.InvariantCulture), 11), new Point(x + 3, 2));
            }
        }
    }

    /// <summary>クリップを描く（四角の中に波形と名前。読めないファイルは赤くして知らせる）。</summary>
    private static void DrawClips(DrawingContext dc, SequencerViewModel vm, PianoRollViewModel roll, SequencerProject project, double w, double h)
    {
        AudioClipEditor editor = vm.AudioClipEditor;
        if (editor.Track is not { } track)
        {
            return;
        }

        IBrush fill = TrackColorConverter.BrushFor(Math.Max(0, project.Tracks.IndexOf(track)), TrackColorShade.Base);
        double secondsPerTick = SecondsPerTick(project);
        double clipHeight = Math.Max(10, h - (ClipPadding * 2));
        foreach (AudioClipRegion clip in track.Clips)
        {
            long start = editor.DisplayStartTick(clip);
            long end = editor.DisplayEndTick(clip);
            double x1 = roll.TickToX(start);
            double x2 = Math.Max(x1 + 2, roll.TickToX(end));
            if (!ChordLaneControl.IsInView(x1, x2, w))
            {
                continue;
            }

            AudioClipData? data = vm.AudioClips.Get(clip.FilePath);
            var rect = new Rect(x1, ClipPadding, x2 - x1, clipHeight);
            dc.DrawRectangle(data is null ? MissingBrush : fill, ReferenceEquals(clip, editor.Selected) ? SelectedPen : ClipPen, rect, 3, 3);
            using (dc.PushClip(rect))
            {
                if (data is not null)
                {
                    DrawWave(dc, roll, data, start, secondsPerTick, Math.Max(0, x1), Math.Min(w, x2), ClipPadding + (clipHeight / 2), (clipHeight / 2) - 2);
                }

                dc.DrawText(Text(ClipLabel(clip.Name, data is null), 11), new Point(x1 + 4, ClipPadding + 2));
            }
        }
    }

    /// <summary>見えている範囲だけ、1ピクセルごとのピークを縦線で描く。</summary>
    private static void DrawWave(DrawingContext dc, PianoRollViewModel roll, AudioClipData data, long startTick, double secondsPerTick, double from, double to, double center, double half)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            for (double x = Math.Floor(from); x < to; x++)
            {
                double s0 = (roll.XToTick(x) - startTick) * secondsPerTick;
                double s1 = (roll.XToTick(x + 1) - startTick) * secondsPerTick;
                float peak = data.PeakBetween(s0, s1);
                if (peak <= 0)
                {
                    continue;
                }

                double dy = Math.Max(0.5, peak * half);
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
