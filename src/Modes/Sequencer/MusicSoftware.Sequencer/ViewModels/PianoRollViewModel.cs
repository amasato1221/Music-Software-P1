using MusicSoftware.Audio.Music;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>編集ツール</summary>
public enum EditTool
{
    /// <summary>選択（クリックで選択、ドラッグで移動・長さ変更・範囲選択）</summary>
    Select,

    /// <summary>鉛筆（空いた場所をクリックでノートを追加）</summary>
    Pencil,

    /// <summary>消しゴム（クリック・ドラッグでノートを削除）</summary>
    Eraser,

    /// <summary>コード（空いた場所をクリックで和音をまとめて追加）</summary>
    Chord,
}

/// <summary>試し弾きの要求（ノートを置いたときなどに音を確認する）。</summary>
/// <param name="Note">ノート番号</param>
/// <param name="Velocity">強さ（1～127）</param>
/// <param name="IsOn">鳴らし始めなら true、止めるなら false</param>
public sealed record NotePreviewEventArgs(int Note, int Velocity, bool IsOn);

/// <summary>範囲選択の四角形（ノートの領域の座標）。</summary>
public readonly record struct SelectionRect(double X, double Y, double Width, double Height);

/// <summary>
/// ピアノロールの状態：表示範囲、座標⇔ティック変換、ノートの選択・追加・移動・長さ変更・削除、ベロシティ編集。
/// 座標はノートを描く領域（鍵盤・ルーラーを除く）の左上が原点。
/// 編集の対象は選択中のトラックのノートだけ。
/// </summary>
public sealed class PianoRollViewModel : ObservableObject
{
    /// <summary>ノートの右端から何ピクセル以内なら長さ変更にするか</summary>
    public const double ResizeHandleWidth = 6;

    /// <summary>ベロシティ欄でノートを拾う幅（ピクセル）</summary>
    public const double VelocityHitWidth = 4;

    /// <summary>拡大率の下限（1ティックのピクセル数）</summary>
    public const double MinPixelsPerTick = 0.01;

    /// <summary>拡大率の上限</summary>
    public const double MaxPixelsPerTick = 1.0;

    private readonly SequencerDocument _doc;
    private readonly HashSet<NoteEvent> _selection = new();
    private readonly Dictionary<NoteEvent, NoteEvent> _originals = new();
    private readonly List<NoteEvent> _erased = new();
    private readonly List<NoteEvent> _created = new();
    private readonly List<int> _previewNotes = new();
    private List<NoteEvent> _clipboard = new();
    private DragMode _drag;
    private NoteEvent? _anchor;
    private int _lastDeltaNote;
    private double _downX;
    private double _downY;
    private HashSet<NoteEvent> _selectionAtDown = new();
    private SelectionRect? _selectionRect;
    private double _pixelsPerTick = 0.1;
    private double _noteHeight = 12;
    private double _scrollTick;
    private int _topNote = 84;
    private long _lastLength = 120;
    private int _lastVelocity = 100;

    /// <summary>作成する。</summary>
    public PianoRollViewModel(SequencerDocument document)
    {
        _doc = document ?? throw new ArgumentNullException(nameof(document));
        _doc.Changed += (_, _) => PruneSelection();
        _doc.SelectedTrackChanged += (_, _) => ClearSelection();
    }

    private enum DragMode
    {
        None,
        Move,
        Resize,
        RubberBand,
        Erase,
        Velocity,
    }

    /// <summary>現在のツール</summary>
    public EditTool Tool { get; set; } = EditTool.Select;

    /// <summary>手で置ける音かどうかの判定（キー・スケールの制限。既定はすべて置ける）</summary>
    public Func<int, bool> IsNoteAllowed { get; set; } = _ => true;

    /// <summary>コードツールで置くコード（コード名が読めなければ null）</summary>
    public ChordSymbol? Chord { get; set; }

    /// <summary>コードツールの転回形（0～2）</summary>
    public int Inversion { get; set; }

    /// <summary>グリッド（ティック）</summary>
    public int GridTicks { get; set; } = 120;

