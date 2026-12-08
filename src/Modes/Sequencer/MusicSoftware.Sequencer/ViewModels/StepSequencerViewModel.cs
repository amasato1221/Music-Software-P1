using System.Collections.ObjectModel;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// ステップ入力の画面（1行＝1トラック）。ステップ入力の行（<see cref="SequencerTrack.StepNote"/> があるトラック）は
/// ボタンで 16 分音符のノートをオン・オフし、それ以外の行はノートを小さく表示する。
/// 表示する範囲は「先頭の小節」から「表示する小節数」（1・2・4）。
/// </summary>
public sealed class StepSequencerViewModel : ObservableObject
{
    /// <summary>新しく置くノートの強さ</summary>
    public const int DefaultVelocity = 100;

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

    /// <summary>1小節のステップ数（拍子に合わせる。4/4 なら 16、3/4 なら 12）</summary>
    public int StepsPerBar => (int)Math.Max(1, _document.Project.TicksPerBar / StepTicks);

    /// <summary>1拍のステップ数（色分けに使う）</summary>
    public int StepsPerBeat => (int)Math.Max(1, _document.Project.TicksPerBeat / StepTicks);

    /// <summary>表示するステップ数</summary>
    public int StepCount => StepsPerBar * BarsShown;

    /// <summary>表示範囲の始まり（ティック）</summary>
    public long RangeStartTick => PageStartBar * _document.Project.TicksPerBar;

    /// <summary>表示範囲の終わり（ティック）</summary>
    public long RangeEndTick => RangeStartTick + (BarsShown * _document.Project.TicksPerBar);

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

    /// <summary>ステップがオンか。</summary>
    internal bool IsOn(SequencerTrack track, int note, int index) => NotesInStep(track, note, StepStartTick(index)).Count > 0;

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

    /// <summary>作成する。</summary>
    public StepRowViewModel(StepSequencerViewModel owner, TrackViewModel track)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        Track = track ?? throw new ArgumentNullException(nameof(track));
    }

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
                cell.Update(_owner.IsOn(model, note, cell.Index), IsShaded(cell.Index));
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

    /// <summary>拍ごとに色を変える（1拍おきに濃くする）。</summary>
    private bool IsShaded(int index) => (index / _owner.StepsPerBeat) % 2 == 1;
}

/// <summary>ステップ1つ。</summary>
public sealed class StepCellViewModel : ObservableObject
{
    private readonly StepRowViewModel _row;
    private bool _isOn;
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
    public bool IsOn
    {
        get => _isOn;
        private set => SetProperty(ref _isOn, value);
    }

    /// <summary>拍の色分けで濃くするか</summary>
    public bool IsShaded
    {
        get => _isShaded;
        private set => SetProperty(ref _isShaded, value);
    }

    /// <summary>オン・オフを切り替える</summary>
    public RelayCommand ToggleCommand { get; }

    /// <summary>表示を更新する。</summary>
    internal void Update(bool isOn, bool isShaded)
    {
        IsOn = isOn;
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
