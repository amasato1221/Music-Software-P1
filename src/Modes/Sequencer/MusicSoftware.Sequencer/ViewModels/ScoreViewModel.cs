using MusicSoftware.Audio.Music;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// 楽譜・TAB譜の画面の状態：選択中のトラックの譜面を作り、横幅に合わせて段を折り返す。
/// 音符の選択はピアノロールと共通（<see cref="PianoRollViewModel.Selection"/>）なので、
/// 削除・上下の移動・コピーなどのキー操作はピアノロールと同じものが使える。
/// </summary>
public sealed class ScoreViewModel : ObservableObject
{
    private readonly SequencerDocument _doc;
    private readonly PianoRollViewModel _roll;
    private readonly List<int> _previewNotes = new();
    private GridValue _selectedGrid;
    private NoteDuration _inputDuration = NoteDurations.Quarter;
    private ScoreView _view = ScoreView.Score;
    private double _width = 800;
    private string? _tuningText;
    private string? _tuningError;
    private string _diagramChordText = "C";
    private string? _diagramError;
    private ScoreDocument? _score;
    private ScoreLayout? _layout;

    /// <summary>作成する。</summary>
    public ScoreViewModel(SequencerDocument document, PianoRollViewModel pianoRoll)
    {
        _doc = document ?? throw new ArgumentNullException(nameof(document));
        _roll = pianoRoll ?? throw new ArgumentNullException(nameof(pianoRoll));
        _selectedGrid = ScoreBuilder.Grids.First(g => g.Ticks == ScoreBuilder.DefaultGridTicks);
        _doc.Changed += (_, _) => Rebuild();
        _doc.SelectedTrackChanged += (_, _) => OnTrackChanged();
        _roll.Invalidated += (_, _) => Invalidated?.Invoke(this, EventArgs.Empty);
        Rebuild();
    }

    /// <summary>再描画が必要になった（譜面・配置・選択が変わった）</summary>
    public event EventHandler? Invalidated;

    /// <summary>試し弾きの要求</summary>
    public event EventHandler<NotePreviewEventArgs>? PreviewRequested;

    /// <summary>ステータスバーに出すメッセージ</summary>
    public event EventHandler<string>? StatusMessage;

    /// <summary>手で置ける音かどうかの判定（キー・スケールの制限）</summary>
    public Func<int, bool> IsNoteAllowed { get; set; } = _ => true;

    /// <summary>表示のしかた</summary>
    public ScoreView View
    {
        get => _view;
        set
        {
            if (SetProperty(ref _view, value))
            {
                Relayout();
            }
        }
    }

    /// <summary>表示のグリッドの選択肢</summary>
    public IReadOnlyList<GridValue> Grids => ScoreBuilder.Grids;

    /// <summary>表示のグリッド（音の位置と長さをこの細かさに揃えて書く）</summary>
    public GridValue SelectedGrid
    {
        get => _selectedGrid;
        set
        {
            if (value is not null && SetProperty(ref _selectedGrid, value))
            {
                Rebuild();
            }
        }
    }

    /// <summary>入力する音の長さの選択肢</summary>
    public IReadOnlyList<NoteDuration> InputDurations => NoteDurations.All;

