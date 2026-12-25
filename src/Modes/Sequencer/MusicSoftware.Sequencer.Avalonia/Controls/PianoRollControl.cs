using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Accessibility;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Automation;
using MusicSoftware.Shared.Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Theme;
using static MusicSoftware.Sequencer.Avalonia.Controls.PianoRollLayout;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// ピアノロール（ルーラー・鍵盤・ノート・ベロシティ欄）を描き、マウス操作を ViewModel に渡す（WPF 版と同じ見た目と操作）。
/// 編集の決まりは PianoRollViewModel 側にあり、ここは座標の変換と描画だけを行う。欄の判定は <see cref="PianoRollLayout"/>。
/// </summary>
public sealed class PianoRollControl : Control
{
    private static readonly IBrush Background = new ImmutableSolidColorBrush(Color.FromRgb(0x26, 0x28, 0x2E));
    private static readonly IBrush BlackRow = new ImmutableSolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x25));
    private static readonly IBrush DisabledRow = new ImmutableSolidColorBrush(Color.FromArgb(0xA0, 0x08, 0x08, 0x0A));
    private static readonly IBrush DisabledKey = new ImmutableSolidColorBrush(Color.FromArgb(0x90, 0x60, 0x60, 0x60));
    private static readonly IBrush RulerBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0x36, 0x3D));
    private static readonly IBrush LoopBrush = ThemeBrushes.Create(DawPalette.Solo.WithAlpha(0x70));
    private static readonly IBrush LoopOffBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0x90, 0x90, 0x90));
    private static readonly IBrush SelectedNote = new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x07));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD));
    private static readonly IBrush SelectionFill = new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
    private static readonly IPen BarPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x70, 0x74, 0x7C)), 1);
    private static readonly IPen BeatPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x48, 0x4B, 0x52)), 1);
    private static readonly IPen GridPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x34, 0x36, 0x3C)), 1);
    private static readonly IPen RowPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x30, 0x32, 0x38)), 1);
    private static readonly IPen NotePen = new ImmutablePen(Brushes.Black.ToImmutable(), 1);
    private static readonly IPen SelectedPen = new ImmutablePen(Brushes.White.ToImmutable(), 1.5);
    private static readonly IPen PlayheadPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly IPen SelectionPen = new ImmutablePen(Brushes.White.ToImmutable(), 1, new ImmutableDashStyle(new double[] { 4, 2 }, 0));
    private static readonly Typeface Font = new(FontFamily.Default);
    private static readonly IBrush?[,] NoteBrushes = new IBrush?[TrackColors.Count, 128];
    private static readonly IBrush?[] GhostBrushes = new IBrush?[TrackColors.Count];

    private SequencerViewModel? _vm;
    private RollArea _dragArea;
    private long _rulerDownTick;
    private int _keyNote = -1;
    private EditTool? _toolBeforeRightDrag;
    private bool _shift;
    private readonly RightClickGesture _rightClick = new();

    /// <summary>作成する。</summary>
    public PianoRollControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    /// <summary>読み上げソフト用（「ピアノロール」という名前で見せる。音符ごとの読み上げはしない。Issue #126）</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new NamedControlAutomationPeer(this, AccessibleName.PianoRoll);

    /// <summary>表示範囲が変わった（スクロールバーの更新用）</summary>
    public event EventHandler? ViewChanged;

    /// <summary>Ctrl の判定に使う OS（Mac は ⌘ を Ctrl とみなす）。テストで切り替える。</summary>
    internal OsKind Os { get; set; } = OsInfo.Current;

    /// <summary>今のカーソルの形（テスト用）</summary>
    internal RollCursor CurrentCursor { get; private set; } = RollCursor.Arrow;

    /// <summary>ノートを描く領域の幅</summary>
    public double NotesWidth => PianoRollLayout.NotesWidth(Bounds.Size);

    /// <summary>ノートを描く領域の高さ</summary>
    public double NotesHeight => PianoRollLayout.NotesHeight(Bounds.Size);

    /// <inheritdoc />
    public override void Render(DrawingContext dc)
    {
        Size size = Bounds.Size;
        dc.DrawRectangle(Background, null, new Rect(size));
        if (_vm is not { } vm || !CanDraw(size))
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        SequencerProject project = vm.Document.Project;
        double w = NotesWidth;
        double h = NotesHeight;

        // ── ノートの領域 ──
        using (dc.PushClip(new Rect(KeyWidth, RulerHeight, w, h)))
        using (dc.PushTransform(Matrix.CreateTranslation(KeyWidth, RulerHeight)))
        {
            DrawRows(dc, roll, w, h);
            DrawVerticalLines(dc, roll, project, w, h);
            DrawLoop(dc, roll, project, h, inRuler: false);
            DrawNotes(dc, vm, roll, project, w, h);
            if (roll.SelectionRectangle is { } sel)
            {
                dc.DrawRectangle(SelectionFill, SelectionPen, new Rect(sel.X, sel.Y, sel.Width, sel.Height));
            }

            DrawPlayhead(dc, roll, vm.PositionTick, h);
        }

        // ── ルーラー ──
        using (dc.PushClip(new Rect(KeyWidth, 0, w, RulerHeight)))
        using (dc.PushTransform(Matrix.CreateTranslation(KeyWidth, 0)))
        {
            dc.DrawRectangle(RulerBrush, null, new Rect(0, 0, w, RulerHeight));
            DrawLoop(dc, roll, project, RulerHeight, inRuler: true);
            DrawRuler(dc, roll, project, w);
            DrawPlayhead(dc, roll, vm.PositionTick, RulerHeight);
        }

        // ── 鍵盤 ──
        using (dc.PushClip(new Rect(0, RulerHeight, KeyWidth, h)))
        using (dc.PushTransform(Matrix.CreateTranslation(0, RulerHeight)))
        {
            DrawKeys(dc, roll, h, vm.ShowNoteNumbers);
        }

        // ── ベロシティ欄 ──
        double vy = RulerHeight + h;
        dc.DrawRectangle(RulerBrush, null, new Rect(0, vy, size.Width, VelocityHeight));
        dc.DrawText(Text("強さ", 11, TextBrush), new Point(6, vy + 4));
        using (dc.PushClip(new Rect(KeyWidth, vy, w, VelocityHeight)))
        using (dc.PushTransform(Matrix.CreateTranslation(KeyWidth, vy)))
        {
            DrawVelocities(dc, vm, roll);
        }
    }

    /// <summary>再生位置が見えるようにスクロールする（再生中に呼ぶ）。</summary>
    public void FollowPlayhead(long tick)
    {
        if (_vm is not { } vm)
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        double x = roll.TickToX(tick);
        if (x < 0 || x > NotesWidth)
        {
            roll.ScrollTick = tick;
        }
        else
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
            old.PianoRoll.Invalidated -= OnInvalidated;
        }

        _vm = DataContext as SequencerViewModel;
        if (_vm is { } vm)
        {
            vm.PianoRoll.Invalidated += OnInvalidated;
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm is not { } vm)
        {
            return;
        }

        Focus();
        Point p = e.GetPosition(this);
        PointerPointProperties props = e.GetCurrentPoint(this).Properties;
        _shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool ctrl = KeyMapping.IsCtrl(e.KeyModifiers, Os);
        PianoRollViewModel roll = vm.PianoRoll;
        switch (AreaAt(p, Bounds.Size))
        {
            // ルーラーの右クリック・ダブルクリックでテンポ・拍子の変化点を編集する（Issue #164）
            case RollArea.Ruler when props.IsRightButtonPressed:
                OpenMenu(vm.RulerMenu((long)roll.XToTick(p.X - KeyWidth)));
                e.Handled = true;
                return;
            case RollArea.Ruler when props.IsLeftButtonPressed && e.ClickCount >= 2:
                vm.EditTimeChangesAt((long)roll.XToTick(p.X - KeyWidth));
                e.Handled = true;
                return;
            case RollArea.Ruler when props.IsLeftButtonPressed:
                _dragArea = RollArea.Ruler;
                _rulerDownTick = SnapTick(roll.XToTick(p.X - KeyWidth), roll.GridTicks);
                if (!_shift)
                {
                    vm.Seek(_rulerDownTick);
                }

                break;
            case RollArea.Keys:
                _dragArea = RollArea.Keys;
                _keyNote = roll.YToNote(p.Y - RulerHeight);
                vm.NoteInput(_keyNote, 100, true);
                break;
            case RollArea.Velocity:
                _dragArea = RollArea.Velocity;
                roll.VelocityMouseDown(p.X - KeyWidth, p.Y - RulerHeight - NotesHeight, VelocityHeight);
                break;
            case RollArea.Notes:
                _dragArea = RollArea.Notes;
                if (props.IsRightButtonPressed)
                {
                    // 右ボタンは、動かさずに離せばメニュー、ドラッグすれば消しゴム（動いてから消し始める。Issue #167）
                    _rightClick.Press(p.X - KeyWidth, p.Y - RulerHeight);
                }
                else
                {
                    roll.MouseDown(p.X - KeyWidth, p.Y - RulerHeight, ctrl);
                }

                break;
        }

        if (_dragArea != RollArea.None)
        {
            e.Pointer.Capture(this);
            e.Handled = true;
        }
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
        _shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        PianoRollViewModel roll = vm.PianoRoll;
        switch (_dragArea)
        {
            case RollArea.Ruler:
                if (!_shift)
                {
                    vm.Seek(SnapTick(roll.XToTick(p.X - KeyWidth), roll.GridTicks));
                }

                InvalidateVisual();
                break;
            case RollArea.Keys:
                int note = roll.YToNote(p.Y - RulerHeight);
                if (note != _keyNote)
                {
                    vm.NoteInput(_keyNote, 0, false);
                    _keyNote = note;
                    vm.NoteInput(_keyNote, 100, true);
                }

                break;
            case RollArea.Notes:
                if (_rightClick.IsPressed && _rightClick.Move(p.X - KeyWidth, p.Y - RulerHeight))
                {
                    // 右ドラッグになった：押した位置から消しゴムを始める
                    _toolBeforeRightDrag = roll.Tool;
                    roll.Tool = EditTool.Eraser;
                    roll.MouseDown(_rightClick.DownX, _rightClick.DownY, false);
                }

                if (!_rightClick.IsPressed || _rightClick.IsDragging)
                {
                    roll.MouseMove(p.X - KeyWidth, p.Y - RulerHeight);
                }

                break;
            case RollArea.Velocity:
                roll.VelocityMouseMove(p.X - KeyWidth, p.Y - RulerHeight - NotesHeight, VelocityHeight);
                break;
            default:
                UpdateCursor(roll, p);
                break;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        Point p = e.GetPosition(this);
        bool showMenu = EndDrag(p);
        e.Pointer.Capture(null);
        if (showMenu)
        {
            OpenContextMenu(p);
            e.Handled = true;
        }
    }

    /// <summary>最後に開いた右クリックのメニュー（テスト用）</summary>
    internal ContextMenu? LastContextMenu { get; private set; }

    /// <summary>横に拡大する（「＋」ボタン。表示の真ん中を中心に）。</summary>
    public void ZoomIn() => _vm?.PianoRoll.ZoomAt(1.25, NotesWidth / 2);

    /// <summary>横に縮小する（「−」ボタン）。</summary>
    public void ZoomOut() => _vm?.PianoRoll.ZoomAt(0.8, NotesWidth / 2);

    /// <summary>選択中のトラックの音が全部見えるようにする（「全体」ボタン）。</summary>
    public void ShowAll() => _vm?.PianoRoll.ShowAll(NotesWidth, NotesHeight);

    /// <summary>右クリックのメニューを開く（音の上なら、その音を選んでから）。</summary>
    internal void OpenContextMenu(Point p)
    {
        if (_vm is not { } vm)
        {
            return;
        }

        long tick = vm.PianoRoll.PrepareContextMenu(p.X - KeyWidth, p.Y - RulerHeight);
        OpenMenu(PianoRollMenu.Build(vm, tick, hints: ShortcutHints.Default));
    }

    /// <summary>メニューをマウスの位置に開く。</summary>
    private void OpenMenu(IEnumerable<PianoRollMenuItem> entries)
    {
        var menu = new ContextMenu
        {
            ItemsSource = ToMenuItems(entries),
            Placement = PlacementMode.Pointer,
        };
        LastContextMenu = menu;
        menu.Open(this);
    }

    /// <summary>メニューの形から画面のメニュー項目を作る。</summary>
    internal static IReadOnlyList<Control> ToMenuItems(IEnumerable<PianoRollMenuItem> entries)
    {
        var items = new List<Control>();
        foreach (PianoRollMenuItem entry in entries)
        {
            if (entry.IsSeparator)
            {
                items.Add(new Separator());
                continue;
            }

            var item = new MenuItem { Header = entry.Header, IsEnabled = entry.IsEnabled, InputGesture = ToGesture(entry.Gesture) };
            if (entry.Click is { } click)
            {
                item.Click += (_, _) => click();
            }

            if (entry.Children.Count > 0)
            {
                item.ItemsSource = ToMenuItems(entry.Children);
            }

            items.Add(item);
        }

        return items;
    }

    /// <summary>キーの表示（"Ctrl+D"、"Shift+↑"、"←" など）を Avalonia のキーの形にする。読めなければ null。</summary>
    internal static KeyGesture? ToGesture(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        try
        {
            return KeyGesture.Parse(text.Replace("↑", "Up", StringComparison.Ordinal).Replace("↓", "Down", StringComparison.Ordinal)
                .Replace("←", "Left", StringComparison.Ordinal).Replace("→", "Right", StringComparison.Ordinal));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);

        // 位置が分からないので、最後に動かした位置のまま終える（ルーラーの Shift はループ範囲を決めない）。メニューは開かない
        _shift = false;
        EndDrag(default);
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
        Point p = e.GetPosition(this);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        WheelAction action = ClassifyWheel(KeyMapping.IsCtrl(e.KeyModifiers, Os), alt, shift, e.Delta.X, e.Delta.Y);
        double amount = WheelAmount(action, shift, e.Delta.X, e.Delta.Y);
        switch (action)
        {
            case WheelAction.Zoom:
                roll.ZoomAt(amount > 0 ? 1.25 : 0.8, Math.Max(0, p.X - KeyWidth));
                break;
            case WheelAction.ScrollTime:
                roll.ScrollTick -= amount / roll.PixelsPerTick / 4;
                break;
            case WheelAction.ScrollNotes:
                roll.TopNote += amount > 0 ? 3 : -3;
                break;
            case WheelAction.ZoomNotes:
                roll.ZoomNotesAt(amount > 0 ? 1.2 : 1 / 1.2, Math.Max(0, p.Y - RulerHeight));
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private static Cursor ToCursor(RollCursor cursor) => new(cursor switch
    {
        RollCursor.Cross => StandardCursorType.Cross,
        RollCursor.SizeWestEast => StandardCursorType.SizeWestEast,
        RollCursor.SizeAll => StandardCursorType.SizeAll,
        RollCursor.Hand => StandardCursorType.Hand,
        _ => StandardCursorType.Arrow,
    });

    /// <summary>ノートの色（トラックの色。強いほど明るい）。作ったブラシは使い回す。</summary>
    private static IBrush NoteBrush(int trackIndex, int velocity)
    {
        int i = ColorIndex(trackIndex, TrackColors.Count);
        int v = Math.Clamp(velocity, 0, 127);
        return NoteBrushes[i, v] ??= ThemeBrushes.Create(TrackColors.Note(TrackColors.ForIndex(i), v));
    }

    /// <summary>他のトラックのノートの色（トラックの色を薄く）。</summary>
    private static IBrush GhostBrush(int trackIndex)
    {
        int i = ColorIndex(trackIndex, TrackColors.Count);
        return GhostBrushes[i] ??= ThemeBrushes.Create(TrackColors.ForIndex(i).WithAlpha(0x48));
    }

    private static FormattedText Text(string s, double size, IBrush brush) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, brush);

    // トラックの並びの位置（色に使う。見つからないときは先頭の色）
    private static int IndexOf(SequencerProject project, SequencerTrack track) => Math.Max(0, project.Tracks.IndexOf(track));

    private static void DrawRows(DrawingContext dc, PianoRollViewModel roll, double w, double h)
    {
        int bottom = roll.YToNote(h);
        for (int n = roll.TopNote; n >= bottom; n--)
        {
            double y = roll.NoteToY(n);
            if (NoteUtil.IsBlackKey(n))
            {
                dc.DrawRectangle(BlackRow, null, new Rect(0, y, w, roll.NoteHeight));
            }

            // 置けない段は暗くする
            if (!roll.IsNoteAllowed(n))
            {
                dc.DrawRectangle(DisabledRow, null, new Rect(0, y, w, roll.NoteHeight));
            }

            dc.DrawLine(n % 12 == 0 ? BeatPen : RowPen, new Point(0, y + roll.NoteHeight), new Point(w, y + roll.NoteHeight));
        }
    }

    private static void DrawVerticalLines(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w, double h)
    {
        // 線の間隔が狭すぎる場合は描かない。拍子の変化点（Issue #164）でもずれないよう、小節ごとの拍子で線を引く
        long grid = Math.Max(1, roll.GridTicks);
        foreach ((long t, GridLineKind kind) in project.BuildTimeline().GridLines((long)roll.ScrollTick, (long)roll.XToTick(w), grid, roll.PixelsPerTick))
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            IPen pen = kind switch { GridLineKind.Bar => BarPen, GridLineKind.Beat => BeatPen, _ => GridPen };
            dc.DrawLine(pen, new Point(x, 0), new Point(x, h));
        }
    }

    private static void DrawRuler(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w)
    {
        BarTimeline timeline = project.BuildTimeline();
        long last = (long)roll.XToTick(w);
        long labelEvery = LabelEvery(timeline.TicksPerBar, roll.PixelsPerTick);
        foreach ((long index, long t) in timeline.BarsBetween((long)roll.ScrollTick, last))
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            dc.DrawLine(BarPen, new Point(x, RulerHeight / 2), new Point(x, RulerHeight));
            if (index % labelEvery == 0)
            {
                dc.DrawText(Text((index + 1).ToString(CultureInfo.InvariantCulture), 11, TextBrush), new Point(x + 3, 2));
            }
        }

        // テンポ・拍子の変化の印（Issue #164）
        TimeMarkPainter.Draw(dc, project, roll.TickToX, (long)roll.ScrollTick, last, RulerHeight);
        TimeMarkPainter.DrawMarkers(dc, project, roll.TickToX, (long)roll.ScrollTick, last);
    }

    private static void DrawLoop(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double h, bool inRuler)
    {
        LoopRange loop = project.Loop;
        if (!ShowsLoop(loop, inRuler))
        {
            return;
        }

        double x1 = roll.TickToX(loop.StartTick);
        double x2 = roll.TickToX(loop.EndTick);
        if (inRuler)
        {
            dc.DrawRectangle(loop.Enabled ? LoopBrush : LoopOffBrush, null, new Rect(x1, 0, Math.Max(1, x2 - x1), h / 2));
        }
        else
        {
            dc.DrawRectangle(LoopOffBrush, null, new Rect(x1, 0, Math.Max(1, x2 - x1), h));
        }
    }

    private static void DrawNotes(DrawingContext dc, SequencerViewModel vm, PianoRollViewModel roll, SequencerProject project, double w, double h)
    {
        SequencerTrack? selected = vm.Document.SelectedTrack;

        // 他のトラックのノートは、そのトラックの色で薄く表示する（範囲は「他のトラックの表示」。既定はドラム以外）
        for (int t = 0; t < project.Tracks.Count; t++)
        {
            SequencerTrack track = project.Tracks[t];
            if (!GhostTracks.ShouldShow(track, selected, vm.GhostTrackMode))
            {
                continue;
            }

            foreach (NoteEvent n in track.Notes)
            {
                DrawNote(dc, roll, n, GhostBrush(project.ColorIndexOf(t)), null, w, h);
            }
        }

        if (selected is null)
        {
            return;
        }

        int index = project.ColorIndexOf(IndexOf(project, selected));
        foreach (NoteEvent n in selected.Notes)
        {
            bool isSelected = roll.IsSelected(n);
            DrawNote(dc, roll, n, isSelected ? SelectedNote : NoteBrush(index, n.Velocity), isSelected ? SelectedPen : NotePen, w, h);
            if (vm.ShowNoteNumbers)
            {
                DrawNoteNumber(dc, roll, n, w, h);
            }
        }
    }

    // 編集中のトラックの音に、入りきるときだけノート番号を書く
    private static void DrawNoteNumber(DrawingContext dc, PianoRollViewModel roll, NoteEvent n, double w, double h)
    {
        double x = roll.TickToX(n.StartTick);
        double width = roll.TickToX(n.EndTick) - x;
        double y = roll.NoteToY(n.Note);
        if (roll.NoteHeight < 9 || x + width < 0 || x > w || y + roll.NoteHeight < 0 || y > h)
        {
            return;
        }

        FormattedText label = Text(n.Note.ToString(CultureInfo.InvariantCulture), Math.Min(11, roll.NoteHeight - 1), Brushes.Black);
        if (label.Width + 4 > width)
        {
            return;
        }

        dc.DrawText(label, new Point(x + 2, y + ((roll.NoteHeight - label.Height) / 2)));
    }

    private static void DrawNote(DrawingContext dc, PianoRollViewModel roll, NoteEvent n, IBrush fill, IPen? pen, double w, double h)
    {
        double x = roll.TickToX(n.StartTick);
        double right = roll.TickToX(n.EndTick);
        double y = roll.NoteToY(n.Note);
        if (right < 0 || x > w || y + roll.NoteHeight < 0 || y > h)
        {
            return;
        }

        dc.DrawRectangle(fill, pen, new Rect(x + 0.5, y + 1, Math.Max(2, right - x - 1), Math.Max(2, roll.NoteHeight - 2)), 2, 2);
    }

    private static void DrawPlayhead(DrawingContext dc, PianoRollViewModel roll, long tick, double h)
    {
        double x = Math.Round(roll.TickToX(Math.Max(0, tick))) + 0.5;
        dc.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, h));
    }

    private static void DrawKeys(DrawingContext dc, PianoRollViewModel roll, double h, bool showNumbers)
    {
        int bottom = roll.YToNote(h);
        for (int n = roll.TopNote; n >= bottom; n--)
        {
            double y = roll.NoteToY(n);
            bool black = NoteUtil.IsBlackKey(n);
            var keyRect = new Rect(0, y, black ? KeyWidth * 0.65 : KeyWidth, roll.NoteHeight);
            dc.DrawRectangle(black ? Brushes.Black : Brushes.White, NotePen, keyRect);
            if (!roll.IsNoteAllowed(n))
            {
                dc.DrawRectangle(DisabledKey, null, keyRect);
            }

            // ノート番号の表示中はすべての段に「音名 番号」を、それ以外は C の段だけ音名を書く
            if ((showNumbers || n % 12 == 0) && roll.NoteHeight >= 9)
            {
                string text = showNumbers ? $"{NoteUtil.ToName(n)} {n}" : NoteUtil.ToName(n);

                // 黒鍵の段は黒地と暗い地に重なるため明るい文字にする
                FormattedText label = Text(text, Math.Min(showNumbers ? 10 : 11, roll.NoteHeight - 1), black ? TextBrush : Brushes.Black);
                dc.DrawText(label, new Point(KeyWidth - label.Width - 3, y + ((roll.NoteHeight - label.Height) / 2)));
            }
        }
    }

    private static void DrawVelocities(DrawingContext dc, SequencerViewModel vm, PianoRollViewModel roll)
    {
        if (vm.Document.SelectedTrack is not { } track)
        {
            return;
        }

        int index = vm.Document.Project.ColorIndexOf(IndexOf(vm.Document.Project, track));
        foreach (NoteEvent n in track.Notes)
        {
            double x = roll.TickToX(n.StartTick);
            double barHeight = (VelocityHeight - 6) * n.Velocity / 127.0;
            IBrush brush = roll.IsSelected(n) ? SelectedNote : NoteBrush(index, n.Velocity);
            dc.DrawRectangle(brush, null, new Rect(x, VelocityHeight - barHeight, 3, barHeight));
        }
    }

    private void OnInvalidated(object? sender, EventArgs e)
    {
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>ドラッグを終える。右ボタンを動かさずに離したときは true（メニューを開く）。</summary>
    private bool EndDrag(Point p)
    {
        if (_vm is not { } vm || _dragArea == RollArea.None)
        {
            _dragArea = RollArea.None;
            _rightClick.Cancel();
            return false;
        }

        bool showMenu = false;

        PianoRollViewModel roll = vm.PianoRoll;
        switch (_dragArea)
        {
            case RollArea.Ruler when _shift:
                // Shift+ドラッグでループ範囲を決める
                vm.SetLoopRange(_rulerDownTick, SnapTick(roll.XToTick(p.X - KeyWidth), roll.GridTicks));
                break;
            case RollArea.Keys:
                vm.NoteInput(_keyNote, 0, false);
                _keyNote = -1;
                break;
            case RollArea.Notes:
                showMenu = _rightClick.Release() == RightClickResult.ShowMenu;
                roll.MouseUp();
                if (_toolBeforeRightDrag is { } tool)
                {
                    roll.Tool = tool;
                    _toolBeforeRightDrag = null;
                }

                break;
            case RollArea.Velocity:
                roll.VelocityMouseUp();
                break;
        }

        _dragArea = RollArea.None;
        InvalidateVisual();
        return showMenu;
    }

    private void UpdateCursor(PianoRollViewModel roll, Point p)
    {
        RollArea area = AreaAt(p, Bounds.Size);
        (NoteEvent? hit, bool edge) = area == RollArea.Notes ? roll.HitTest(p.X - KeyWidth, p.Y - RulerHeight) : (null, false);
        RollCursor cursor = CursorFor(area, roll.Tool, hit is not null, edge);
        if (cursor != CurrentCursor)
        {
            CurrentCursor = cursor;
            Cursor = ToCursor(cursor);
        }
    }
}
