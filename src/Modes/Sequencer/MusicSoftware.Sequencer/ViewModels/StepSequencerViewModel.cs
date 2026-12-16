using System.Collections.ObjectModel;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// チャンネルラック（ステップ入力の画面。1行＝1トラック）。ステップ入力の行（<see cref="SequencerTrack.StepNote"/> があるトラック）は
/// ボタンで 16 分音符のノートをオン・オフし（強さも変えられる）、それ以外の行はノートを小さく表示する。
/// 表示する範囲は「先頭の小節」から「表示する小節数」（1・2・4）。行の並べ替えと、選択中の行の印も扱う。
/// </summary>
public sealed class StepSequencerViewModel : ObservableObject
{
    /// <summary>新しく置くノートの強さ</summary>
    public const int DefaultVelocity = 100;

    /// <summary>ステップの強さの最小</summary>
    public const int MinVelocity = 1;

    /// <summary>ステップの強さの最大</summary>
    public const int MaxVelocity = 127;

    private readonly SequencerDocument _document;
    private readonly Func<IReadOnlyList<TrackViewModel>> _tracks;
    private int _barsShown = 1;
    private int _pageStartBar;

    /// <summary>作成する。</summary>
    /// <param name="document">編集中のデータ</param>
    /// <param name="tracks">トラック一覧の行（ミュート・音量・パンの操作に使う）</param>
    public StepSequencerViewModel(SequencerDocument document, Func<IReadOnlyList<TrackViewModel>> tracks)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _tracks = tracks ?? throw new ArgumentNullException(nameof(tracks));
        PreviousPageCommand = new RelayCommand(() => PageStartBar -= BarsShown, () => PageStartBar > 0);
        NextPageCommand = new RelayCommand(() => PageStartBar += BarsShown);
    }

    /// <summary>ステップがオンになった（試し弾き用。引数はトラックとノート番号）</summary>
    public event EventHandler<(SequencerTrack Track, int Note)>? StepTurnedOn;

    /// <summary>選べる表示小節数</summary>
    public IReadOnlyList<int> BarChoices { get; } = new[] { 1, 2, 4 };

    /// <summary>表示する小節数（1・2・4 以外は 1 にする）</summary>
    public int BarsShown
    {
        get => _barsShown;
        set
        {
            int bars = BarChoices.Contains(value) ? value : 1;
            if (SetProperty(ref _barsShown, bars))
            {
                Refresh();
            }
        }
    }

    /// <summary>表示の先頭の小節（0 から）</summary>
    public int PageStartBar
    {
        get => _pageStartBar;
        set
        {
            if (SetProperty(ref _pageStartBar, Math.Max(0, value)))
            {
                Refresh();
            }
        }
    }

    /// <summary>前のページへ</summary>
    public RelayCommand PreviousPageCommand { get; }

    /// <summary>次のページへ</summary>
    public RelayCommand NextPageCommand { get; }

    /// <summary>表示中の範囲（例「1～4 小節」）</summary>
    public string PageText => BarsShown == 1 ? $"{PageStartBar + 1} 小節" : $"{PageStartBar + 1}～{PageStartBar + BarsShown} 小節";

    /// <summary>1ステップのティック数（16分音符）</summary>
    public long StepTicks => Math.Max(1, _document.Project.TicksPerQuarter / 4);

    /// <summary>1小節のステップ数（表示の最初の小節の拍子に合わせる。4/4 なら 16、3/4 なら 12）</summary>
    public int StepsPerBar => (int)Math.Max(1, Timeline.BarLength(PageStartBar) / StepTicks);

    /// <summary>1拍のステップ数（色分けに使う。表示の最初の小節の拍子）</summary>
    public int StepsPerBeat => (int)Math.Max(1, Timeline.BeatTicksAt(RangeStartTick) / StepTicks);

    /// <summary>表示するステップ数（途中で拍子が変わる場合は表示範囲の長さから数える）</summary>
    public int StepCount => (int)Math.Max(1, (RangeEndTick - RangeStartTick) / StepTicks);

    /// <summary>表示範囲の始まり（ティック）</summary>
    public long RangeStartTick => Timeline.BarStart(PageStartBar);

    /// <summary>表示範囲の終わり（ティック）</summary>
    public long RangeEndTick => Timeline.BarStart(PageStartBar + BarsShown);

    /// <summary>拍子の変化点を含めた小節の換算</summary>
    private Arrangement.BarTimeline Timeline => _document.Project.BuildTimeline();

    /// <summary>行</summary>
    public ObservableCollection<StepRowViewModel> Rows { get; } = new();

    /// <summary>ステップの位置（ティック）。</summary>
    public long StepStartTick(int index) => RangeStartTick + (index * StepTicks);

    /// <summary>行とステップの表示を作り直す。</summary>
    public void Refresh()
    {
        IReadOnlyList<TrackViewModel> tracks = _tracks();
        if (!Rows.Select(r => r.Track).SequenceEqual(tracks))
        {
            Rows.Clear();
            foreach (TrackViewModel track in tracks)
            {
                Rows.Add(new StepRowViewModel(this, track));
            }
        }

        foreach (StepRowViewModel row in Rows)
        {
            row.Update();
        }

        PreviousPageCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(PageText));
        OnPropertyChanged(nameof(StepCount));
    }

    /// <summary>
    /// ステップをオン・オフする（元に戻せる）。ステップ入力の行でない、範囲外なら false。
    /// オンのステップ（その 16 分音符の間に始まる同じ高さのノートがある）は消し、オフなら置く。
    /// </summary>
    public bool Toggle(StepRowViewModel row, int index)
    {
        ArgumentNullException.ThrowIfNull(row);
        SequencerTrack track = row.Track.Model;
        if (track.StepNote is not int note || index < 0 || index >= StepCount)
        {
            return false;
        }

        long start = StepStartTick(index);
        List<NoteEvent> existing = NotesInStep(track, note, start);
        if (existing.Count > 0)
        {
            _document.History.Execute(new RemoveNotesCommand(track, existing, "ステップの削除"));
        }
        else
        {
            _document.History.Execute(new AddNotesCommand(track, new[] { new NoteEvent(start, StepTicks, note, DefaultVelocity) }, "ステップの入力"));
            StepTurnedOn?.Invoke(this, (track, note));
        }

        return true;
    }

    /// <summary>
    /// ステップの強さを変える（元に戻せる。続けて変えた分は1つの操作にまとめる）。強さは 1～127 に丸める。
    /// ステップ入力の行でない・範囲外・オフのステップ・強さが変わらないなら false。
    /// </summary>
    /// <param name="row">行</param>
    /// <param name="index">ステップの番号</param>
    /// <param name="delta">増やす量（マイナスで減らす）</param>
    public bool ChangeVelocity(StepRowViewModel row, int index, int delta)
    {
        ArgumentNullException.ThrowIfNull(row);
        SequencerTrack track = row.Track.Model;
        if (track.StepNote is not int note || index < 0 || index >= StepCount)
        {
            return false;
        }

        long start = StepStartTick(index);
        NoteEvent[] notes = NotesInStep(track, note, start).ToArray();
        if (notes.Length == 0)
        {
            return false;
        }

        int[] before = notes.Select(n => n.Velocity).ToArray();
        int[] after = before.Select(v => Math.Clamp(v + delta, MinVelocity, MaxVelocity)).ToArray();
        if (before.SequenceEqual(after))
        {
            return false;
        }

        void Apply(int[] values)
        {
            for (int i = 0; i < notes.Length; i++)
            {
                notes[i].Velocity = values[i];
            }
        }

        Apply(after);
        _document.History.RecordChange("ステップの強さ", before, after, Apply, (this, track, start));
        return true;
    }

    /// <summary>
    /// 行（トラック）を上下に動かす（元に戻せる）。選択中のトラックは動かした後も選んだままにする。
    /// 端を越える・行が見つからないなら false。
    /// </summary>
    /// <param name="row">行</param>
    /// <param name="offset">動かす量（-1 で上へ、1 で下へ）</param>
    public bool MoveRow(StepRowViewModel row, int offset)
    {
        ArgumentNullException.ThrowIfNull(row);
        List<SequencerTrack> tracks = _document.Project.Tracks;
        int from = tracks.IndexOf(row.Track.Model);
        int to = from + offset;
        if (from < 0 || offset == 0 || to < 0 || to >= tracks.Count)
        {
            return false;
        }

        SequencerTrack? selected = _document.SelectedTrack;
        _document.History.Execute(new MoveTrackCommand(_document.Project, row.Track.Model, to));
        if (selected is not null)
        {
            _document.SelectedTrackIndex = tracks.IndexOf(selected);
        }

        return true;
    }

    /// <summary>選択中の行の印を更新する（選択中のトラックが変わったときに呼ぶ）。</summary>
    public void UpdateSelection()
    {
        foreach (StepRowViewModel row in Rows)
        {
            row.UpdateSelection();
        }
    }

    /// <summary>そのトラックが選択中か。</summary>
    internal bool IsSelected(SequencerTrack track) => ReferenceEquals(_document.SelectedTrack, track);

    /// <summary>ステップの強さ（オフなら 0。同じステップに複数あれば最大）。</summary>
    internal int VelocityAt(SequencerTrack track, int note, int index) =>
        NotesInStep(track, note, StepStartTick(index)).Select(n => n.Velocity).DefaultIfEmpty(0).Max();

    private List<NoteEvent> NotesInStep(SequencerTrack track, int note, long start)
    {
        long end = start + StepTicks;
        return track.Notes.Where(n => n.Note == note && n.StartTick >= start && n.StartTick < end).ToList();
    }
}