    /// <summary>入力する音の長さ</summary>
    public NoteDuration InputDuration
    {
        get => _inputDuration;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _inputDuration, value);
            }
        }
    }

    /// <summary>音部記号の選択肢</summary>
    public IReadOnlyList<KeyValuePair<ClefMode, string>> ClefModes { get; } = new[]
    {
        new KeyValuePair<ClefMode, string>(ClefMode.Auto, "自動"),
        new KeyValuePair<ClefMode, string>(ClefMode.Treble, "ト音記号"),
        new KeyValuePair<ClefMode, string>(ClefMode.Treble8vb, "ト音記号（ギター・8vb）"),
        new KeyValuePair<ClefMode, string>(ClefMode.Bass, "ヘ音記号"),
        new KeyValuePair<ClefMode, string>(ClefMode.Grand, "大譜表"),
    };

    /// <summary>選択中のトラックの音部記号</summary>
    public ClefMode Clef
    {
        get => Track?.Notation.Clef ?? ClefMode.Auto;
        set
        {
            if (Track is { } track && track.Notation.Clef != value)
            {
                track.Notation.Clef = value;
                _doc.MarkSettingsChanged();
                OnPropertyChanged();
            }
        }
    }

    /// <summary>チューニングのプリセット</summary>
    public IReadOnlyList<TabTuning> Tunings => TabTunings.Presets;

    /// <summary>選択中のトラックのチューニング（プリセットでなければ null）</summary>
    public TabTuning? SelectedTuning
    {
        get => Track is { } track ? TabTunings.FindByNotes(track.Notation.TuningNotes) : null;
        set
        {
            if (value is not null)
            {
                ApplyTuning(value.OpenNotes, value.Name);
            }
        }
    }

    /// <summary>チューニングの文字（1弦から。例 "E4 B3 G3 D3 A2 E2"）</summary>
    public string TuningText
    {
        get => _tuningText ?? TabTunings.Format(CurrentTuning);
        set
        {
            _tuningText = value;
            IReadOnlyList<int>? notes = TabTunings.Parse(value);
            if (notes is null)
            {
                TuningError = $"{TabTunings.MinStrings}～{TabTunings.MaxStrings}本の音名を空白で区切って入力してください（例 E4 B3 G3 D3 A2 E2）";
                OnPropertyChanged();
                return;
            }

            _tuningText = null;
            ApplyTuning(notes, TabTunings.FindByNotes(notes)?.Name ?? TabTunings.CustomName);
        }
    }

    /// <summary>チューニングの入力の誤り（なければ null）</summary>
    public string? TuningError
    {
        get => _tuningError;
        private set => SetProperty(ref _tuningError, value);
    }

    /// <summary>弦の数</summary>
    public int StringCount => CurrentTuning.Count;

    /// <summary>挿入するコードダイアグラムのコード名</summary>
    public string DiagramChordText
    {
        get => _diagramChordText;
        set
        {
            if (SetProperty(ref _diagramChordText, value ?? string.Empty))
            {
                DiagramError = null;
            }
        }
    }

    /// <summary>コードダイアグラムの誤り（なければ null）</summary>
    public string? DiagramError
    {
        get => _diagramError;
        private set => SetProperty(ref _diagramError, value);
    }

    /// <summary>譜面の代わりに出す説明（ドラムトラックなど。なければ null）</summary>
    public string? Message => Track switch
    {
        null => "トラックがありません。",
        { IsDrum: true } => "ドラムトラックは譜面に表示しません。ほかのトラックを選んでください。",
        _ => null,
    };

    /// <summary>譜面（表示できないときは null）</summary>
    public ScoreDocument? Score => _score;

    /// <summary>配置（表示できないときは null）</summary>
    public ScoreLayout? Layout => _layout;

    /// <summary>選択中のノート</summary>
    public IReadOnlyCollection<NoteEvent> Selection => _roll.Selection;

    /// <summary>表示に使うトラックのチューニング</summary>
    public IReadOnlyList<int> CurrentTuning =>
        Track is { } t && TabTunings.IsValid(t.Notation.TuningNotes) ? t.Notation.TuningNotes : TabTunings.GuitarStandard.OpenNotes;

    private SequencerTrack? Track => _doc.SelectedNoteTrack;

    /// <summary>表示の幅を設定する（変わったら配置し直す）。</summary>
    public void SetWidth(double width)
    {
        if (width > 0 && Math.Abs(width - _width) >= 0.5)
        {
            _width = width;
            Relayout();
        }
    }

    /// <summary>指定の幅で配置した譜面を作る（印刷用）。表示できないときは null。</summary>
    public ScoreLayout? LayoutFor(double width, double staffSpace) =>
        _score is null ? null : ScoreLayout.Compute(_score, new ScoreLayoutOptions(width, _view, staffSpace));

    /// <summary>ノートの TAB の位置（弾けない・表示していなければ null）。</summary>
    public FretPosition? PositionOf(NoteEvent note) =>
        _score?.Measures.SelectMany(m => m.TabNotes).FirstOrDefault(t => ReferenceEquals(t.Source, note))?.Position;

    /// <summary>
    /// 譜面を押した。ツールに合わせて、選択・音符の追加・削除・コードダイアグラムの挿入を行う。
    /// </summary>
    /// <param name="x">X（譜面の左上が原点）</param>
    /// <param name="y">Y</param>
    /// <param name="ctrl">Ctrl を押しているか（選択の追加・解除）</param>
    /// <returns>押した場所（譜面の外なら null）</returns>
    public ScoreHit? MouseDown(double x, double y, bool ctrl)
    {
        ScoreHit? hit = _layout?.HitTest(x, y);
        SequencerTrack? track = Track;
        if (hit is null || track is null || _score is null)
        {
            if (!ctrl)
            {
                _roll.ClearSelection();
            }

            return hit;
        }

        switch (_roll.Tool)
        {
            case EditTool.Eraser:
                Erase(track, hit);
                break;
            case EditTool.Pencil:
            case EditTool.Chord:
                Draw(track, hit, ctrl);
                break;
            default:
                Select(hit, ctrl);
                break;
        }

        return hit;
    }

    /// <summary>マウスを離した（試し弾きを止める）。</summary>
    public void MouseUp()
    {
        foreach (int note in _previewNotes)
        {
            PreviewRequested?.Invoke(this, new NotePreviewEventArgs(note, 0, false));
        }

        _previewNotes.Clear();
    }

    /// <summary>選択中のノートを、1つ高い弦（delta = -1）または低い弦（+1）に移す。同じ高さで弾ける弦がなければ動かさない。</summary>
    public bool ChangeString(int delta)
    {
        if (delta == 0 || Selection.Count == 0)
        {
            return false;
        }

        IReadOnlyList<int> tuning = CurrentTuning;
        var changes = new List<(NoteEvent Target, NoteEvent Before, NoteEvent After)>();
        foreach (NoteEvent note in Selection)
        {
            int? current = PositionOf(note)?.StringNumber ?? note.TabString;
            if (current is not int s)
            {
                continue;
            }

            for (int next = s + Math.Sign(delta); next >= 1 && next <= tuning.Count; next += Math.Sign(delta))
            {
                if (FretAssigner.FretOn(note.Note, tuning, next) is not null)
                {
                    NoteEvent after = note.Clone();
                    after.TabString = next;
                    changes.Add((note, note.Clone(), after));
                    break;
                }
            }
        }

        if (changes.Count == 0)
        {
            StatusMessage?.Invoke(this, "同じ高さで弾けるほかの弦がありません。");
            return false;
        }

        _doc.History.Execute(new ChangeNotesCommand(changes, "弦の変更"));
        return true;
    }

    /// <summary>選択中のノートの弦の指定をやめ、自動に戻す。</summary>
    public bool ResetStrings()
    {
        var changes = Selection.Where(n => n.TabString is not null)
            .Select(n =>
            {
                NoteEvent after = n.Clone();
                after.TabString = null;
                return (Target: n, Before: n.Clone(), After: after);
            })
            .ToList();
        if (changes.Count == 0)
        {
            return false;
        }

        _doc.History.Execute(new ChangeNotesCommand(changes, "弦を自動に戻す"));
        return true;
    }

    /// <summary>選択中のノートの長さを、入力する音の長さにする。</summary>
    public bool ApplyInputDurationToSelection() => _roll.SetSelectedLength(_inputDuration.Ticks);

    /// <summary>コードダイアグラムを挿入する（位置はグリッドに切り捨て）。</summary>
    public bool InsertChordDiagram(long tick)
    {
        if (Track is not { } track || track.IsDrum)
        {
            return false;
        }

        if (!ChordSymbol.TryParse(_diagramChordText, out ChordSymbol? chord))
        {
            DiagramError = "コード名を読めません（例 C、Am7、D/F#）";
            return false;
        }

        ChordShape? shape = ChordShapeFinder.Find(chord, CurrentTuning);
        if (shape is null)
        {
            DiagramError = "このチューニングでは押さえ方が見つかりません";
            return false;
        }

        long at = Math.Max(0, Quantizer.Floor(tick, _selectedGrid.Ticks));
        if (track.Notation.ChordDiagrams.Any(d => d.Tick == at))
        {
            DiagramError = "同じ位置にコードダイアグラムがあります（消しゴムで消してから挿入してください）";
            return false;
        }

        DiagramError = null;
        _doc.History.Execute(new AddChordDiagramCommand(track, new ChordDiagramMark(at, chord.Name, shape.Frets)));
        return true;
    }

    /// <summary>コードダイアグラムを削除する。</summary>
    public bool RemoveChordDiagram(ChordDiagramMark mark)
    {
        if (Track is not { } track || !track.Notation.ChordDiagrams.Contains(mark))
        {
            return false;
        }

        _doc.History.Execute(new RemoveChordDiagramCommand(track, mark));
        return true;
    }

    /// <summary>譜面を作り直す。</summary>
    public void Rebuild()
    {
        SequencerTrack? track = Track;
        _score = track is null || track.IsDrum ? null : ScoreBuilder.Build(_doc.Project, track, _selectedGrid.Ticks);
        OnPropertyChanged(nameof(Score));
        OnPropertyChanged(nameof(Message));
        Relayout();
    }

    private void Relayout()
    {
        _layout = _score is null ? null : ScoreLayout.Compute(_score, new ScoreLayoutOptions(_width, _view));
        OnPropertyChanged(nameof(Layout));
        Invalidated?.Invoke(this, EventArgs.Empty);
    }

    private void OnTrackChanged()
    {
        _tuningText = null;
        TuningError = null;
        OnPropertyChanged(nameof(Clef));
        OnPropertyChanged(nameof(SelectedTuning));
        OnPropertyChanged(nameof(TuningText));
        OnPropertyChanged(nameof(StringCount));
        Rebuild();
    }

    private void ApplyTuning(IReadOnlyList<int> notes, string name)
    {
        TuningError = null;
        if (Track is not { } track)
        {
            return;
        }

        if (!track.Notation.TuningNotes.SequenceEqual(notes) || track.Notation.TuningName != name)
        {
            track.Notation.TuningNotes = notes.ToList();
            track.Notation.TuningName = name;
            _doc.MarkSettingsChanged();
        }

        OnPropertyChanged(nameof(SelectedTuning));
        OnPropertyChanged(nameof(TuningText));
        OnPropertyChanged(nameof(StringCount));
    }

    private void Select(ScoreHit hit, bool ctrl)
    {
        if (hit.Note is { } note)
        {
            _roll.SelectNote(note, ctrl);
            Preview(note.Note, note.Velocity);
        }
        else if (!ctrl)
        {
            _roll.ClearSelection();
        }
    }

    private void Erase(SequencerTrack track, ScoreHit hit)
    {
        if (hit.Note is { } note)
        {
            _doc.History.Execute(new RemoveNotesCommand(track, new[] { note }));
        }
        else if (hit.Diagram is { } diagram)
        {
            RemoveChordDiagram(diagram);
        }
    }

    private void Draw(SequencerTrack track, ScoreHit hit, bool ctrl)
    {
        if (hit.Note is not null)
        {
            Select(hit, ctrl);
            return;
        }

        switch (hit.Area)
        {
            case ScoreHitArea.Staff:
                AddNote(track, hit);
                break;
            case ScoreHitArea.Diagram:
                InsertChordDiagram(hit.Tick);
                break;
            default:
                StatusMessage?.Invoke(this, "音符は五線譜で追加してください（TAB譜では弦の変更ができます）。");
                break;
        }
    }

    private void AddNote(SequencerTrack track, ScoreHit hit)
    {
        int pitch = ScoreBuilder.NoteAt(_score!.Staves[hit.StaffIndex], hit.Position, _score.Fifths);
        if (!IsNoteAllowed(pitch))
        {
            StatusMessage?.Invoke(this, "この高さには置けません（置ける音の制限）。");
            return;
        }

        long start = Math.Max(0, Quantizer.Floor(hit.Tick, _selectedGrid.Ticks));
        var note = new NoteEvent(start, _inputDuration.Ticks, pitch, 100);
        _doc.History.Execute(new AddNotesCommand(track, new[] { note }));
        _roll.SelectNote(note, false);
        Preview(note.Note, note.Velocity);
    }

    private void Preview(int note, int velocity)
    {
        _previewNotes.Add(note);
        PreviewRequested?.Invoke(this, new NotePreviewEventArgs(note, velocity, true));
    }
}
