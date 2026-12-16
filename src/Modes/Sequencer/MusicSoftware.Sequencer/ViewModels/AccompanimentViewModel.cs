using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Accompaniment;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// コードトラック（表示・入力・MIDI からの検出・書き換え）と自動伴奏（バーチャル演奏者）の操作。
/// どの操作も1つの操作として元に戻せる。
/// </summary>
public sealed class AccompanimentViewModel : ObservableObject
{
    private readonly SequencerDocument _doc;
    private readonly Action<string> _report;
    private readonly Func<long> _position;
    private readonly Func<string> _progressionText;
    private readonly Func<int> _newSeed;
    private long? _selectedTick;
    private string _selectedChordText = string.Empty;
    private string? _chordError;
    private int _detectResolution = 1;
    private SessionPart _part = SessionPart.Drums;
    private AccompanimentGenre _genre = AccompanimentGenre.Pop;
    private int _style;
    private double _intensity = 0.5;
    private double _loudness = 0.5;
    private int _seed;

    /// <summary>作成する。</summary>
    /// <param name="document">編集中のデータ</param>
    /// <param name="report">ステータスバーへの表示</param>
    /// <param name="position">再生位置（ティック）</param>
    /// <param name="progressionText">コード進行の入力欄の文字</param>
    /// <param name="newSeed">「別パターン」の乱数の種を作る（テストで差し替える）</param>
    public AccompanimentViewModel(SequencerDocument document, Action<string> report, Func<long> position, Func<string> progressionText, Func<int>? newSeed = null)
    {
        _doc = document ?? throw new ArgumentNullException(nameof(document));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _position = position ?? throw new ArgumentNullException(nameof(position));
        _progressionText = progressionText ?? throw new ArgumentNullException(nameof(progressionText));
        _newSeed = newSeed ?? (() => System.Random.Shared.Next());
        _doc.SelectedTrackChanged += (_, _) => LoadFromSelectedTrack();
        _doc.Changed += (_, _) => OnDocumentChanged();

        ProgressionToChordTrackCommand = new RelayCommand(() => ProgressionToChordTrack());
        DetectCommand = new RelayCommand(() => DetectFromSelectedTrack());
        ApplyChordCommand = new RelayCommand(() => ApplySelectedChord(), () => SelectedRegion is not null);
        DeleteChordCommand = new RelayCommand(() => DeleteSelectedChord(), () => SelectedRegion is not null);
        ClearChordTrackCommand = new RelayCommand(() => ClearChordTrack(), () => _doc.Project.ChordTrack.Count > 0);
        GenerateCommand = new RelayCommand(() => Generate());
        VariationCommand = new RelayCommand(() => NewVariation());
        RegenerateAllCommand = new RelayCommand(() => RegenerateAll(), () => _doc.Project.Tracks.Any(t => t.Accompaniment is not null));
        LoadFromSelectedTrack();
    }

    /// <summary>コードトラックが変わった（コード帯の再描画用）</summary>
    public event EventHandler? ChordTrackChanged;

    // ───── コードトラック ─────

    /// <summary>コードトラックのコード（位置順）</summary>
    public IReadOnlyList<ChordRegion> Regions => _doc.Project.ChordTrack;

    /// <summary>選択中のコード（なければ null）</summary>
    public ChordRegion? SelectedRegion => _selectedTick is long t ? ChordTrack.At(Regions, t) : null;

    /// <summary>選択中のコードの書き換え欄</summary>
    public string SelectedChordText
    {
        get => _selectedChordText;
        set => SetProperty(ref _selectedChordText, value ?? string.Empty);
    }

    /// <summary>コード名を読めなかったときの表示</summary>
    public string? ChordError
    {
        get => _chordError;
        private set => SetProperty(ref _chordError, value);
    }

    /// <summary>検出の細かさの選択肢</summary>
    public IReadOnlyList<KeyValuePair<int, string>> Resolutions => ChordDetector.Resolutions;

    /// <summary>検出の細かさ（1=1小節、2=半小節、0=1拍）</summary>
    public int DetectResolution
    {
        get => _detectResolution;
        set => SetProperty(ref _detectResolution, value);
    }

    /// <summary>コード進行の入力欄からコードトラックへ</summary>
    public RelayCommand ProgressionToChordTrackCommand { get; }

    /// <summary>選択中のトラックの MIDI からコードを検出</summary>
    public RelayCommand DetectCommand { get; }