/// <summary>ステップ入力の1行（1トラック）。</summary>
public sealed class StepRowViewModel : ObservableObject
{
    private readonly StepSequencerViewModel _owner;
    private IReadOnlyList<MiniNote> _miniNotes = Array.Empty<MiniNote>();
    private bool _isSelected;

    /// <summary>作成する。</summary>
    public StepRowViewModel(StepSequencerViewModel owner, TrackViewModel track)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        Track = track ?? throw new ArgumentNullException(nameof(track));
        MoveUpCommand = new RelayCommand(() => _owner.MoveRow(this, -1));
        MoveDownCommand = new RelayCommand(() => _owner.MoveRow(this, 1));
    }

    /// <summary>選択中のトラックの行か（行の頭に印を出す）</summary>
    public bool IsSelected
    {
        get => _isSelected;
        private set => SetProperty(ref _isSelected, value);
    }

    /// <summary>ミキサーの行き先の短い表示（送りが無ければ「―」、あれば「B1」「B1+3」など、送り量が 0 のバスは除く）</summary>
    public string RouteText
    {
        get
        {
            int[] buses = SendBuses();
            return buses.Length == 0 ? "―" : "B" + string.Join("+", buses.Select(b => b + 1));
        }
    }

    /// <summary>ミキサーの行き先の説明</summary>
    public string RouteToolTip
    {
        get
        {
            int[] buses = SendBuses();
            return buses.Length == 0
                ? "ミキサー：マスターへ出す（バスへの送りなし）"
                : $"ミキサー：マスターへ出し、{string.Join("・", buses.Select(b => $"バス{b + 1}"))}へも送る";
        }
    }

    /// <summary>上へ動かす</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>下へ動かす</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>トラック（名前・ミュート・ソロ・音量・パン）</summary>
    public TrackViewModel Track { get; }

    /// <summary>ステップ入力の行か（false ならノートを小さく表示する行）</summary>
    public bool IsStepRow => Track.Model.StepNote is not null;

    /// <summary>鳴らす音の説明（ステップ入力の行は音の名前、それ以外は音色名）</summary>
    public string SoundText => Track.Model.StepNote is int note
        ? $"{DrumMap.NameOf(note)}・{Track.InstrumentPreset}"
        : Track.InstrumentPreset;

    /// <summary>ステップ（ステップ入力の行だけ）</summary>
    public ObservableCollection<StepCellViewModel> Cells { get; } = new();

    /// <summary>小さく表示するノート（ステップ入力でない行だけ）</summary>
    public IReadOnlyList<MiniNote> MiniNotes
    {
        get => _miniNotes;
        private set => SetProperty(ref _miniNotes, value);
    }

    /// <summary>表示を今のデータに合わせる。</summary>
    internal void Update()
    {
        SequencerTrack model = Track.Model;
        OnPropertyChanged(nameof(IsStepRow));
        OnPropertyChanged(nameof(SoundText));
        OnPropertyChanged(nameof(RouteText));
        OnPropertyChanged(nameof(RouteToolTip));
        UpdateSelection();
        if (model.StepNote is int note)
        {
            int count = _owner.StepCount;
            while (Cells.Count > count)
            {
                Cells.RemoveAt(Cells.Count - 1);
            }

            while (Cells.Count < count)
            {
                Cells.Add(new StepCellViewModel(this, Cells.Count));
            }

            foreach (StepCellViewModel cell in Cells)
            {
                cell.Update(_owner.VelocityAt(model, note, cell.Index), IsShaded(cell.Index));
            }

            MiniNotes = Array.Empty<MiniNote>();
        }
        else
        {
            Cells.Clear();
            MiniNotes = MiniNote.Build(model.Notes, _owner.RangeStartTick, _owner.RangeEndTick);
        }
    }

    /// <summary>ステップをオン・オフする。</summary>
    internal bool Toggle(int index) => _owner.Toggle(this, index);

    /// <summary>ステップの強さを変える。</summary>
    internal bool ChangeVelocity(int index, int delta) => _owner.ChangeVelocity(this, index, delta);

    /// <summary>選択中の印を更新する。</summary>
    internal void UpdateSelection() => IsSelected = _owner.IsSelected(Track.Model);

    /// <summary>送り量が 0 より大きいバスの番号（0 から、重複なし、小さい順）。</summary>
    private int[] SendBuses() => Track.Model.Sends.Where(s => s.Level > 0).Select(s => s.Bus).Distinct().Order().ToArray();

    /// <summary>拍ごとに色を変える（1拍おきに濃くする）。</summary>
    private bool IsShaded(int index) => (index / _owner.StepsPerBeat) % 2 == 1;
}

