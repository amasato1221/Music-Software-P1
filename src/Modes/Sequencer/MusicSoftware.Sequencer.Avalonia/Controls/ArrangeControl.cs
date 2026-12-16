using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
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
using MusicSoftware.Shared.Avalonia.Automation;
using MusicSoftware.Shared.Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Theme;
using static MusicSoftware.Sequencer.ViewModels.ArrangeViewModel;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// アレンジ画面（Issue #160。WPF 版と同じ見た目と操作）：全トラックを 1 行ずつ時間軸に並べて描き、マウス操作を ViewModel に渡す。
/// 座標の計算と欄の判定は <see cref="ArrangeViewModel"/> にあり、ここは描画とマウスの受け渡しだけを行う。
/// </summary>
public sealed class ArrangeControl : Control
{
    /// <summary>読み上げソフト用の名前</summary>
    public const string AccessibleName = "アレンジ";

    private static readonly IBrush Background = new ImmutableSolidColorBrush(Color.FromRgb(0x26, 0x28, 0x2E));
    private static readonly IBrush AltRow = new ImmutableSolidColorBrush(Color.FromRgb(0x2A, 0x2C, 0x33));
    private static readonly IBrush SelectedRow = new ImmutableSolidColorBrush(Color.FromArgb(0x40, 0x5A, 0x8F, 0xD8));
    private static readonly IBrush HeaderBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x30, 0x33, 0x3A));
    private static readonly IBrush RulerBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0x36, 0x3D));
    private static readonly IBrush ChordBackground = new ImmutableSolidColorBrush(Color.FromRgb(0x2C, 0x2F, 0x36));
    private static readonly IBrush MarkerBackground = new ImmutableSolidColorBrush(Color.FromRgb(0x2E, 0x30, 0x37));
    private static readonly IBrush MarkerBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xE0, 0xB0, 0x40));
    private static readonly IBrush ChordBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x3E, 0x6B, 0x5A));
    private static readonly IBrush LoopBrush = ThemeBrushes.Create(DawPalette.Solo.WithAlpha(0x70));
    private static readonly IBrush LoopOffBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0x90, 0x90, 0x90));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD));
    private static readonly IBrush DimTextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80));
    private static readonly IBrush DarkTextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10));
    private static readonly IBrush MiniNoteBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xC0, 0x10, 0x12, 0x16));
    private static readonly IBrush MissingBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x5A, 0x3A, 0x3A));
    private static readonly IPen BarPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x3C, 0x3F, 0x46)), 1);
    private static readonly IPen RulerBarPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x70, 0x74, 0x7C)), 1);
    private static readonly IPen RowPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x1A, 0x1C, 0x20)), 1);
    private static readonly IPen RegionPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0x00, 0x00, 0x00)), 1);
    private static readonly IPen SelectedRegionPen = new ImmutablePen(Brushes.White.ToImmutable(), 1.5);
    private static readonly IPen WavePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0xC0, 0x10, 0x12, 0x16)), 1);
    private static readonly IPen PlayheadPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly Typeface Font = new(FontFamily.Default);
    private static readonly IBrush?[] RegionBrushes = new IBrush?[TrackColors.Count];
    private static readonly IBrush?[] DimRegionBrushes = new IBrush?[TrackColors.Count];

    private SequencerViewModel? _vm;
    private bool _rulerDrag;
    private bool _shift;
    private long _rulerDownTick;

    /// <summary>作成する。</summary>
    public ArrangeControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    /// <summary>表示範囲が変わった（スクロールバーの更新用）</summary>
    public event EventHandler? ViewChanged;

    /// <summary>最後に開いた右クリックメニュー（テスト用）</summary>
    internal ContextMenu? LastContextMenu { get; private set; }

    /// <summary>Ctrl の判定に使う OS（Mac は ⌘ を Ctrl とみなす）。テストで切り替える。</summary>
    internal OsKind Os { get; set; } = OsInfo.Current;

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new NamedControlAutomationPeer(this, AccessibleName);

    /// <inheritdoc />
    public override void Render(DrawingContext dc)
    {
        Size size = Bounds.Size;
        dc.DrawRectangle(Background, null, new Rect(size));
        if (_vm is not { } vm || size.Width <= HeaderWidth || size.Height <= RowsTop)
        {
            return;
        }

        ArrangeViewModel arrange = vm.Arrange;
        SequencerProject project = vm.Document.Project;
        double w = size.Width - HeaderWidth;
        double h = size.Height - RowsTop;

        // ── 行（時間軸） ──
        using (dc.PushClip(new Rect(HeaderWidth, RowsTop, w, h)))
        using (dc.PushTransform(Matrix.CreateTranslation(HeaderWidth, RowsTop)))
        {
            DrawRowBackgrounds(dc, arrange, w, h);
            DrawBarLines(dc, arrange, w, h);
            DrawLoop(dc, arrange, project.Loop, h, inRuler: false);
            DrawRegions(dc, vm, arrange, project, w, h);
            DrawPlayhead(dc, arrange, vm.PositionTick, h);
        }

        // ── 行の頭 ──
        using (dc.PushClip(new Rect(0, RowsTop, HeaderWidth, h)))
        using (dc.PushTransform(Matrix.CreateTranslation(0, RowsTop)))
        {
            DrawHeaders(dc, arrange, h);
        }

        // ── ルーラー ──
        dc.DrawRectangle(RulerBrush, null, new Rect(0, 0, size.Width, RulerHeight));
        dc.DrawText(Text("小節", 11, DimTextBrush), new Point(6, 5));
        using (dc.PushClip(new Rect(HeaderWidth, 0, w, RulerHeight)))
        using (dc.PushTransform(Matrix.CreateTranslation(HeaderWidth, 0)))
        {
            DrawLoop(dc, arrange, project.Loop, RulerHeight, inRuler: true);
            DrawRuler(dc, arrange, w);
            DrawPlayhead(dc, arrange, vm.PositionTick, RulerHeight);
        }

        // ── マーカー（Issue #163） ──
        dc.DrawRectangle(MarkerBackground, null, new Rect(0, RulerHeight, size.Width, MarkerLaneHeight));
        dc.DrawText(Text("マーカー", 11, DimTextBrush), new Point(6, RulerHeight + 2));
        using (dc.PushClip(new Rect(HeaderWidth, RulerHeight, w, MarkerLaneHeight)))
        using (dc.PushTransform(Matrix.CreateTranslation(HeaderWidth, RulerHeight)))
        {
            DrawLoop(dc, arrange, project.Loop, MarkerLaneHeight, inRuler: false);
            DrawMarkers(dc, arrange, project, w);
        }

        // ── コードトラック ──
        dc.DrawRectangle(ChordBackground, null, new Rect(0, ChordLaneTop, size.Width, ChordLaneHeight));
        dc.DrawText(Text("コード", 11, DimTextBrush), new Point(6, ChordLaneTop + 3));
        using (dc.PushClip(new Rect(HeaderWidth, ChordLaneTop, w, ChordLaneHeight)))
        using (dc.PushTransform(Matrix.CreateTranslation(HeaderWidth, ChordLaneTop)))
        {
            DrawChords(dc, vm, arrange, w);
        }
    }

    /// <summary>再生位置が見えるようにスクロールする（再生中に呼ぶ）。</summary>
    public void FollowPlayhead(long tick)
    {
        if (_vm is { } vm && !vm.Arrange.FollowPlayhead(tick))
        {
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is { } old)
        {
            old.Arrange.Invalidated -= OnInvalidated;
            old.Accompaniment.ChordTrackChanged -= OnChordsChanged;
        }

        _vm = DataContext as SequencerViewModel;
        if (_vm is { } vm)
        {
            vm.Arrange.Invalidated += OnInvalidated;
            vm.Accompaniment.ChordTrackChanged += OnChordsChanged;
            vm.Arrange.SetViewSize(Bounds.Width, Bounds.Height);
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _vm?.Arrange.SetViewSize(e.NewSize.Width, e.NewSize.Height);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        PointerPointProperties props = e.GetCurrentPoint(this).Properties;
        if (_vm is not { } vm || !(props.IsLeftButtonPressed || props.IsRightButtonPressed))
        {
            return;
        }

        Focus();
        Point p = e.GetPosition(this);
        _shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        ArrangeViewModel arrange = vm.Arrange;
        ArrangeHit hit = arrange.HitTest(p.X, p.Y, Bounds.Width, Bounds.Height);

        // ルーラーの右クリック・ダブルクリックでテンポ・拍子の変化点を編集する（Issue #164）。マーカーの帯の右クリックも同じメニュー（Issue #163）。
        // ほかの場所の右クリックは今までどおり何もしない
        bool rulerMenu = hit.Area == ArrangeArea.MarkerLane && props.IsRightButtonPressed;
        if (rulerMenu || (hit.Area == ArrangeArea.Ruler && (props.IsRightButtonPressed || e.ClickCount >= 2)))
        {
            long at = (long)arrange.XToTick(p.X - HeaderWidth);
            if (props.IsRightButtonPressed)
            {
                LastContextMenu = new ContextMenu { ItemsSource = PianoRollControl.ToMenuItems(vm.RulerMenu(at)), Placement = PlacementMode.Pointer };
                LastContextMenu.Open(this);
            }
            else
            {
                vm.EditTimeChangesAt(at);
            }

            e.Handled = true;
            return;
        }

        if (!props.IsLeftButtonPressed)
        {
            return;
        }

        switch (hit.Area)
        {
            case ArrangeArea.Ruler:
                _rulerDrag = true;
                _rulerDownTick = arrange.SnapToBeat(p.X - HeaderWidth);
                if (!_shift)
                {
                    vm.Seek(_rulerDownTick);
                }

                e.Pointer.Capture(this);
                break;
            case ArrangeArea.MarkerLane:
                // マーカーとマーカーの間をループ範囲（小節の操作の対象）にする
                vm.SelectSectionAt((long)arrange.XToTick(p.X - HeaderWidth));
                break;
            case ArrangeArea.ChordLane:
                vm.Accompaniment.SelectChordAt((long)arrange.XToTick(p.X - HeaderWidth));
                break;
            case ArrangeArea.Header:
            case ArrangeArea.Timeline:
                // ダブルクリックで帯のトラックをピアノロールで開く。1 回目のクリックでトラックを選ぶ
                if (e.ClickCount >= 2 && hit.Region is { } region)
                {
                    vm.OpenInPianoRoll(hit.Row, region.StartTick);
                }
                else
                {
                    arrange.SelectRow(hit.Row);
                }

                break;
            default:
                return;
        }

        e.Handled = true;
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_vm is { } vm && _rulerDrag && !_shift)
        {
            vm.Seek(vm.Arrange.SnapToBeat(e.GetPosition(this).X - HeaderWidth));
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_vm is { } vm && _rulerDrag && _shift)
        {
            // Shift+ドラッグでループ範囲を決める（ピアノロールと同じ）
            vm.SetLoopRange(_rulerDownTick, vm.Arrange.SnapToBeat(e.GetPosition(this).X - HeaderWidth));
        }

        _rulerDrag = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _rulerDrag = false;
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_vm is { } vm)
        {
            bool ctrl = KeyMapping.IsCtrl(e.KeyModifiers, Os);
            bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            e.Handled = vm.Arrange.Wheel(ctrl, shift, e.Delta.X, e.Delta.Y, e.GetPosition(this).X - HeaderWidth);
        }
    }

    private static int ColorIndex(int colorIndex) => ((colorIndex % TrackColors.Count) + TrackColors.Count) % TrackColors.Count;

    private static IBrush RegionBrush(int colorIndex, bool dimmed)
    {
        int i = ColorIndex(colorIndex);
        return dimmed
            ? DimRegionBrushes[i] ??= ThemeBrushes.Create(TrackColors.ForIndex(i).WithAlpha(0x50))
            : RegionBrushes[i] ??= ThemeBrushes.Create(TrackColors.ForIndex(i));
    }

    private static FormattedText Text(string s, double size, IBrush brush) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, brush);

    private void OnInvalidated(object? sender, EventArgs e)
    {
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnChordsChanged(object? sender, EventArgs e) => InvalidateVisual();

    private static void DrawRowBackgrounds(DrawingContext dc, ArrangeViewModel arrange, double w, double h)
    {
        for (int i = 0; i < arrange.Rows.Count; i++)
        {
            double top = arrange.RowTop(i);
            if (top + RowHeight < 0 || top > h)
            {
                continue;
            }

            if (i == arrange.SelectedTrackIndex)
            {
                dc.DrawRectangle(SelectedRow, null, new Rect(0, top, w, RowHeight));
            }
            else if (i % 2 == 1)
            {
                dc.DrawRectangle(AltRow, null, new Rect(0, top, w, RowHeight));
            }

            dc.DrawLine(RowPen, new Point(0, top + RowHeight - 0.5), new Point(w, top + RowHeight - 0.5));
        }
    }

    private static void DrawBarLines(DrawingContext dc, ArrangeViewModel arrange, double w, double h)
    {
        BarTimeline timeline = arrange.Timeline;

        // 小節の線は 4 ピクセルより狭くなるなら、番号と同じ間隔に間引く
        long every = timeline.TicksPerBar * arrange.PixelsPerTick >= 4 ? 1 : arrange.LabelEvery();
        foreach ((long _, long tick) in timeline.BarsBetween((long)arrange.ScrollTick, (long)arrange.XToTick(w), every))
        {
            double x = Math.Round(arrange.TickToX(tick)) + 0.5;
            dc.DrawLine(BarPen, new Point(x, 0), new Point(x, h));
        }
    }

    private static void DrawRuler(DrawingContext dc, ArrangeViewModel arrange, double w)
    {
        long every = arrange.LabelEvery();
        foreach ((long index, long tick) in arrange.Timeline.BarsBetween((long)arrange.ScrollTick, (long)arrange.XToTick(w), every))
        {
            double x = Math.Round(arrange.TickToX(tick)) + 0.5;
            dc.DrawLine(RulerBarPen, new Point(x, RulerHeight / 2), new Point(x, RulerHeight));
            dc.DrawText(Text((index + 1).ToString(CultureInfo.InvariantCulture), 11, TextBrush), new Point(x + 3, 2));
        }

        // テンポ・拍子の変化の印（Issue #164）
        TimeMarkPainter.Draw(dc, arrange.Project, arrange.TickToX, (long)arrange.ScrollTick, (long)arrange.XToTick(w), RulerHeight);
    }

    private static void DrawLoop(DrawingContext dc, ArrangeViewModel arrange, LoopRange loop, double h, bool inRuler)
    {
        if (loop.EndTick <= loop.StartTick || (!inRuler && !loop.Enabled))
        {
            return;
        }

        double x1 = arrange.TickToX(loop.StartTick);
        double x2 = arrange.TickToX(loop.EndTick);
        if (inRuler)
        {
            dc.DrawRectangle(loop.Enabled ? LoopBrush : LoopOffBrush, null, new Rect(x1, 0, Math.Max(1, x2 - x1), h / 2));
        }
        else
        {
            dc.DrawRectangle(LoopOffBrush, null, new Rect(x1, 0, Math.Max(1, x2 - x1), h));
        }
    }

    /// <summary>マーカーの印（縦の線と旗）と名前。</summary>
    private static void DrawMarkers(DrawingContext dc, ArrangeViewModel arrange, SequencerProject project, double w)
    {
        foreach (SongMarker marker in project.Markers)
        {
            double x = Math.Round(arrange.TickToX(marker.Tick)) + 0.5;
            if (x < -200 || x > w)
            {
                continue;
            }

            dc.DrawRectangle(MarkerBrush, null, new Rect(x, 2, 2, MarkerLaneHeight - 4));
            FormattedText label = Text(marker.Name, 11, MarkerBrush);
            dc.DrawText(label, new Point(x + 5, (MarkerLaneHeight - label.Height) / 2));
        }
    }

    private static void DrawPlayhead(DrawingContext dc, ArrangeViewModel arrange, long tick, double h)
    {
        double x = arrange.TickToX(tick);
        dc.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, h));
    }

    private static void DrawChords(DrawingContext dc, SequencerViewModel vm, ArrangeViewModel arrange, double w)
    {
        foreach (ChordRegion region in vm.Accompaniment.Regions)
        {
            double x1 = arrange.TickToX(region.StartTick);
            double x2 = arrange.TickToX(region.EndTick);
            if (x2 < 0 || x1 > w)
            {
                continue;
            }

            var rect = new Rect(x1, 2, Math.Max(1, x2 - x1 - 1), ChordLaneHeight - 4);
            dc.DrawRectangle(ChordBrush, RowPen, rect);
            FormattedText label = Text(region.Name, 11, TextBrush);
            if (label.Width + 6 <= rect.Width)
            {
                dc.DrawText(label, new Point(Math.Max(x1, 0) + 3, (ChordLaneHeight - label.Height) / 2));
            }
        }
    }

    private static void DrawHeaders(DrawingContext dc, ArrangeViewModel arrange, double h)
    {
        dc.DrawRectangle(HeaderBrush, null, new Rect(0, 0, HeaderWidth, h));
        foreach (ArrangeRow row in arrange.Rows)
        {
            double top = arrange.RowTop(row.TrackIndex);
            if (top + RowHeight < 0 || top > h)
            {
                continue;
            }

            if (row.TrackIndex == arrange.SelectedTrackIndex)
            {
                dc.DrawRectangle(SelectedRow, null, new Rect(0, top, HeaderWidth, RowHeight));
            }

            // トラック番号の色帯（トラック一覧と同じ色）
            dc.DrawRectangle(RegionBrush(row.ColorIndex, false), null, new Rect(4, top + 4, 22, RowHeight - 8), 2, 2);
            FormattedText number = Text((row.TrackIndex + 1).ToString(CultureInfo.InvariantCulture), 11, DarkTextBrush);
            dc.DrawText(number, new Point(15 - (number.Width / 2), top + ((RowHeight - number.Height) / 2)));
            string mark = row.IsAudio ? "♪ " : (row.IsDrum ? "🥁 " : string.Empty);
            FormattedText name = Text(mark + row.Name, 12, row.IsDimmed ? DimTextBrush : TextBrush);
            name.MaxTextWidth = HeaderWidth - 36;
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(name, new Point(32, top + ((RowHeight - name.Height) / 2)));
            dc.DrawLine(RowPen, new Point(0, top + RowHeight - 0.5), new Point(HeaderWidth, top + RowHeight - 0.5));
        }
    }

    private static void DrawRegions(DrawingContext dc, SequencerViewModel vm, ArrangeViewModel arrange, SequencerProject project, double w, double h)
    {
        foreach (ArrangeRow row in arrange.Rows)
        {
            double top = arrange.RowTop(row.TrackIndex) + 3;
            double height = RowHeight - 7;
            if (top + height < 0 || top > h)
            {
                continue;
            }

            bool selected = row.TrackIndex == arrange.SelectedTrackIndex;
            foreach (ArrangeRegion region in row.Regions)
            {
                double x1 = arrange.TickToX(region.StartTick);
                double x2 = Math.Max(x1 + 2, arrange.TickToX(region.EndTick));
                if (x2 < 0 || x1 > w)
                {
                    continue;
                }

                var rect = new Rect(x1, top, x2 - x1, height);
                AudioClipData? data = region.Clip is { } clip ? vm.AudioClips.Get(clip.FilePath) : null;
                IBrush fill = region.Clip is not null && data is null ? MissingBrush : RegionBrush(row.ColorIndex, row.IsDimmed);
                dc.DrawRectangle(fill, selected ? SelectedRegionPen : RegionPen, rect, 3, 3);
                using (dc.PushClip(rect))
                {
                    if (region.Clip is { } audio && data is not null)
                    {
                        double half = (height / 2) - 2;
                        DrawWave(dc, arrange, data, audio, project.SecondsPerTick(audio, audio.StartTick, audio.DurationSeconds), Math.Max(0, x1), Math.Min(w, x2), top + (height / 2), half);
                    }
                    else
                    {
                        foreach (MiniNote note in region.Notes)
                        {
                            double nx = x1 + (note.X * (x2 - x1));
                            double nw = Math.Max(1.5, note.Width * (x2 - x1));
                            dc.DrawRectangle(MiniNoteBrush, null, new Rect(nx, top + 12 + (note.Y * (height - 15)), nw, 2.5));
                        }
                    }

                    string label = region.Clip is { } c ? c.Name : row.Name;
                    if (x2 - x1 > 24)
                    {
                        dc.DrawText(Text(label, 10, DarkTextBrush), new Point(Math.Max(x1, 0) + 3, top + 1));
                    }
                }
            }
        }
    }

    /// <summary>見えている範囲だけ、1 ピクセルごとのピークを縦線で描く（クリップの使い始めの分ずらす）。</summary>
    private static void DrawWave(DrawingContext dc, ArrangeViewModel arrange, AudioClipData data, AudioClipRegion clip, double secondsPerTick, double from, double to, double center, double half)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            for (double x = Math.Floor(from); x < to; x++)
            {
                double s0 = clip.OffsetSeconds + ((arrange.XToTick(x) - clip.StartTick) * secondsPerTick);
                double s1 = clip.OffsetSeconds + ((arrange.XToTick(x + 1) - clip.StartTick) * secondsPerTick);
                float peak = data.PeakBetween(s0, s1);
                if (peak <= 0)
                {
                    continue;
                }

                double dy = Math.Max(0.5, Math.Min(peak * half, half));
                g.BeginFigure(new Point(x + 0.5, center - dy), false);
                g.LineTo(new Point(x + 0.5, center + dy));
                g.EndFigure(false);
            }
        }

        dc.DrawGeometry(null, WavePen, geometry);
    }
}