    /// <summary>選択中のコードを書き換える</summary>
    public RelayCommand ApplyChordCommand { get; }

    /// <summary>選択中のコードを消す</summary>
    public RelayCommand DeleteChordCommand { get; }

    /// <summary>コードトラックを空にする</summary>
    public RelayCommand ClearChordTrackCommand { get; }

    /// <summary>位置のコードを選ぶ（コード帯のクリック）。コードがなければ選択を外す。</summary>
    public void SelectChordAt(long tick)
    {
        _selectedTick = ChordTrack.At(Regions, tick) is { } region ? region.StartTick : null;
        SelectedChordText = SelectedRegion?.Name ?? string.Empty;
        ChordError = null;
        RaiseChordState();
    }

    /// <summary>
    /// コード進行の入力欄の文字を、再生位置のある小節の頭からコードトラックに入れる（その範囲は上書き）。
    /// </summary>
    public bool ProgressionToChordTrack()
    {
        SequencerProject project = _doc.Project;
        // 拍子が途中で変わる曲では、入れ始める小節の長さで 1 小節を数える
        Arrangement.BarTimeline timeline = project.BuildTimeline();
        long start = timeline.FloorToBar(Math.Max(0, _position()));
        ProgressionParseResult result = ChordProgression.Parse(_progressionText(), timeline.BarLength(timeline.BarIndexAt(start)));
        if (!result.IsValid)
        {
            _report(result.Errors.Count > 0 ? "読めないコード：" + string.Join("、", result.Errors) : "コードが入っていません。");
            return false;
        }

        IReadOnlyList<ChordRegion> added = ChordTrack.FromProgression(result, start);
        _doc.History.Execute(new SetChordTrackCommand(project, ChordTrack.Overwrite(project.ChordTrack, added), "コードトラックへ入力"));
        _report($"コードトラックに {added.Count} 個のコードを入れました。");
        return true;
    }

    /// <summary>選択中のトラックのノートからコードを検出してコードトラックに入れる（検出した範囲は上書き）。</summary>
    public bool DetectFromSelectedTrack()
    {
        if (_doc.SelectedTrack is not { } track)
        {
            return false;
        }

        if (track.IsDrum)
        {
            _report("ドラムのトラックからはコードを検出できません。和音やベースのトラックを選んでください。");
            return false;
        }

        if (track.Notes.Count == 0)
        {
            _report("選択中のトラックにノートがありません。");
            return false;
        }

        SequencerProject project = _doc.Project;
        long segment = ChordDetector.SegmentTicks(DetectResolution, project.TicksPerBar, project.TicksPerBeat);
        IReadOnlyList<ChordRegion> found = ChordDetector.Detect(track.Notes, segment);
        if (found.Count == 0)
        {
            _report("コードを判定できませんでした（和音になっていない可能性があります）。");
            return false;
        }

        _doc.History.Execute(new SetChordTrackCommand(project, ChordTrack.Overwrite(project.ChordTrack, found), "コードの検出"));
        _report($"{found.Count} 個のコードを検出しました（精度は目安です。違うところはコード帯で直せます）。");
        return true;
    }

    /// <summary>選択中のコードを書き換え欄のコード名にする。</summary>
    public bool ApplySelectedChord()
    {
        if (SelectedRegion is not { } region)
        {
            return false;
        }

        if (!ChordSymbol.TryParse(SelectedChordText, out ChordSymbol? chord))
        {
            ChordError = "コード名を読めません";
            return false;
        }

        ChordError = null;
        List<ChordRegion> after = Regions.Select(r => r.Clone()).ToList();
        after.First(r => r.StartTick == region.StartTick).Name = chord!.Name;
        _doc.History.Execute(new SetChordTrackCommand(_doc.Project, after, "コードの書き換え"));
        SelectedChordText = chord.Name;
        return true;
    }

    /// <summary>選択中のコードを消す。</summary>
    public bool DeleteSelectedChord()
    {
        if (SelectedRegion is not { } region)
        {
            return false;
        }

        List<ChordRegion> after = Regions.Where(r => r.StartTick != region.StartTick).Select(r => r.Clone()).ToList();
        _doc.History.Execute(new SetChordTrackCommand(_doc.Project, after, "コードの削除"));
        _selectedTick = null;
        SelectedChordText = string.Empty;
        RaiseChordState();
        return true;
    }