    /// <summary>1ティックのピクセル数（横の拡大率）</summary>
    public double PixelsPerTick
    {
        get => _pixelsPerTick;
        set
        {
            if (SetProperty(ref _pixelsPerTick, Math.Clamp(value, MinPixelsPerTick, MaxPixelsPerTick)))
            {
                Invalidate();
            }
        }
    }

    /// <summary>ノート1段の高さ（ピクセル）</summary>
    public double NoteHeight
    {
        get => _noteHeight;
        set
        {
            if (SetProperty(ref _noteHeight, Math.Clamp(value, 4, 40)))
            {
                Invalidate();
            }
        }
    }

    /// <summary>左端のティック</summary>
    public double ScrollTick
    {
        get => _scrollTick;
        set
        {
            if (SetProperty(ref _scrollTick, Math.Max(0, value)))
            {
                Invalidate();
            }
        }
    }

    /// <summary>いちばん上に見えるノート番号</summary>
    public int TopNote
    {
        get => _topNote;
        set
        {
            if (SetProperty(ref _topNote, Math.Clamp(value, 0, 127)))
            {
                Invalidate();
            }
        }
    }

    /// <summary>選択中のノート</summary>
    public IReadOnlyCollection<NoteEvent> Selection => _selection;

    /// <summary>範囲選択中の四角形（していなければ null）</summary>
    public SelectionRect? SelectionRectangle => _selectionRect;

    /// <summary>コピーしたノートがあるか</summary>
    public bool HasClipboard => _clipboard.Count > 0;

    /// <summary>スクロールできる横の長さ（ティック）。最後のノート＋4小節、最低64小節</summary>
    public long ContentTicks => Math.Max(_doc.Project.TicksPerBar * 64, _doc.Project.EndTick + (_doc.Project.TicksPerBar * 4));

    /// <summary>再描画が必要</summary>
    public event EventHandler? Invalidated;

    /// <summary>試し弾きの要求</summary>
    public event EventHandler<NotePreviewEventArgs>? PreviewRequested;

    /// <summary>ノートを置けなかった（理由のメッセージ）</summary>
    public event EventHandler<string>? PlacementRejected;

    /// <summary>ティック → X 座標</summary>
    public double TickToX(double tick) => (tick - _scrollTick) * _pixelsPerTick;

    /// <summary>X 座標 → ティック</summary>
    public double XToTick(double x) => (x / _pixelsPerTick) + _scrollTick;

    /// <summary>ノート番号 → Y 座標（その段の上端）</summary>
    public double NoteToY(int note) => (_topNote - note) * _noteHeight;

    /// <summary>Y 座標 → ノート番号（0～127 に丸める）</summary>
    public int YToNote(double y) => Math.Clamp(_topNote - (int)Math.Floor(y / _noteHeight), 0, 127);

    /// <summary>選択されているか</summary>
    public bool IsSelected(NoteEvent note) => _selection.Contains(note);