/// <summary>ステップ1つ。</summary>
public sealed class StepCellViewModel : ObservableObject
{
    private readonly StepRowViewModel _row;
    private int _velocity;
    private bool _isShaded;

    /// <summary>作成する。</summary>
    public StepCellViewModel(StepRowViewModel row, int index)
    {
        _row = row ?? throw new ArgumentNullException(nameof(row));
        Index = index;
        ToggleCommand = new RelayCommand(() => _row.Toggle(Index));
    }

    /// <summary>番号（0 から）</summary>
    public int Index { get; }

    /// <summary>ノートがあるか</summary>
    public bool IsOn => _velocity > 0;

    /// <summary>ノートの強さ（オフなら 0）</summary>
    public int Velocity
    {
        get => _velocity;
        private set
        {
            if (SetProperty(ref _velocity, value))
            {
                OnPropertyChanged(nameof(IsOn));
                OnPropertyChanged(nameof(Level));
                OnPropertyChanged(nameof(ToolTip));
            }
        }
    }

    /// <summary>強さの表示の濃さ（オフなら 0、オンは 0.35～1。強いほど濃い）</summary>
    public double Level => _velocity <= 0 ? 0 : 0.35 + (0.65 * _velocity / StepSequencerViewModel.MaxVelocity);

    /// <summary>マス目の説明（オンなら強さ）</summary>
    public string ToolTip => IsOn
        ? $"強さ {_velocity}（ホイールで変える。クリックで消す）"
        : "クリックで置く";