    /// <summary>コードトラックを空にする。</summary>
    public bool ClearChordTrack()
    {
        if (Regions.Count == 0)
        {
            return false;
        }

        _doc.History.Execute(new SetChordTrackCommand(_doc.Project, Array.Empty<ChordRegion>(), "コードトラックの消去"));
        _selectedTick = null;
        SelectedChordText = string.Empty;
        RaiseChordState();
        return true;
    }

    // ───── 自動伴奏 ─────

    /// <summary>演奏者の選択肢</summary>
    public IReadOnlyList<KeyValuePair<SessionPart, string>> Parts => AccompanimentCatalog.Parts;

    /// <summary>ジャンルの選択肢</summary>
    public IReadOnlyList<KeyValuePair<AccompanimentGenre, string>> Genres => AccompanimentCatalog.Genres;

    /// <summary>演奏者</summary>
    public SessionPart Part
    {
        get => _part;
        set
        {
            if (SetProperty(ref _part, value))
            {
                OnPropertyChanged(nameof(Styles));
                OnPropertyChanged(nameof(Style));
                OnPropertyChanged(nameof(GenerateText));
            }
        }
    }

    /// <summary>ジャンル</summary>
    public AccompanimentGenre Genre
    {
        get => _genre;
        set => SetProperty(ref _genre, value);
    }

    /// <summary>演奏者ごとのスタイルの選択肢</summary>
    public IReadOnlyList<string> Styles => AccompanimentCatalog.Styles(_part);

    /// <summary>スタイル（0～2）</summary>
    public int Style
    {
        get => _style;
        set => SetProperty(ref _style, Math.Clamp(value, 0, AccompanimentCatalog.StyleCount - 1));
    }

    /// <summary>激しさ（0=シンプル～1=手数多め）</summary>
    public double Intensity
    {
        get => _intensity;
        set => SetProperty(ref _intensity, Math.Clamp(value, 0, 1));
    }

    /// <summary>強さ（0=小さめ～1=大きめ）</summary>
    public double Loudness
    {
        get => _loudness;
        set => SetProperty(ref _loudness, Math.Clamp(value, 0, 1));
    }

    /// <summary>乱数の種</summary>
    public int Seed => _seed;

    /// <summary>選択中のトラックが同じ演奏者の伴奏トラック（作り直す対象）か</summary>
    public bool IsEditingAccompanimentTrack => _doc.SelectedTrack?.Accompaniment?.Part == _part;

    /// <summary>作成ボタンの文字</summary>
    public string GenerateText => IsEditingAccompanimentTrack ? "このトラックを作り直す" : "伴奏トラックを作る";

    /// <summary>伴奏を作る（または選択中の伴奏トラックを作り直す）</summary>
    public RelayCommand GenerateCommand { get; }

    /// <summary>乱数の種を変えて作り直す</summary>
    public RelayCommand VariationCommand { get; }

    /// <summary>すべての伴奏トラックを今のコードトラックに合わせて作り直す</summary>
    public RelayCommand RegenerateAllCommand { get; }

    /// <summary>今の設定</summary>
    public AccompanimentSettings CurrentSettings => new()
    {
        Part = _part,
        Genre = _genre,
        Style = _style,
        Intensity = _intensity,
        Loudness = _loudness,
        Seed = _seed,
    };

    /// <summary>
    /// 伴奏を作る。選択中のトラックが同じ演奏者の伴奏トラックならそのトラックを作り直し、
    /// そうでなければ新しいトラックを足す。
    /// </summary>
    public bool Generate()
    {
        SequencerProject project = _doc.Project;
        if (project.ChordTrack.Count == 0)
        {
            _report("コードトラックが空です。先にコード進行を入れるか、MIDI から検出してください。");
            return false;
        }

        AccompanimentSettings settings = CurrentSettings;
        if (IsEditingAccompanimentTrack)
        {
            SequencerTrack target = _doc.SelectedTrack!;
            _doc.History.Execute(new CompositeCommand("伴奏の作り直し", new IEditCommand[]
            {
                ReplaceNotes(target, settings),
                new SetAccompanimentCommand(target, settings),
            }));
            _report($"{target.Name} を作り直しました。");
            return true;
        }

        if (project.Tracks.Count >= SequencerProject.MaxTracks)
        {
            _report($"トラックは {SequencerProject.MaxTracks} 個までです。");
            return false;
        }

        var track = new SequencerTrack
        {
            Name = AccompanimentCatalog.TrackName(settings),
            InstrumentPreset = AccompanimentCatalog.DefaultPreset(settings.Part, settings.Style),
            IsDrum = settings.Part == SessionPart.Drums,
            Accompaniment = settings,
            Notes = Create(settings).ToList(),
        };
        _doc.History.Execute(new Editing.AddTrackCommand(project, track, project.Tracks.Count));
        _doc.SelectedTrackIndex = project.Tracks.Count - 1;
        _report($"{track.Name} を作りました（{track.Notes.Count} 音）。MIDI なので1音ずつ直せます。");
        return true;
    }