    /// <summary>座標にあるノートを探す（後から描いたものを優先）。</summary>
    /// <returns>ノートと、右端（長さ変更の取っ手）の上かどうか</returns>
    public (NoteEvent? Note, bool AtRightEdge) HitTest(double x, double y)
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null || y < 0)
        {
            return (null, false);
        }

        int note = _topNote - (int)Math.Floor(y / _noteHeight);
        double tick = XToTick(x);
        for (int i = track.Notes.Count - 1; i >= 0; i--)
        {
            NoteEvent n = track.Notes[i];
            if (n.Note == note && tick >= n.StartTick && tick < n.EndTick)
            {
                double right = TickToX(n.EndTick);
                return (n, x >= right - Math.Min(ResizeHandleWidth, (right - TickToX(n.StartTick)) / 2));
            }
        }

        return (null, false);
    }

    /// <summary>ノートの領域でマウスのボタンが押された。</summary>
    public void MouseDown(double x, double y, bool ctrl)
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null)
        {
            return;
        }

        _downX = x;
        _downY = y;
        (NoteEvent? hit, bool edge) = HitTest(x, y);
        if (Tool == EditTool.Eraser)
        {
            _drag = DragMode.Erase;
            _erased.Clear();
            EraseAt(track, hit);
        }
        else if (hit is not null)
        {
            if (ctrl && Tool == EditTool.Select)
            {
                // Ctrl+クリックは選択の切り替えだけ
                if (!_selection.Remove(hit))
                {
                    _selection.Add(hit);
                }

                _drag = DragMode.None;
            }
            else
            {
                if (!_selection.Contains(hit))
                {
                    _selection.Clear();
                    _selection.Add(hit);
                }

                BeginEdit(hit, edge ? DragMode.Resize : DragMode.Move);
                PreviewOn(new[] { hit });
            }
        }
        else if (Tool is EditTool.Pencil or EditTool.Chord)
        {
            // 空いた場所に新しいノート（コードツールなら和音）を置き、そのままドラッグで長さを決める
            CreateNotes(track, x, y);
        }
        else
        {
            // 空いた場所から範囲選択（Ctrl なら今の選択に足す）
            if (!ctrl)
            {
                _selection.Clear();
            }

            _selectionAtDown = new HashSet<NoteEvent>(_selection);
            _drag = DragMode.RubberBand;
            _selectionRect = new SelectionRect(x, y, 0, 0);
        }

        Invalidate();
    }

    /// <summary>ノートの領域でマウスが動いた（ボタンを押している間）。</summary>
    public void MouseMove(double x, double y)
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null || _drag == DragMode.None)
        {
            return;
        }

        switch (_drag)
        {
            case DragMode.Move:
                MoveSelection(x, y);
                break;
            case DragMode.Resize:
                ResizeSelection(x);
                break;
            case DragMode.RubberBand:
                UpdateRubberBand(track, x, y);
                break;
            case DragMode.Erase:
                EraseAt(track, HitTest(x, y).Note);
                break;
        }

        Invalidate();
    }

    /// <summary>マウスのボタンが離された。ドラッグの結果を1つの操作として履歴に積む。</summary>
    public void MouseUp()
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        DragMode drag = _drag;
        _drag = DragMode.None;
        _selectionRect = null;
        foreach (int note in _previewNotes)
        {
            PreviewRequested?.Invoke(this, new NotePreviewEventArgs(note, 0, false));
        }

        _previewNotes.Clear();

        if (track is not null)
        {
            switch (drag)
            {
                case DragMode.Move:
                case DragMode.Resize:
                    CommitEdit(track, drag == DragMode.Move ? "ノートの移動" : "ノートの長さ変更");
                    break;
                case DragMode.Erase when _erased.Count > 0:
                    _doc.History.Record(new RemoveNotesCommand(track, _erased));
                    break;
            }
        }

        _erased.Clear();
        _originals.Clear();
        _anchor = null;
        _created.Clear();
        Invalidate();
    }

    /// <summary>ベロシティ欄でマウスのボタンが押された。</summary>
    /// <param name="x">X 座標（ノートの領域と同じ）</param>
    /// <param name="y">ベロシティ欄の上端からの Y 座標</param>
    /// <param name="laneHeight">ベロシティ欄の高さ</param>
    public void VelocityMouseDown(double x, double y, double laneHeight)
    {
        if (_doc.SelectedNoteTrack is null)
        {
            return;
        }

        _originals.Clear();
        _drag = DragMode.Velocity;
        VelocityMouseMove(x, y, laneHeight);
    }

    /// <summary>ベロシティ欄でマウスが動いた。X の位置にあるノートの強さを Y の高さにする。</summary>
    public void VelocityMouseMove(double x, double y, double laneHeight)
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null || _drag != DragMode.Velocity || laneHeight <= 0)
        {
            return;
        }

        int velocity = Math.Clamp((int)Math.Round((1 - (y / laneHeight)) * 127), 1, 127);
        bool onlySelected = _selection.Count > 0;
        foreach (NoteEvent note in track.Notes)
        {
            if (Math.Abs(TickToX(note.StartTick) - x) <= VelocityHitWidth && (!onlySelected || _selection.Contains(note)))
            {
                _originals.TryAdd(note, note.Clone());
                note.Velocity = velocity;
            }
        }

        _lastVelocity = velocity;
        Invalidate();
    }

    /// <summary>ベロシティ欄でボタンが離された。</summary>
    public void VelocityMouseUp()
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (_drag == DragMode.Velocity && track is not null)
        {
            CommitEdit(track, "ベロシティの変更");
        }

        _drag = DragMode.None;
        _originals.Clear();
        Invalidate();
    }

    /// <summary>選択中のノートの強さをまとめて変える。</summary>
    public void SetSelectedVelocity(int velocity)
    {
        int v = Math.Clamp(velocity, 1, 127);
        ChangeSelected("ベロシティの変更", n => new NoteEvent(n.StartTick, n.LengthTicks, n.Note, v));
    }

    /// <summary>すべて選択する。</summary>
    public void SelectAll()
    {
        _selection.Clear();
        if (_doc.SelectedNoteTrack is { } track)
        {
            _selection.UnionWith(track.Notes);
        }

        Invalidate();
    }

    /// <summary>
    /// ノートを選択する（楽譜・TAB譜の画面から使う）。additive が true なら選択を切り替え、false なら そのノートだけを選ぶ。
    /// 選択中のトラックのノートでなければ何もしない。
    /// </summary>
    public void SelectNote(NoteEvent note, bool additive)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (_doc.SelectedNoteTrack is not { } track || !track.Notes.Contains(note))
        {
            return;
        }

        if (!additive)
        {
            _selection.Clear();
            _selection.Add(note);
        }
        else if (!_selection.Remove(note))
        {
            _selection.Add(note);
        }

        Invalidate();
    }

    /// <summary>選択中のノートの長さをまとめて変える（楽譜の画面から使う）。</summary>
    public bool SetSelectedLength(long lengthTicks)
    {
        if (lengthTicks <= 0)
        {
            return false;
        }

        return ChangeSelected("長さの変更", n => new NoteEvent(n.StartTick, lengthTicks, n.Note, n.Velocity));
    }

    /// <summary>選択を外す。</summary>
    public void ClearSelection()
    {
        _selection.Clear();
        Invalidate();
    }

    /// <summary>選択中のノートを削除する。</summary>
    public bool DeleteSelection()
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null || _selection.Count == 0)
        {
            return false;
        }

        _doc.History.Execute(new RemoveNotesCommand(track, _selection.ToList()));
        _selection.Clear();
        Invalidate();
        return true;
    }

    /// <summary>選択中のノートをコピーする。</summary>
    public bool Copy()
    {
        if (_selection.Count == 0)
        {
            return false;
        }

        long first = _selection.Min(n => n.StartTick);
        _clipboard = _selection.OrderBy(n => n.StartTick)
            .Select(n => new NoteEvent(n.StartTick - first, n.LengthTicks, n.Note, n.Velocity))
            .ToList();
        OnPropertyChanged(nameof(HasClipboard));
        return true;
    }

    /// <summary>選択中のノートを切り取る。</summary>
    public bool Cut() => Copy() && DeleteSelection();

    /// <summary>コピーしたノートを指定位置（グリッドに切り捨て）に貼り付け、貼り付けたものを選択する。</summary>
    public bool Paste(long tick)
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null || _clipboard.Count == 0)
        {
            return false;
        }

        long at = Math.Max(0, Quantizer.Floor(tick, GridTicks));
        var notes = _clipboard.Select(n => new NoteEvent(n.StartTick + at, n.LengthTicks, n.Note, n.Velocity)).ToList();
        _doc.History.Execute(new AddNotesCommand(track, notes, "貼り付け"));
        _selection.Clear();
        _selection.UnionWith(notes);
        Invalidate();
        return true;
    }

    /// <summary>
    /// 選択中のノートを、選んだ範囲のすぐ後ろへ複製し、複製したものを選ぶ（Ctrl+D、Issue #167）。
    /// ずらす量は「選んだ範囲の始めから終わりまで」をグリッドに切り上げた長さ（グリッドが 0 以下ならそのままの長さ）。
    /// </summary>
    public bool Duplicate()
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null || _selection.Count == 0)
        {
            return false;
        }

        long first = _selection.Min(n => n.StartTick);
        long span = _selection.Max(n => n.EndTick) - first;
        long offset = GridTicks > 0 ? (span + GridTicks - 1) / GridTicks * GridTicks : span;
        var notes = _selection.OrderBy(n => n.StartTick)
            .Select(n => new NoteEvent(n.StartTick + offset, n.LengthTicks, n.Note, n.Velocity) { TabString = n.TabString })
            .ToList();
        _doc.History.Execute(new AddNotesCommand(track, notes, "複製"));
        _selection.Clear();
        _selection.UnionWith(notes);
        Invalidate();
        return true;
    }

    /// <summary>
    /// 右クリックのメニューを開く前に呼ぶ。座標の音が選ばれていなければ、その音だけを選ぶ（空いた場所なら選択はそのまま）。
    /// 戻り値は貼り付けに使う位置（ティック）。
    /// </summary>
    public long PrepareContextMenu(double x, double y)
    {
        NoteEvent? hit = HitTest(x, y).Note;
        if (hit is not null && !_selection.Contains(hit))
        {
            _selection.Clear();
            _selection.Add(hit);
            Invalidate();
        }

        return Math.Max(0, (long)Math.Round(XToTick(x)));
    }

    /// <summary>Y 座標の段を中心に縦方向（ノート1段の高さ）を拡大・縮小する（Alt＋ホイール、Issue #167）。</summary>
    public void ZoomNotesAt(double factor, double y)
    {
        double note = _topNote - (y / _noteHeight);
        NoteHeight = _noteHeight * factor;
        TopNote = (int)Math.Round(note + (y / _noteHeight));
    }

    /// <summary>
    /// 選択中のトラックの音が全部見えるように、横と縦の拡大率とスクロールを合わせる（「全体を表示」）。
    /// 音がなければ先頭から 4 小節と C3〜C5 を見せる。幅・高さが 0 以下なら何もしない。
    /// </summary>
    public void ShowAll(double width, double height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        List<NoteEvent> notes = _doc.SelectedNoteTrack?.Notes ?? new List<NoteEvent>();
        long bar = _doc.Project.TicksPerBar;
        long start = notes.Count > 0 ? _doc.Project.BuildTimeline().FloorToBar(notes.Min(n => n.StartTick)) : 0;
        long end = notes.Count > 0 ? notes.Max(n => n.EndTick) : bar * 4;
        int low = notes.Count > 0 ? notes.Min(n => n.Note) : 48;
        int high = notes.Count > 0 ? notes.Max(n => n.Note) : 72;

        // 左右と上下に少し余白を残す（横は 1 割、縦は上下 2 段ずつ）
        long ticks = Math.Max(bar, end - start + ((end - start) / 10));
        int rows = Math.Max(1, high - low + 1 + 4);
        PixelsPerTick = width / ticks;
        NoteHeight = height / rows;
        ScrollTick = start;
        TopNote = high + 2;
    }

    /// <summary>
    /// 選択中のノートの高さを変える（範囲外に出る場合は何もしない）。
    /// 置ける音に制限があるときは、すべてのノートが置ける段に来るまで同じ向きにさらに動かす（最大1オクターブ先まで）。
    /// </summary>
    public bool Transpose(int semitones)
    {
        if (_selection.Count == 0 || semitones == 0)
        {
            return false;
        }

        int step = Math.Sign(semitones);
        for (int delta = semitones; Math.Abs(delta) <= Math.Abs(semitones) + 12; delta += step)
        {
            if (_selection.Any(n => n.Note + delta is < 0 or > 127))
            {
                return false;
            }

            if (_selection.All(n => IsNoteAllowed(n.Note + delta)))
            {
                int d = delta;
                return ChangeSelected("ノートの移動", n => new NoteEvent(n.StartTick, n.LengthTicks, n.Note + d, n.Velocity));
            }
        }

        return false;
    }

    /// <summary>選択中のノートを前後に動かす（0 より前には出さない）。</summary>
    public bool Nudge(long ticks)
    {
        if (_selection.Count == 0 || _selection.Min(n => n.StartTick) + ticks < 0)
        {
            return false;
        }

        return ChangeSelected("ノートの移動", n => new NoteEvent(n.StartTick + ticks, n.LengthTicks, n.Note, n.Velocity));
    }

    /// <summary>選択中のノート（なければトラックのすべてのノート）をグリッドに合わせる。</summary>
    public bool Quantize()
    {
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null)
        {
            return false;
        }

        IEnumerable<NoteEvent> targets = _selection.Count > 0 ? _selection : track.Notes;
        var changes = targets
            .Select(n => (Target: n, Before: n.Clone(), After: KeepTabString(n, Quantizer.Quantize(n, GridTicks))))
            .Where(c => !SameValue(c.Before, c.After))
            .ToList();
        if (changes.Count == 0)
        {
            return false;
        }

        _doc.History.Execute(new ChangeNotesCommand(changes, "クオンタイズ"));
        Invalidate();
        return true;
    }

    /// <summary>X 座標を中心に横方向を拡大・縮小する。</summary>
    public void ZoomAt(double factor, double x)
    {
        double tick = XToTick(x);
        PixelsPerTick = _pixelsPerTick * factor;
        ScrollTick = tick - (x / _pixelsPerTick);
    }

    /// <summary>再描画を求める。</summary>
    public void Invalidate() => Invalidated?.Invoke(this, EventArgs.Empty);

    private static bool SameValue(NoteEvent a, NoteEvent b) =>
        a.StartTick == b.StartTick && a.LengthTicks == b.LengthTicks && a.Note == b.Note && a.Velocity == b.Velocity;

    // 高さが変わらない変更では、TAB譜の弦の指定を残す（高さが変わったら自動に戻す）
    private static NoteEvent KeepTabString(NoteEvent before, NoteEvent after)
    {
        after.TabString = after.Note == before.Note ? before.TabString : null;
        return after;
    }

    private bool ChangeSelected(string name, Func<NoteEvent, NoteEvent> change)
    {
        if (_selection.Count == 0)
        {
            return false;
        }

        var changes = _selection.Select(n => (Target: n, Before: n.Clone(), After: KeepTabString(n, change(n)))).ToList();
        _doc.History.Execute(new ChangeNotesCommand(changes, name));
        Invalidate();
        return true;
    }

    private void CreateNotes(SequencerTrack track, double x, double y)
    {
        long start = Math.Max(0, Quantizer.Floor((long)XToTick(x), GridTicks));
        int clicked = YToNote(y);
        IReadOnlyList<int> pitches;
        if (Tool == EditTool.Chord)
        {
            if (Chord is null)
            {
                PlacementRejected?.Invoke(this, "コード名を入力してください（例 Am7、C/E）。");
                return;
            }

            // コードは置ける音の制限を受けない（スケールの外の音を含むコードがあるため）
            pitches = ChordVoicing.GetNotes(Chord, ChordVoicing.RootInOctaveOf(Chord, clicked), Inversion);
            if (pitches.Count == 0)
            {
                PlacementRejected?.Invoke(this, "この高さにはコードを置けません。");
                return;
            }
        }
        else if (IsNoteAllowed(clicked))
        {
            pitches = new[] { clicked };
        }
        else
        {
            PlacementRejected?.Invoke(this, "この段には置けません（置ける音の制限）。");
            return;
        }

        _selection.Clear();
        _created.Clear();
        foreach (int pitch in pitches)
        {
            var note = new NoteEvent(start, _lastLength, pitch, _lastVelocity);
            track.Notes.Add(note);
            _created.Add(note);
            _selection.Add(note);
        }

        BeginEdit(_created[0], DragMode.Resize);
        PreviewOn(_created);
    }

    private void BeginEdit(NoteEvent anchor, DragMode mode)
    {
        _drag = mode;
        _anchor = anchor;
        _lastDeltaNote = 0;
        _originals.Clear();
        foreach (NoteEvent note in _selection)
        {
            _originals[note] = note.Clone();
        }
    }

    private void MoveSelection(double x, double y)
    {
        NoteEvent anchorOriginal = _originals[_anchor!];
        long rawStart = anchorOriginal.StartTick + (long)Math.Round((x - _downX) / _pixelsPerTick);
        long deltaTick = Quantizer.Round(rawStart, GridTicks) - anchorOriginal.StartTick;
        int deltaNote = YToNote(y) - YToNote(_downY);

        // 0 より前・音域の外には出さない
        deltaTick = Math.Max(deltaTick, -_originals.Values.Min(n => n.StartTick));
        deltaNote = Math.Clamp(deltaNote, -_originals.Values.Min(n => n.Note), 127 - _originals.Values.Max(n => n.Note));

        // 置けない段に来る場合は、前に置けた高さのままにする
        if (deltaNote != 0 && !_originals.Values.All(n => IsNoteAllowed(n.Note + deltaNote)))
        {
            deltaNote = _lastDeltaNote;
        }

        _lastDeltaNote = deltaNote;
        foreach ((NoteEvent target, NoteEvent original) in _originals)
        {
            target.StartTick = original.StartTick + deltaTick;
            target.Note = original.Note + deltaNote;
        }
    }

    private void ResizeSelection(double x)
    {
        NoteEvent anchorOriginal = _originals[_anchor!];
        long newEnd = Quantizer.Round((long)Math.Round(XToTick(x)), GridTicks);
        long delta = newEnd - anchorOriginal.EndTick;
        foreach ((NoteEvent target, NoteEvent original) in _originals)
        {
            target.LengthTicks = Math.Max(GridTicks > 0 ? GridTicks : 1, original.LengthTicks + delta);
        }
    }

    private void UpdateRubberBand(SequencerTrack track, double x, double y)
    {
        double left = Math.Min(x, _downX);
        double top = Math.Min(y, _downY);
        var rect = new SelectionRect(left, top, Math.Abs(x - _downX), Math.Abs(y - _downY));
        _selectionRect = rect;
        _selection.Clear();
        _selection.UnionWith(_selectionAtDown);
        foreach (NoteEvent n in track.Notes)
        {
            double nx = TickToX(n.StartTick);
            double nr = TickToX(n.EndTick);
            double ny = NoteToY(n.Note);
            if (nr >= rect.X && nx <= rect.X + rect.Width && ny + _noteHeight >= rect.Y && ny <= rect.Y + rect.Height)
            {
                _selection.Add(n);
            }
        }
    }

    private void EraseAt(SequencerTrack track, NoteEvent? hit)
    {
        if (hit is not null)
        {
            track.Notes.Remove(hit);
            _selection.Remove(hit);
            _erased.Add(hit);
        }
    }

    private void CommitEdit(SequencerTrack track, string name)
    {
        if (_created.Count > 0)
        {
            _lastLength = _created[0].LengthTicks;
            _doc.History.Record(new AddNotesCommand(track, _created.ToList(), _created.Count > 1 ? "コードの入力" : "ノートの追加"));
            return;
        }

        var changes = _originals
            .Where(p => !SameValue(p.Key, p.Value))
            .Select(p => (Target: p.Key, Before: p.Value, After: p.Key.Clone()))
            .ToList();
        if (changes.Count > 0)
        {
            _doc.History.Record(new ChangeNotesCommand(changes, name));
        }
    }

    private void PreviewOn(IEnumerable<NoteEvent> notes)
    {
        foreach (NoteEvent note in notes)
        {
            _previewNotes.Add(note.Note);
            PreviewRequested?.Invoke(this, new NotePreviewEventArgs(note.Note, note.Velocity, true));
        }
    }

    private void PruneSelection()
    {
        // 元に戻すなどで消えたノートを選択から外す
        SequencerTrack? track = _doc.SelectedNoteTrack;
        if (track is null)
        {
            _selection.Clear();
        }
        else
        {
            _selection.IntersectWith(track.Notes);
        }

        Invalidate();
    }
}
