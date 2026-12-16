using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Accessibility;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Wpf.Automation;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// ピアノロール（ルーラー・鍵盤・ノート・ベロシティ欄）を描き、マウス操作を ViewModel に渡す。
/// 編集の決まりは PianoRollViewModel 側にあり、ここは座標の変換と描画だけを行う。
/// </summary>
public sealed class PianoRollControl : FrameworkElement
{
    /// <summary>ルーラーの高さ</summary>
    public const double RulerHeight = 24;

    /// <summary>鍵盤の幅</summary>
    public const double KeyWidth = 56;

    /// <summary>ベロシティ欄の高さ</summary>
    public const double VelocityHeight = 72;

    private static readonly Brush Background = Frozen(new SolidColorBrush(Color.FromRgb(0x26, 0x28, 0x2E)));
    private static readonly Brush BlackRow = Frozen(new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x25)));
    private static readonly Brush DisabledRow = Frozen(new SolidColorBrush(Color.FromArgb(0xA0, 0x08, 0x08, 0x0A)));
    private static readonly Brush DisabledKey = Frozen(new SolidColorBrush(Color.FromArgb(0x90, 0x60, 0x60, 0x60)));
    private static readonly Brush RulerBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x33, 0x36, 0x3D)));
    private static readonly Brush LoopBrush = ThemeBrushes.Create(DawPalette.Solo.WithAlpha(0x70));
    private static readonly Brush LoopOffBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x30, 0x90, 0x90, 0x90)));
    private static readonly Brush SelectedNote = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x07)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)));
    private static readonly Brush SelectionFill = Frozen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)));
    private static readonly Pen BarPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x70, 0x74, 0x7C)), 1));
    private static readonly Pen BeatPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x48, 0x4B, 0x52)), 1));
    private static readonly Pen GridPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x34, 0x36, 0x3C)), 1));
    private static readonly Pen RowPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x30, 0x32, 0x38)), 1));
    private static readonly Pen NotePen = Frozen(new Pen(Brushes.Black, 1));
    private static readonly Pen SelectedPen = Frozen(new Pen(Brushes.White, 1.5));
    private static readonly Pen PlayheadPen = ThemeBrushes.CreatePen(DawPalette.Playhead, 1.5);
    private static readonly Pen SelectionPen = Frozen(new Pen(Brushes.White, 1) { DashStyle = DashStyles.Dash });
    private static readonly Typeface Font = new("Yu Gothic UI");

    private DragArea _dragArea;
    private long _rulerDownTick;
    private int _keyNote = -1;
    private EditTool? _toolBeforeRightDrag;
    private readonly RightClickGesture _rightClick = new();

    private enum DragArea
    {
        None,
        Ruler,
        Keys,
        Notes,
        Velocity,
    }

    /// <summary>作成する。</summary>
    public PianoRollControl()
    {
        Focusable = true;
        ClipToBounds = true;
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is SequencerViewModel oldVm)
            {
                oldVm.PianoRoll.Invalidated -= OnInvalidated;
            }

            if (e.NewValue is SequencerViewModel newVm)
            {
                newVm.PianoRoll.Invalidated += OnInvalidated;
            }

            InvalidateVisual();
        };
    }

    /// <summary>読み上げソフト用（「ピアノロール」という名前で見せる。音符ごとの読み上げはしない。Issue #126）</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new NamedElementAutomationPeer(this, AccessibleName.PianoRoll);

    /// <summary>表示範囲が変わった（スクロールバーの更新用）</summary>
    public event EventHandler? ViewChanged;

    /// <summary>ノートを描く領域の幅</summary>
    public double NotesWidth => Math.Max(0, ActualWidth - KeyWidth);

    /// <summary>ノートを描く領域の高さ</summary>
    public double NotesHeight => Math.Max(0, ActualHeight - RulerHeight - VelocityHeight);

    private SequencerViewModel? Vm => DataContext as SequencerViewModel;

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Vm is not { } vm || ActualWidth <= KeyWidth || ActualHeight <= RulerHeight + VelocityHeight)
        {
            return;
        }

        PianoRollViewModel roll = vm.PianoRoll;
        SequencerProject project = vm.Document.Project;
        double w = NotesWidth;
        double h = NotesHeight;
        var notesRect = new Rect(KeyWidth, RulerHeight, w, h);

        // ── ノートの領域 ──
        dc.PushClip(new RectangleGeometry(notesRect));
        dc.PushTransform(new TranslateTransform(KeyWidth, RulerHeight));
        DrawRows(dc, roll, w, h);
        DrawVerticalLines(dc, roll, project, w, h);
        DrawLoop(dc, roll, project, h, inRuler: false);
        DrawNotes(dc, vm, roll, project, w, h);
        if (roll.SelectionRectangle is { } sel)
        {
            dc.DrawRectangle(SelectionFill, SelectionPen, new Rect(sel.X, sel.Y, sel.Width, sel.Height));
        }

        DrawPlayhead(dc, roll, vm.PositionTick, h);
        dc.Pop();
        dc.Pop();

        // ── ルーラー ──
        dc.PushClip(new RectangleGeometry(new Rect(KeyWidth, 0, w, RulerHeight)));
        dc.PushTransform(new TranslateTransform(KeyWidth, 0));
        dc.DrawRectangle(RulerBrush, null, new Rect(0, 0, w, RulerHeight));
        DrawLoop(dc, roll, project, RulerHeight, inRuler: true);
        DrawRuler(dc, roll, project, w);
        DrawPlayhead(dc, roll, vm.PositionTick, RulerHeight);
        dc.Pop();
        dc.Pop();

        // ── 鍵盤 ──
        dc.PushClip(new RectangleGeometry(new Rect(0, RulerHeight, KeyWidth, h)));
        dc.PushTransform(new TranslateTransform(0, RulerHeight));
        DrawKeys(dc, roll, h, vm.ShowNoteNumbers);
        dc.Pop();
        dc.Pop();

        // ── ベロシティ欄 ──
        double vy = RulerHeight + h;
        dc.DrawRectangle(RulerBrush, null, new Rect(0, vy, ActualWidth, VelocityHeight));
        dc.DrawText(Text("強さ", 11), new Point(6, vy + 4));
        dc.PushClip(new RectangleGeometry(new Rect(KeyWidth, vy, w, VelocityHeight)));
        dc.PushTransform(new TranslateTransform(KeyWidth, vy));
        DrawVelocities(dc, vm, roll);
        dc.Pop();
        dc.Pop();
    }

    /// <inheritdoc />
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (Vm is not { } vm)
        {
            return;
        }

        Focus();
        Point p = e.GetPosition(this);
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        PianoRollViewModel roll = vm.PianoRoll;
        // ルーラーの右クリック・ダブルクリックでテンポ・拍子の変化点を編集する（Issue #164）
        if (p.Y < RulerHeight && p.X >= KeyWidth && (e.ChangedButton == MouseButton.Right || e.ClickCount >= 2))
        {
            long at = (long)roll.XToTick(p.X - KeyWidth);
            if (e.ChangedButton == MouseButton.Right)
            {
                OpenMenu(vm.RulerMenu(at));
            }
            else
            {
                vm.EditTimeChangesAt(at);
            }

            e.Handled = true;
            return;
        }

        if (p.Y < RulerHeight && p.X >= KeyWidth && e.ChangedButton == MouseButton.Left)
        {
            _dragArea = DragArea.Ruler;
            _rulerDownTick = SnapTick(vm, roll.XToTick(p.X - KeyWidth));
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                vm.Seek(_rulerDownTick);
            }
        }
        else if (p.X < KeyWidth && p.Y >= RulerHeight && p.Y < RulerHeight + NotesHeight)
        {
            _dragArea = DragArea.Keys;
            _keyNote = roll.YToNote(p.Y - RulerHeight);
            vm.NoteInput(_keyNote, 100, true);
        }
        else if (p.X >= KeyWidth && p.Y >= RulerHeight + NotesHeight)
        {
            _dragArea = DragArea.Velocity;
            roll.VelocityMouseDown(p.X - KeyWidth, p.Y - RulerHeight - NotesHeight, VelocityHeight);
        }
        else if (p.X >= KeyWidth && p.Y >= RulerHeight)
        {
            _dragArea = DragArea.Notes;
            if (e.ChangedButton == MouseButton.Right)
            {
                // 右ボタンは、動かさずに離せばメニュー、ドラッグすれば消しゴム（動いてから消し始める。Issue #167）
                _rightClick.Press(p.X - KeyWidth, p.Y - RulerHeight);
            }
            else
            {
                roll.MouseDown(p.X - KeyWidth, p.Y - RulerHeight, ctrl);
            }
        }

        if (_dragArea != DragArea.None)
        {
            CaptureMouse();
            e.Handled = true;
        }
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
        PianoRollViewModel roll = vm.PianoRoll;
        switch (_dragArea)
        {
            case DragArea.Ruler:
                if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                {
                    vm.Seek(SnapTick(vm, roll.XToTick(p.X - KeyWidth)));
                }

                InvalidateVisual();
                break;
            case DragArea.Keys:
                int note = roll.YToNote(p.Y - RulerHeight);
                if (note != _keyNote)
                {
                    vm.NoteInput(_keyNote, 0, false);
                    _keyNote = note;
                    vm.NoteInput(_keyNote, 100, true);
                }

                break;
            case DragArea.Notes:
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
            case DragArea.Velocity:
                roll.VelocityMouseMove(p.X - KeyWidth, p.Y - RulerHeight - NotesHeight, VelocityHeight);
                break;
            default:
                UpdateCursor(roll, p);
                break;
        }
    }

    /// <inheritdoc />
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        Point p = e.GetPosition(this);
        bool showMenu = EndDrag(p);
        ReleaseMouseCapture();
        if (showMenu)
        {
            OpenContextMenu(p);
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);

        // 捕捉が外れたときはメニューを開かない
        EndDrag(e.GetPosition(this));
    }

    /// <summary>横に拡大する（「＋」ボタン。表示の真ん中を中心に）。</summary>
    public void ZoomIn() => Vm?.PianoRoll.ZoomAt(1.25, NotesWidth / 2);

    /// <summary>横に縮小する（「−」ボタン）。</summary>
    public void ZoomOut() => Vm?.PianoRoll.ZoomAt(0.8, NotesWidth / 2);

    /// <summary>選択中のトラックの音が全部見えるようにする（「全体」ボタン）。</summary>
    public void ShowAll() => Vm?.PianoRoll.ShowAll(NotesWidth, NotesHeight);

    /// <summary>右クリックのメニューを開く（音の上なら、その音を選んでから）。</summary>
    private void OpenContextMenu(Point p)
    {
        if (Vm is not { } vm)
        {
            return;
        }

        long tick = vm.PianoRoll.PrepareContextMenu(p.X - KeyWidth, p.Y - RulerHeight);
        OpenMenu(PianoRollMenu.Build(vm, tick, hints: ShortcutHints.Default));
    }

    /// <summary>メニューをマウスの位置に開く。</summary>
    private void OpenMenu(IEnumerable<PianoRollMenuItem> entries)
    {
        var menu = new System.Windows.Controls.ContextMenu
        {
            PlacementTarget = this,
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
        };
        foreach (object item in ToMenuItems(entries))
        {
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    /// <summary>メニューの形から WPF のメニュー項目を作る。</summary>
    public static IReadOnlyList<object> ToMenuItems(IEnumerable<PianoRollMenuItem> entries)
    {
        var items = new List<object>();
        foreach (PianoRollMenuItem entry in entries)
        {
            if (entry.IsSeparator)
            {
                items.Add(new System.Windows.Controls.Separator());
                continue;
            }

            var item = new System.Windows.Controls.MenuItem
            {
                Header = entry.Header,
                InputGestureText = entry.Gesture ?? string.Empty,
                IsEnabled = entry.IsEnabled,
            };
            if (entry.Click is { } click)
            {
                item.Click += (_, _) => click();
            }

            foreach (object child in ToMenuItems(entry.Children))
            {
                item.Items.Add(child);
            }

            items.Add(item);
        }

        return items;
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
        Point p = e.GetPosition(this);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            roll.ZoomAt(e.Delta > 0 ? 1.25 : 0.8, Math.Max(0, p.X - KeyWidth));
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            // Alt＋ホイールで縦（ノート1段の高さ）を拡大・縮小する（Issue #167）
            roll.ZoomNotesAt(e.Delta > 0 ? 1.2 : 1 / 1.2, Math.Max(0, p.Y - RulerHeight));
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            roll.ScrollTick -= e.Delta / roll.PixelsPerTick / 4;
        }
        else
        {
            roll.TopNote += e.Delta > 0 ? 3 : -3;
        }

        e.Handled = true;
    }

    /// <summary>再生位置が見えるようにスクロールする（再生中に呼ぶ）。</summary>
    public void FollowPlayhead(long tick)
    {
        if (Vm is not { } vm)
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

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static long SnapTick(SequencerViewModel vm, double tick) =>
        Math.Max(0, Editing.Quantizer.Round((long)Math.Round(tick), vm.PianoRoll.GridTicks));

    private static readonly Brush?[,] NoteBrushes = new Brush?[TrackColors.Count, 128];
    private static readonly Brush?[] GhostBrushes = new Brush?[TrackColors.Count];

    /// <summary>ノートの色（トラックの色。強いほど明るい）。作ったブラシは使い回す。</summary>
    private static Brush NoteBrush(int trackIndex, int velocity)
    {
        int i = ((trackIndex % TrackColors.Count) + TrackColors.Count) % TrackColors.Count;
        int v = Math.Clamp(velocity, 0, 127);
        return NoteBrushes[i, v] ??= ThemeBrushes.Create(TrackColors.Note(TrackColors.ForIndex(i), v));
    }

    /// <summary>他のトラックのノートの色（トラックの色を薄く）。</summary>
    private static Brush GhostBrush(int trackIndex)
    {
        int i = ((trackIndex % TrackColors.Count) + TrackColors.Count) % TrackColors.Count;
        return GhostBrushes[i] ??= ThemeBrushes.Create(TrackColors.ForIndex(i).WithAlpha(0x48));
    }

    private void OnInvalidated(object? sender, EventArgs e)
    {
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>ドラッグを終える。右ボタンを動かさずに離したときは true（メニューを開く）。</summary>
    private bool EndDrag(Point p)
    {
        if (Vm is not { } vm || _dragArea == DragArea.None)
        {
            _dragArea = DragArea.None;
            _rightClick.Cancel();
            return false;
        }

        bool showMenu = false;

        PianoRollViewModel roll = vm.PianoRoll;
        switch (_dragArea)
        {
            case DragArea.Ruler when Keyboard.Modifiers.HasFlag(ModifierKeys.Shift):
                // Shift+ドラッグでループ範囲を決める
                vm.SetLoopRange(_rulerDownTick, SnapTick(vm, roll.XToTick(p.X - KeyWidth)));
                break;
            case DragArea.Keys:
                vm.NoteInput(_keyNote, 0, false);
                _keyNote = -1;
                break;
            case DragArea.Notes:
                showMenu = _rightClick.Release() == RightClickResult.ShowMenu;
                roll.MouseUp();
                if (_toolBeforeRightDrag is { } tool)
                {
                    roll.Tool = tool;
                    _toolBeforeRightDrag = null;
                }

                break;
            case DragArea.Velocity:
                roll.VelocityMouseUp();
                break;
        }

        _dragArea = DragArea.None;
        InvalidateVisual();
        return showMenu;
    }

    private void UpdateCursor(PianoRollViewModel roll, Point p)
    {
        if (p.X < KeyWidth || p.Y < RulerHeight || p.Y >= RulerHeight + NotesHeight)
        {
            Cursor = Cursors.Arrow;
            return;
        }

        (NoteEvent? hit, bool edge) = roll.HitTest(p.X - KeyWidth, p.Y - RulerHeight);
        Cursor = roll.Tool switch
        {
            EditTool.Eraser => Cursors.Cross,
            _ when hit is not null && edge => Cursors.SizeWE,
            _ when hit is not null => Cursors.SizeAll,
            EditTool.Pencil or EditTool.Chord => Cursors.Pen,
            _ => Cursors.Arrow,
        };
    }

    private FormattedText Text(string s, double size) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void DrawRows(DrawingContext dc, PianoRollViewModel roll, double w, double h)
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

            if (n % 12 == 0)
            {
                dc.DrawLine(BeatPen, new Point(0, y + roll.NoteHeight), new Point(w, y + roll.NoteHeight));
            }
            else
            {
                dc.DrawLine(RowPen, new Point(0, y + roll.NoteHeight), new Point(w, y + roll.NoteHeight));
            }
        }
    }

    private void DrawVerticalLines(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w, double h)
    {
        // 線の間隔が狭すぎる場合は描かない。拍子の変化点（Issue #164）でもずれないよう、小節ごとの拍子で線を引く
        long grid = Math.Max(1, roll.GridTicks);
        foreach ((long t, GridLineKind kind) in project.BuildTimeline().GridLines((long)roll.ScrollTick, (long)roll.XToTick(w), grid, roll.PixelsPerTick))
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            Pen pen = kind switch { GridLineKind.Bar => BarPen, GridLineKind.Beat => BeatPen, _ => GridPen };
            dc.DrawLine(pen, new Point(x, 0), new Point(x, h));
        }
    }

    private void DrawRuler(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double w)
    {
        BarTimeline timeline = project.BuildTimeline();
        long last = (long)roll.XToTick(w);
        double minLabelGap = 30;
        long labelEvery = Math.Max(1, (long)Math.Ceiling(minLabelGap / (timeline.TicksPerBar * roll.PixelsPerTick)));
        foreach ((long index, long t) in timeline.BarsBetween((long)roll.ScrollTick, last))
        {
            double x = Math.Round(roll.TickToX(t)) + 0.5;
            dc.DrawLine(BarPen, new Point(x, RulerHeight / 2), new Point(x, RulerHeight));
            if (index % labelEvery == 0)
            {
                dc.DrawText(Text((index + 1).ToString(CultureInfo.InvariantCulture), 11), new Point(x + 3, 2));
            }
        }

        // テンポ・拍子の変化の印（Issue #164）
        TimeMarkPainter.Draw(dc, project, roll.TickToX, (long)roll.ScrollTick, last, RulerHeight, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        TimeMarkPainter.DrawMarkers(dc, project, roll.TickToX, (long)roll.ScrollTick, last, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    private void DrawLoop(DrawingContext dc, PianoRollViewModel roll, SequencerProject project, double h, bool inRuler)
    {
        LoopRange loop = project.Loop;
        if (loop.EndTick <= loop.StartTick || (!inRuler && !loop.Enabled))
        {
            return;
        }

        double x1 = roll.TickToX(loop.StartTick);
        double x2 = roll.TickToX(loop.EndTick);
        Brush brush = loop.Enabled ? LoopBrush : LoopOffBrush;
        if (inRuler)
        {
            dc.DrawRectangle(brush, null, new Rect(x1, 0, Math.Max(1, x2 - x1), h / 2));
        }
        else
        {
            dc.DrawRectangle(LoopOffBrush, null, new Rect(x1, 0, Math.Max(1, x2 - x1), h));
        }
    }

    private void DrawNotes(DrawingContext dc, SequencerViewModel vm, PianoRollViewModel roll, SequencerProject project, double w, double h)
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
    private void DrawNoteNumber(DrawingContext dc, PianoRollViewModel roll, NoteEvent n, double w, double h)
    {
        double x = roll.TickToX(n.StartTick);
        double width = roll.TickToX(n.EndTick) - x;
        double y = roll.NoteToY(n.Note);
        if (roll.NoteHeight < 9 || x + width < 0 || x > w || y + roll.NoteHeight < 0 || y > h)
        {
            return;
        }

        FormattedText label = Text(n.Note.ToString(CultureInfo.InvariantCulture), Math.Min(11, roll.NoteHeight - 1));
        if (label.Width + 4 > width)
        {
            return;
        }

        label.SetForegroundBrush(Brushes.Black);
        dc.DrawText(label, new Point(x + 2, y + ((roll.NoteHeight - label.Height) / 2)));
    }

    private static int IndexOf(SequencerProject project, SequencerTrack track)
    {
        for (int i = 0; i < project.Tracks.Count; i++)
        {
            if (ReferenceEquals(project.Tracks[i], track))
            {
                return i;
            }
        }

        return 0;
    }

    private static void DrawNote(DrawingContext dc, PianoRollViewModel roll, NoteEvent n, Brush fill, Pen? pen, double w, double h)
    {
        double x = roll.TickToX(n.StartTick);
        double right = roll.TickToX(n.EndTick);
        double y = roll.NoteToY(n.Note);
        if (right < 0 || x > w || y + roll.NoteHeight < 0 || y > h)
        {
            return;
        }

        dc.DrawRoundedRectangle(fill, pen, new Rect(x + 0.5, y + 1, Math.Max(2, right - x - 1), Math.Max(2, roll.NoteHeight - 2)), 2, 2);
    }

    private static void DrawPlayhead(DrawingContext dc, PianoRollViewModel roll, long tick, double h)
    {
        double x = Math.Round(roll.TickToX(Math.Max(0, tick))) + 0.5;
        dc.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, h));
    }

    private void DrawKeys(DrawingContext dc, PianoRollViewModel roll, double h, bool showNumbers)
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
                FormattedText label = Text(text, Math.Min(showNumbers ? 10 : 11, roll.NoteHeight - 1));

                // 黒鍵の段は黒地と暗い地に重なるため明るい文字にする
                label.SetForegroundBrush(black ? TextBrush : Brushes.Black);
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
            Brush brush = roll.IsSelected(n) ? SelectedNote : NoteBrush(index, n.Velocity);
            dc.DrawRectangle(brush, null, new Rect(x, VelocityHeight - barHeight, 3, barHeight));
        }
    }
}