    /// <summary>乱数の種を変えて作る（「別パターン」）。</summary>
    public bool NewVariation()
    {
        _seed = _newSeed();
        OnPropertyChanged(nameof(Seed));
        return Generate();
    }

    /// <summary>すべての伴奏トラックを、それぞれの設定と今のコードトラックで作り直す。</summary>
    public bool RegenerateAll()
    {
        SequencerProject project = _doc.Project;
        SequencerTrack[] tracks = project.Tracks.Where(t => t.Accompaniment is not null).ToArray();
        if (tracks.Length == 0 || project.ChordTrack.Count == 0)
        {
            _report(tracks.Length == 0 ? "伴奏トラックがありません。" : "コードトラックが空です。");
            return false;
        }

        _doc.History.Execute(new CompositeCommand("伴奏をコードに合わせる", tracks.Select(t => ReplaceNotes(t, t.Accompaniment!)).ToArray()));
        _report($"{tracks.Length} 個の伴奏トラックをコードトラックに合わせて作り直しました。");
        return true;
    }

    /// <summary>
    /// トラックのノートのうち、コードトラックの範囲（と前回の伴奏の範囲）で始まるものを、新しく作ったノートに置き換える操作。
    /// 範囲の外のノートはそのまま残す。
    /// </summary>
    private CompositeCommand ReplaceNotes(SequencerTrack track, AccompanimentSettings settings)
    {
        (long start, long end) = ChordTrack.Span(_doc.Project.ChordTrack)!.Value;
        NoteEvent[] old = track.Notes.Where(n => n.StartTick >= start && n.StartTick < end).ToArray();
        return new CompositeCommand("伴奏の置き換え", new IEditCommand[]
        {
            new RemoveNotesCommand(track, old),
            new AddNotesCommand(track, Create(settings)),
        });
    }

    private IReadOnlyList<NoteEvent> Create(AccompanimentSettings settings)
    {
        SequencerProject project = _doc.Project;
        return AccompanimentGenerator.Generate(settings, project.ChordTrack, project.Numerator, project.TicksPerBeat);
    }

    /// <summary>選択中のトラックが伴奏トラックなら、その設定を画面に出す。</summary>
    private void LoadFromSelectedTrack()
    {
        if (_doc.SelectedTrack?.Accompaniment is { } settings)
        {
            AccompanimentSettings s = AccompanimentCatalog.Normalize(settings);
            Part = s.Part;
            Genre = s.Genre;
            Style = s.Style;
            Intensity = s.Intensity;
            Loudness = s.Loudness;
            _seed = s.Seed;
            OnPropertyChanged(nameof(Seed));
        }

        OnPropertyChanged(nameof(IsEditingAccompanimentTrack));
        OnPropertyChanged(nameof(GenerateText));
    }

    private void OnDocumentChanged()
    {
        if (_selectedTick is not null && SelectedRegion is null)
        {
            _selectedTick = null;
            SelectedChordText = string.Empty;
        }

        RaiseChordState();
        OnPropertyChanged(nameof(IsEditingAccompanimentTrack));
        OnPropertyChanged(nameof(GenerateText));
        RegenerateAllCommand.RaiseCanExecuteChanged();
    }

    private void RaiseChordState()
    {
        OnPropertyChanged(nameof(Regions));
        OnPropertyChanged(nameof(SelectedRegion));
        ApplyChordCommand.RaiseCanExecuteChanged();
        DeleteChordCommand.RaiseCanExecuteChanged();
        ClearChordTrackCommand.RaiseCanExecuteChanged();
        ChordTrackChanged?.Invoke(this, EventArgs.Empty);
    }
}