    /// <summary>強さを変える（ホイール用）。オフ・変わらないなら false。</summary>
    public bool ChangeVelocity(int delta) => _row.ChangeVelocity(Index, delta);

    /// <summary>拍の色分けで濃くするか</summary>
    public bool IsShaded
    {
        get => _isShaded;
        private set => SetProperty(ref _isShaded, value);
    }

    /// <summary>オン・オフを切り替える</summary>
    public RelayCommand ToggleCommand { get; }

    /// <summary>表示を更新する。</summary>
    internal void Update(int velocity, bool isShaded)
    {
        Velocity = velocity;
        IsShaded = isShaded;
    }
}

/// <summary>小さく表示するノート1つ（位置と大きさは 0～1 の割合）。</summary>
/// <param name="X">左端（範囲の始まり＝0、終わり＝1）</param>
/// <param name="Width">幅</param>
/// <param name="Y">高さの位置（いちばん高い音＝0、いちばん低い音＝1）</param>
public sealed record MiniNote(double X, double Width, double Y)
{
    /// <summary>範囲に入るノートから作る（範囲外は除き、はみ出す部分は切る）。音の高さは範囲内の最高・最低で割り付ける。</summary>
    public static IReadOnlyList<MiniNote> Build(IEnumerable<NoteEvent> notes, long rangeStart, long rangeEnd)
    {
        ArgumentNullException.ThrowIfNull(notes);
        if (rangeEnd <= rangeStart)
        {
            return Array.Empty<MiniNote>();
        }

        List<NoteEvent> visible = notes.Where(n => n.EndTick > rangeStart && n.StartTick < rangeEnd).ToList();
        if (visible.Count == 0)
        {
            return Array.Empty<MiniNote>();
        }

        int high = visible.Max(n => n.Note);
        int low = visible.Min(n => n.Note);
        double length = rangeEnd - rangeStart;
        return visible
            .Select(n =>
            {
                long start = Math.Max(n.StartTick, rangeStart);
                long end = Math.Min(n.EndTick, rangeEnd);
                double y = high == low ? 0.5 : (double)(high - n.Note) / (high - low);
                return new MiniNote((start - rangeStart) / length, (end - start) / length, y);
            })
            .ToArray();
    }
}
