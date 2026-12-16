using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// 音声トラックを選んだときに、ピアノロールの代わりに出す打ち込み欄。クリップを波形で描き、
/// 押して選ぶ・ドラッグで移動／端の伸縮（グリッドに合わせる）・上端でフェードと音量・ダブルクリックで音量を戻す・
/// Delete で削除を <see cref="AudioClipEditor"/> に渡す（再生位置での分割は Ctrl+T のキー操作から）。
/// 右クリックで、曲のテンポに合わせる設定のメニューを出す（Issue #166）。
/// 時間軸（表示位置・拡大率・ルーラー）はピアノロールと同じ寸法・同じ値を使う。
/// </summary>
public sealed class AudioClipLaneControl : FrameworkElement
{
    private static readonly Brush Background = Frozen(new SolidColorBrush(Color.FromRgb(0x26, 0x28, 0x2E)));
    private static readonly Brush RulerBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x33, 0x36, 0x3D)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)));
    private static readonly Brush MissingBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x90, 0x80, 0x30, 0x30)));
    private static readonly Pen BarPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x70, 0x74, 0x7C)), 1));
    private static readonly Pen BeatPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x48, 0x4B, 0x52)), 1));
    private static readonly Pen ClipPen = Frozen(new Pen(Brushes.Black, 1));
    private static readonly Pen SelectedPen = Frozen(new Pen(Brushes.White, 2));
    private static readonly Pen WavePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xE0, 0x10, 0x12, 0x16)), 1));
    private static readonly Pen FadePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)), 1));
    private static readonly Brush FadeShade = Frozen(new SolidColorBrush(Color.FromArgb(0x50, 0x00, 0x00, 0x00)));
    private static readonly Brush HandleBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0)));
    private static readonly Pen PlayheadPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly Typeface Font = new("Yu Gothic UI");

    private bool _draggingRuler;
    private bool _draggingClip;

    /// <summary>作成する。</summary>
    public AudioClipLaneControl()
    {
        Focusable = true;
        ClipToBounds = true;
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is SequencerViewModel oldVm)
            {
                oldVm.PianoRoll.Invalidated -= OnInvalidated;
                oldVm.AudioClipEditor.Invalidated -= OnInvalidated;
            }

            if (e.NewValue is SequencerViewModel newVm)
            {
                newVm.PianoRoll.Invalidated += OnInvalidated;
                newVm.AudioClipEditor.Invalidated += OnInvalidated;
            }

            InvalidateVisual();
        };
    }

    private SequencerViewModel? Vm => DataContext as SequencerViewModel;

    private double LaneWidth => Math.Max(0, ActualWidth - PianoRollControl.KeyWidth);

    private double LaneHeight => Math.Max(0, ActualHeight - PianoRollControl.RulerHeight);

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Vm is not { } vm || ActualWidth <= PianoRollControl.KeyWidth || ActualHeight <= PianoRollControl.RulerHeight)
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        SequencerProject project = vm.Document.Project;
        double w = LaneWidth;
        double h = LaneHeight;
        double left = PianoRollControl.KeyWidth;
        double top = PianoRollControl.RulerHeight;

        // ── クリップの領域 ──
        dc.PushClip(new RectangleGeometry(new Rect(left, top, w, h)));
        dc.PushTransform(new TranslateTransform(left, top));
        DrawLines(dc, roll, project, w, h);
        DrawClips(dc, vm, roll, project, w, h);
        DrawPlayhead(dc, roll, vm.PositionTick, h);
        dc.Pop();
        dc.Pop();

        // ── ルーラー ──
        dc.PushClip(new RectangleGeometry(new Rect(left, 0, w, top)));
        dc.PushTransform(new TranslateTransform(left, 0));
        dc.DrawRectangle(RulerBrush, null, new Rect(0, 0, w, top));
        DrawRuler(dc, roll, project, w);
        DrawPlayhead(dc, roll, vm.PositionTick, top);
        dc.Pop();
        dc.Pop();

        // ── 左の欄（ピアノロールの鍵盤の位置）──
        dc.DrawRectangle(RulerBrush, null, new Rect(0, top, left, h));
        dc.DrawText(Text("音声", 11), new Point(6, top + 4));
        int line = 0;
        foreach (string hint in ClipHints.Lines)
        {
            dc.DrawText(Text(hint, 9), new Point(4, top + 24 + (14 * line++)));
        }
    }

    /// <inheritdoc />
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (Vm is { } menuVm && e.ChangedButton == MouseButton.Right)
        {
            OpenClipMenu(menuVm, e);
            return;
        }

        if (Vm is not { } vm || e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        Focus();
        Point p = e.GetPosition(this);
        if (p.X < PianoRollControl.KeyWidth)
        {
            return;
        }

        double x = p.X - PianoRollControl.KeyWidth;
        if (p.Y < PianoRollControl.RulerHeight)
        {
            _draggingRuler = true;
            vm.Seek(SnapTick(vm, vm.PianoRoll.XToTick(x)));
        }
        else if (e.ClickCount == 2)
        {
            vm.AudioClipEditor.DoubleClick(x, p.Y - PianoRollControl.RulerHeight);
        }
        else
        {
            _draggingClip = vm.AudioClipEditor.MouseDown(x, p.Y - PianoRollControl.RulerHeight);
        }

        if (_draggingRuler || _draggingClip)
        {
            CaptureMouse();
        }

        e.Handled = true;
    }

    /// <summary>クリップの右クリックで、曲のテンポに合わせる設定のメニューを出す（Issue #166。クリップの外では何もしない）。</summary>
    private void OpenClipMenu(SequencerViewModel vm, MouseButtonEventArgs e)
    {
        Point p = e.GetPosition(this);
        if (p.X < PianoRollControl.KeyWidth || p.Y < PianoRollControl.RulerHeight || _draggingClip || _draggingRuler)
        {
            return;
        }

        IReadOnlyList<PianoRollMenuItem> items = vm.ClipMenuAt(p.X - PianoRollControl.KeyWidth);
        if (items.Count == 0)
        {
            return;
        }

        var menu = new ContextMenu { PlacementTarget = this, Placement = PlacementMode.MousePoint };
        foreach (object item in PianoRollControl.ToMenuItems(items))
        {
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Vm is not { } vm)
        {
            return;
        }

        Point p = e.GetPosition(this);
        double x = p.X - PianoRollControl.KeyWidth;
        double y = p.Y - PianoRollControl.RulerHeight;
        if (_draggingRuler)
        {
            vm.Seek(SnapTick(vm, vm.PianoRoll.XToTick(Math.Max(0, x))));
        }
        else if (_draggingClip)
        {
            vm.AudioClipEditor.MouseMove(x, y);
        }
        else
        {
            Cursor = y >= 0 ? CursorFor(vm.AudioClipEditor.PartAt(x, y)) : null;
        }
    }

    /// <inheritdoc />
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        EndDrag(commit: true);
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndDrag(commit: false);
    }

    /// <inheritdoc />
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Vm is not { } vm)
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            roll.ZoomAt(e.Delta > 0 ? 1.25 : 0.8, Math.Max(0, e.GetPosition(this).X - PianoRollControl.KeyWidth));
        }
        else
        {
            // 縦方向の行はないので、ホイールは横スクロールにする
            roll.ScrollTick = Math.Max(0, roll.ScrollTick - (e.Delta / roll.PixelsPerTick / 4));
        }

        e.Handled = true;
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>押した場所に合わせたカーソル（移動・端は左右、音量は上下、フェードは手）。</summary>
    private static Cursor? CursorFor(ClipPart part) => part switch
    {
        ClipPart.Move or ClipPart.TrimStart or ClipPart.TrimEnd => Cursors.SizeWE,
        ClipPart.Gain => Cursors.SizeNS,
        ClipPart.FadeIn or ClipPart.FadeOut => Cursors.Hand,
        _ => null,
    };

    private static long SnapTick(SequencerViewModel vm, double tick) =>
        Math.Max(0, Editing.Quantizer.Round((long)Math.Round(tick), vm.PianoRoll.GridTicks));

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

    private void OnInvalidated(object? sender, EventArgs e) => InvalidateVisual();

    private void EndDrag(bool commit)
    {
        if (Vm is { } vm && _draggingClip)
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

        bool captured = _draggingRuler || _draggingClip;
        _draggingRuler = false;
        _draggingClip = false;
        if (captured && IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }
    }

    private FormattedText Text(string s, double size) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void DrawRuler(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w)
    {
        BarTimeline timeline = project.BuildTimeline();
        long labelEvery = Math.Max(1, (long)Math.Ceiling(30 / (timeline.TicksPerBar * roll.PixelsPerTick)));
        foreach ((long index, long t) in timeline.BarsBetween((long)roll.ScrollTick, (long)roll.XToTick(w)))
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            dc.DrawLine(BarPen, new Point(x, PianoRollControl.RulerHeight / 2), new Point(x, PianoRollControl.RulerHeight));
            if (index % labelEvery == 0)
            {
                dc.DrawText(Text((index + 1).ToString(CultureInfo.InvariantCulture), 11), new Point(x + 3, 2));
            }
        }

        // テンポ・拍子の変化の印（Issue #164）
        TimeMarkPainter.Draw(dc, project, roll.TickToX, (long)roll.ScrollTick, (long)roll.XToTick(w), PianoRollControl.RulerHeight, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        TimeMarkPainter.DrawMarkers(dc, project, roll.TickToX, (long)roll.ScrollTick, (long)roll.XToTick(w), VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    /// <summary>クリップを描く（四角の中に波形と名前。読めないファイルは赤くして知らせる）。</summary>
    private void DrawClips(DrawingContext dc, SequencerViewModel vm, PianoRollViewModel roll, SequencerProject project, double w, double h)
    {
        AudioClipEditor editor = vm.AudioClipEditor;
        if (editor.Track is not { } track)
        {
            return;
        }

        int index = project.Tracks.IndexOf(track);
        Brush fill = ThemeBrushes.Create(TrackColors.ForIndex(project.ColorIndexOf(Math.Max(0, index))));
        const double pad = AudioClipEditor.ClipTop;
        double clipTop = pad;
        double clipHeight = Math.Max(10, h - (pad * 2));
        foreach (AudioClipRegion clip in track.Clips)
        {
            AudioClipState state = editor.Display(clip);
            long start = state.StartTick;
            long end = editor.DisplayEndTick(clip);
            double x1 = roll.TickToX(start);
            double x2 = Math.Max(x1 + 2, roll.TickToX(end));
            if (x2 < 0 || x1 > w)
            {
                continue;
            }

            AudioClipData? data = vm.AudioClips.Get(clip.FilePath);

            // テンポの変化点（Issue #164）がクリップの中にあっても、クリップの四角に合わせて波形を描く
            double secondsPerTick = project.SecondsPerTick(clip, start, state.DurationSeconds);
            bool selected = ReferenceEquals(clip, editor.Selected);
            var rect = new Rect(x1, clipTop, x2 - x1, clipHeight);
            dc.DrawRoundedRectangle(data is null ? MissingBrush : fill, selected ? SelectedPen : ClipPen, rect, 3, 3);
            dc.PushClip(new RectangleGeometry(rect));
            if (data is not null)
            {
                double half = (clipHeight / 2) - 2;
                DrawWave(dc, roll, data, start, state.OffsetSeconds, secondsPerTick, Math.Max(0, x1), Math.Min(w, x2), clipTop + (clipHeight / 2), half * ClipHints.WaveScale(state.GainDb), half);
            }

            DrawFades(dc, state, x1, x2, clipTop, clipHeight, 1 / secondsPerTick * roll.PixelsPerTick, selected);
            string label = ClipHints.Label(ClipHints.TempoMark(clip, data is null ? $"{clip.Name}（ファイルが見つかりません）" : clip.Name), state.GainDb);
            dc.DrawText(Text(label, 11), new Point(x1 + 4, clipTop + 2));
            dc.Pop();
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
            g.BeginFigure(a, true, true);
            g.LineTo(b, false, false);
            g.LineTo(c, false, false);
        }

        geometry.Freeze();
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
                g.BeginFigure(new Point(x + 0.5, center - dy), false, false);
                g.LineTo(new Point(x + 0.5, center + dy), true, false);
            }
        }

        geometry.Freeze();
        dc.DrawGeometry(null, WavePen, geometry);
    }
}
