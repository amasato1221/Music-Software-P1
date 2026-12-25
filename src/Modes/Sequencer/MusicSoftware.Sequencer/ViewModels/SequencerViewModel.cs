using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Help;
using MusicSoftware.Audio.Effects;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Music;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Recovery;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.Recording;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// シーケンサー画面の状態と操作（ファイル、再生、録音、トラック、テンポ、グリッド）。
/// ピアノロールの編集は <see cref="PianoRoll"/> が受け持つ。
/// </summary>
public sealed partial class SequencerViewModel : ObservableObject, IDisposable
{
    /// <summary>プロジェクトのファイルの種類</summary>
    public const string ProjectFilter = "シーケンサーのプロジェクト (*.msproj)|*.msproj";

    /// <summary>MIDI ファイルの種類</summary>
    public const string MidiFilter = "標準 MIDI ファイル (*.mid;*.midi)|*.mid;*.midi";

    /// <summary>WAV ファイルの種類</summary>
    public const string WavFilter = "WAV ファイル (*.wav)|*.wav";

    private const string DialogTitle = "シーケンサー";

    // サンプラーの音色名の決まり（サンプラーのモードの KitRepository と同じ。モード同士は参照しないため写している）
    private const string SamplerPresetPrefix = "サンプラー: ";
    private const string SamplerPadsSuffix = " (パッド)";
    private const int SamplerFirstPadNote = 36;
    private const int SamplerPadCount = 16;

    /// <summary>ピアノロールの下のチャンネルラックの最小の高さ</summary>
    public const double MinRackHeight = 60;

    /// <summary>ピアノロールの下のチャンネルラックの最大の高さ</summary>
    public const double MaxRackHeight = 2000;

    private readonly ModeContext _context;
    private readonly Dictionary<SequencerTrack, ISynthesizer> _synths = new();
    private readonly SequencerInstrumentFactory _instruments;
    private readonly IDisposable _sourceHandle;
    private readonly SequencerSettings _settings;
    private readonly Dictionary<string, Vst3PluginInfo> _vst3Instruments = new(StringComparer.Ordinal);
    private GridValue _selectedGrid;
    private long _positionTick;
    private bool _isPlaying;
    private bool _isRecording;
    private bool _isExporting;
    private double _exportProgress;
    private int _keyboardOctave = 4;
    private CancellationTokenSource? _exportCancel;
    private TrackViewModel? _selectedTrack;
    private volatile ISynthesizer? _inputSynth;
    private string _chordText = "C";
    private string _progressionText = "C | Am | F | G7";
    private ProgressionPreset? _selectedProgressionPreset;
    private bool _fillingPreset;
    private string? _progressionError;
    private string _noteNumberText = "60 62 64 65 67";
    private string? _noteNumberError;
    private SequencerViewKind _view;
    private bool _isFullScreen;
    private bool _isAssistPanelOpen;
    private bool _disposed;
    private SequencerDisplay _display = SequencerDisplay.PianoRoll;
    private AudioClipLibrary _audioClips = new();
    private bool _unsyncedClipsWarned;

    /// <summary>作成する。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="drums">ドラムの音の置き場所（null なら <see cref="SequencerMode"/> の既定の場所）</param>
    public SequencerViewModel(ModeContext context, DrumLibrary? drums = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Drums = drums ?? new DrumLibrary(SequencerMode.BuiltInDrumDirectory, SequencerMode.UserDrumDirectory, context.Logger);
        _instruments = new SequencerInstrumentFactory(context.SynthesizerFactory, Drums, context.Vst3Host);
        Steps = new StepSequencerViewModel(Document, () => Tracks);
        Steps.StepTurnedOn += (_, e) => PreviewStep(e.Track, e.Note);
        _settings = context.Settings.Load<SequencerSettings>(ModeIds.Sequencer);
        Clock = new TransportClock();
        Player = new SequencePlayer(Clock, vst3Host: context.Vst3Host)
        {
            MetronomeEnabled = _settings.Metronome,
            MetronomeVolume = _settings.MetronomeVolume,
        };
        Mixer = new MixerViewModel(Document, EffectFactory.TryCreate, EffectFactory.Types)
        {
            Plugins = new MixerPluginSupport(context.Vst3Host, Player.FindInsertEffect, context.Status.Report),
        };
        MasteringPreview = new MasteringPreviewViewModel(
            _settings,
            PreviewProjectKey,
            RenderForPreview,
            (mix, options, token) => RunInBackground(() => AudioExporter.PlanMastering(mix, options, null, token)),
            settings => Player.Mastering = settings is null ? null : MasteringChain.From(Clock.SampleRate, settings),
            report => new DispatcherProgress(context, report),
            ex => context.Logger.Warn("マスタリング試聴の解析に失敗", ex));
        Mixer.MasteringPreview = MasteringPreview;
        Mixer.TrackMenuProvider = index => index >= 0 && index < Tracks.Count ? TrackMenu.Build(this, Tracks[index]) : Array.Empty<PianoRollMenuItem>();
        PianoRoll = new PianoRollViewModel(Document);
        PianoRoll.PreviewRequested += (_, e) => PreviewNote(e);
        PianoRoll.PlacementRejected += (_, message) => _context.Status.Report(message);
        PianoRoll.IsNoteAllowed = IsNoteAllowed;
        PianoRoll.Chord = ChordSymbol.Parse(_chordText);
        AudioClipEditor = new AudioClipEditor(Document, PianoRoll);
        AudioClipEditor.SourceSeconds = clip => AudioClips.Get(clip.FilePath)?.DurationSeconds;

        // 曲のテンポに合わせるクリップの音ができたら、再生のデータを作り直す（Issue #166。閉じたあとにできたときは何もしない）
        ClipStretches.Rendered += (_, _) => _context.Dispatcher.Post(OnClipStretched);
        Automation = new AutomationViewModel(Document, () => PianoRoll.GridTicks, () => Player.IsPlaying, () => Player.PositionTick)
        {
            ExtraParameters = MixerAutomationParameters,
        };
        Mixer.KnobChanged += (_, e) => Automation.OnKnobChanged(e.Track, e.ParameterId, e.Normalized);
        Mixer.Clipped += (_, _) => _context.Status.Report(MixerViewModel.ClipWarningText);
        _selectedGrid = Quantizer.Grids[Math.Clamp(_settings.GridIndex, 0, Quantizer.Grids.Count - 1)];
        PianoRoll.GridTicks = _selectedGrid.Ticks;
        Score = new ScoreViewModel(Document, PianoRoll) { IsNoteAllowed = IsNoteAllowed };
        Arrange = new ArrangeViewModel(Document);
        Score.PreviewRequested += (_, e) => PreviewNote(e);
        Score.StatusMessage += (_, message) => _context.Status.Report(message);
        Document.Changed += (_, _) => OnDocumentChanged();
        Document.ProjectReplaced += (_, _) => OnProjectReplaced();
        Document.History.Applied += (_, _) => RefreshSettingProperties();
        Document.SelectedTrackChanged += (_, _) => SyncSelectedTrack();

        OpenSampleSongCommand = new RelayCommand(() => OpenSampleSong());
        NewCommand = new RelayCommand(() => New());
        OpenCommand = new RelayCommand(() => Open());
        SaveCommand = new RelayCommand(() => Save());
        SaveAsCommand = new RelayCommand(() => SaveAs());
        CollectAndSaveCommand = new RelayCommand(() => CollectAndSave());
        RelinkFilesCommand = new RelayCommand(() => RelinkFiles());
        ImportMidiCommand = new RelayCommand(() => ImportMidi());
        ExportMidiCommand = new RelayCommand(() => ExportMidi());
        ExportAudioCommand = new RelayCommand(() => _ = ExportAudioAsync(), () => !IsExporting);
        CancelExportCommand = new RelayCommand(CancelExport);
        UndoCommand = new RelayCommand(() => Undo(), () => Document.History.CanUndo);
        RedoCommand = new RelayCommand(() => Redo(), () => Document.History.CanRedo);
        CutCommand = new RelayCommand(() => PianoRoll.Cut());
        DuplicateCommand = new RelayCommand(() => PianoRoll.Duplicate());
        CopyCommand = new RelayCommand(() => PianoRoll.Copy());
        PasteCommand = new RelayCommand(() => PianoRoll.Paste(PositionTick));
        DeleteCommand = new RelayCommand(() => DeleteSelection());
        SelectAllCommand = new RelayCommand(PianoRoll.SelectAll);
        QuantizeCommand = new RelayCommand(() => PianoRoll.Quantize());
        ToggleFullScreenCommand = new RelayCommand(() => ToggleFullScreen(), () => IsFullScreen || CanUseFullScreen);
        FitArrangeCommand = new RelayCommand(Arrange.FitToWidth);
        ExitFullScreenCommand = new RelayCommand(ExitFullScreen);
        ToggleAssistPanelCommand = new RelayCommand(() => IsAssistPanelOpen = !IsAssistPanelOpen);
        PlayCommand = new RelayCommand(TogglePlay);
        StopCommand = new RelayCommand(StopTransport);
        RewindCommand = new RelayCommand(Rewind);
        RecordCommand = new RelayCommand(ToggleRecord);
        AddTrackCommand = new RelayCommand(() => AddTrack(), () => Document.Project.Tracks.Count < SequencerProject.MaxTracks);
        RemoveTrackCommand = new RelayCommand(() => RemoveTrack(), () => Document.Project.Tracks.Count > 1);
        AddAudioTrackCommand = new RelayCommand(() => AddAudioTrackFromFiles(), () => Document.Project.Tracks.Count < SequencerProject.MaxTracks);
        InputProgressionCommand = new RelayCommand(() => InputProgression());
        PropertyChanged += OnOwnPropertyChanged;
        // 一覧の行のボタンから引数付きで呼ぶ。引数が届く前に実行可否を聞かれても無効にならないよう、可否は判定しない
        OpenInstrumentEditorCommand = new RelayCommand(p => OpenInstrumentEditor(p as TrackViewModel), null);
        InputNoteNumbersCommand = new RelayCommand(() => InputNoteNumbers());
        InsertChordDiagramCommand = new RelayCommand(() => Score.InsertChordDiagram(PianoRoll.Selection.Count > 0 ? PianoRoll.Selection.Min(n => n.StartTick) : PositionTick));
        StringUpCommand = new RelayCommand(() => Score.ChangeString(-1));
        StringDownCommand = new RelayCommand(() => Score.ChangeString(1));
        ResetStringsCommand = new RelayCommand(() => Score.ResetStrings());
        ApplyLengthCommand = new RelayCommand(() => Score.ApplyInputDurationToSelection());
        AddSoundFileRowsCommand = new RelayCommand(() => AddSoundFileRows());
        Accompaniment = new AccompanimentViewModel(Document, m => _context.Status.Report(m), () => PositionTick, () => ProgressionText);
        AudioRecording = new AudioRecordingViewModel(context, _settings, Document, Clock, () => Player.PositionTick, () => AudioClips, StopTransport);
        TimeChanges = new TimeChangesViewModel(Document);
        TimeChanges.Changed += (_, _) => OnTimeChangesChanged();
        TapTempoCommand = new RelayCommand(() => TapTempoNow());

        _sourceHandle = context.AudioOutput.AddSource(Player, "シーケンサー");
        OnProjectReplaced();
        OnDocumentChanged();
    }

    /// <summary>編集中のデータ</summary>
    public SequencerDocument Document { get; } = new();

    /// <summary>テンポ・拍子の変化点の編集（Issue #164）</summary>
    public TimeChangesViewModel TimeChanges { get; }

    /// <summary>「タップ」ボタン（押した間隔からテンポを決める。Issue #164）</summary>
    public RelayCommand TapTempoCommand { get; }

    /// <summary>「テンポ・拍子の変化」ダイアログ（D-13）を開く処理（画面側が入れる）。OK なら true。null なら画面を出さない</summary>
    public Func<TimeChangeDialogViewModel, bool>? TimeChangeDialogHandler { get; set; }

    /// <summary>タップテンポの時計（テスト用に差し替える）</summary>
    internal Func<TimeSpan> TapClock { get; set; } = () => TimeSpan.FromTicks(System.Diagnostics.Stopwatch.GetTimestamp() * TimeSpan.TicksPerSecond / System.Diagnostics.Stopwatch.Frequency);

    private readonly TapTempo _tapTempo = new();

    /// <summary>
    /// タップテンポ。<see cref="TapTempo.MinTaps"/> 回目から、押した間隔のテンポを曲の最初のテンポ（テンポ欄）に入れる（小数第1位まで。続けて押した分は 1 つの操作として元に戻せる）。
    /// </summary>
    /// <returns>テンポを決めたら true</returns>
    public bool TapTempoNow()
    {
        double? bpm = _tapTempo.Tap(TapClock());
        if (bpm is not double value)
        {
            _context.Status.Report($"タップ：あと {TapTempo.MinTaps - _tapTempo.Count} 回押すとテンポが決まります。");
            return false;
        }

        Tempo = Math.Round(value, 1);
        _context.Status.Report($"タップでテンポを {Tempo:0.#} にしました。");
        return true;
    }

    /// <summary>
    /// 位置を含む小節の「テンポ・拍子の変化」ダイアログを開き、OK なら反映する（ルーラーのダブルクリック・右クリックから呼ぶ）。
    /// </summary>
    /// <returns>曲が変わったら true</returns>
    public bool EditTimeChangesAt(long tick)
    {
        if (TimeChangeDialogHandler is null)
        {
            return false;
        }

        TimeChangeDialogViewModel dialog = TimeChanges.CreateDialog(tick);
        if (!TimeChangeDialogHandler(dialog))
        {
            return false;
        }

        if (dialog.Error is { } error)
        {
            _context.Status.ReportWarning(error);
            return false;
        }

        return TimeChanges.Apply(dialog);
    }

    /// <summary>ルーラーの右クリックメニュー（テンポ・拍子の変化点 Issue #164、マーカー・小節の操作 Issue #163）。</summary>
    /// <param name="tick">右クリックした位置（その位置を含む小節が対象）</param>
    public IReadOnlyList<PianoRollMenuItem> RulerMenu(long tick)
    {
        long at = Math.Max(0, tick);
        var items = new List<PianoRollMenuItem>
        {
            new("この小節のテンポ・拍子を変える…", null, () => EditTimeChangesAt(at), Array.Empty<PianoRollMenuItem>(), TimeChangeDialogHandler is not null),
            new("この小節の変化をなくす", null, () => TimeChanges.RemoveAt(at), Array.Empty<PianoRollMenuItem>(), TimeChanges.HasChangeAt(at)),
            PianoRollMenuItem.Separator,
        };
        items.AddRange(MarkerMenuItems(at));
        items.Add(PianoRollMenuItem.Separator);
        items.Add(new PianoRollMenuItem("小節", null, null, BarMenu()));
        return items;
    }

    /// <summary>テンポ・拍子の変化点が変わった（元に戻したときも）。テンポ欄・拍子欄と画面を直す。</summary>
    private void OnTimeChangesChanged()
    {
        WarnUnsyncedClips();
        OnPropertyChanged(nameof(Tempo));
        OnPropertyChanged(nameof(Numerator));
        OnPropertyChanged(nameof(Denominator));
        PianoRoll.Invalidate();
        Arrange.Invalidate();
        AudioClipEditor.Invalidate();
    }

    /// <summary>音声トラックの打ち込み欄（クリップの選択・移動・削除）</summary>
    public AudioClipEditor AudioClipEditor { get; }

    /// <summary>曲のテンポに合わせるクリップの伸び縮みの結果（再生と書き出しで共用。Issue #166）</summary>
    public ClipStretchCache ClipStretches { get; } = new();

    /// <summary>裏で伸び縮みさせた音ができた（閉じたあとなら何もしない）。</summary>
    private void OnClipStretched()
    {
        if (!_disposed)
        {
            RebuildPlayback();
        }
    }

    /// <summary>
    /// テンポを変えたとき、曲のテンポに合わせていない音声クリップがあれば「ずれます」と知らせる（Issue #166）。
    /// 曲を開き直すまでは 1 回だけ知らせる。
    /// </summary>
    private void WarnUnsyncedClips()
    {
        int unsynced = Document.Project.Tracks.Sum(t => t.Clips.Count(c => !c.IsTempoSynced));
        if (unsynced == 0 || _unsyncedClipsWarned)
        {
            return;
        }

        _unsyncedClipsWarned = true;
        _context.Status.ReportWarning($"曲のテンポに合わせていない音声クリップが {unsynced} 個あり、元の速さのまま鳴るため曲とずれます（クリップを右クリック →「曲のテンポに合わせる」）。");
    }

    /// <summary>音声トラックへの直接録音（録音待ち・入力デバイス・遅れの補正。Issue #115）</summary>
    public AudioRecordingViewModel AudioRecording { get; }

    /// <summary>
    /// 音声クリップのファイルを読む部品。画面側が MP3 なども読めるものに差し替える（差し替えると再生データを作り直す）。
    /// </summary>
    public AudioClipLibrary AudioClips
    {
        get => _audioClips;
        set
        {
            _audioClips = value ?? throw new ArgumentNullException(nameof(value));
            RefreshClipDurations();
            RebuildPlayback();
        }
    }

    /// <summary>選択中のトラックが音声トラックか（打ち込み欄をピアノロールの代わりに波形の表示にする）</summary>
    public bool IsAudioTrackSelected => Document.SelectedTrack?.IsAudio == true;

    /// <summary>
    /// ピアノロールに重ねて出す案内（Issue #190）。MIDI トラックを選んでいて、曲にノートも音声クリップも1つもないときだけ出す（ほかは null）。
    /// </summary>
    public EmptyListHint? PianoRollHint => EmptyListHints.ShouldShowPianoRollHint(
        Document.SelectedNoteTrack is not null,
        Document.Project.Tracks.Exists(t => t.Notes.Count > 0),
        Document.Project.Tracks.Exists(t => t.Clips.Count > 0)) ? EmptyListHints.PianoRoll : null;

    /// <summary>サンプル曲を開く（ピアノロールの案内のボタン）</summary>
    public RelayCommand OpenSampleSongCommand { get; }

    /// <summary>音声ファイルを選んで音声トラックとして追加する</summary>
    public RelayCommand AddAudioTrackCommand { get; }

    /// <summary>楽譜・TAB譜</summary>
    public ScoreViewModel Score { get; }

    /// <summary>右側の表示の選択肢</summary>
    public IReadOnlyList<KeyValuePair<SequencerDisplay, string>> Displays { get; } = new[]
    {
        new KeyValuePair<SequencerDisplay, string>(SequencerDisplay.PianoRoll, "ピアノロール"),
        new KeyValuePair<SequencerDisplay, string>(SequencerDisplay.Score, "楽譜"),
        new KeyValuePair<SequencerDisplay, string>(SequencerDisplay.Tab, "TAB譜"),
        new KeyValuePair<SequencerDisplay, string>(SequencerDisplay.ScoreAndTab, "楽譜＋TAB"),
    };

    /// <summary>右側の表示（ピアノロール／楽譜／TAB譜／楽譜＋TAB）</summary>
    public SequencerDisplay Display
    {
        get => _display;
        set
        {
            if (SetProperty(ref _display, value))
            {
                Score.View = value switch
                {
                    SequencerDisplay.Tab => ScoreView.Tab,
                    SequencerDisplay.ScoreAndTab => ScoreView.ScoreAndTab,
                    _ => ScoreView.Score,
                };
                OnPropertyChanged(nameof(IsPianoRollVisible));
                OnPropertyChanged(nameof(IsScoreVisible));
            }
        }
    }

    /// <summary>ピアノロールを表示しているか</summary>
    public bool IsPianoRollVisible => _display == SequencerDisplay.PianoRoll;

    /// <summary>楽譜・TAB譜を表示しているか</summary>
    public bool IsScoreVisible => _display != SequencerDisplay.PianoRoll;

    /// <summary>コードダイアグラムを挿入する（選択中の最初の音、なければ再生位置）</summary>
    public RelayCommand InsertChordDiagramCommand { get; }

    /// <summary>選択中の音を1つ高い弦へ</summary>
    public RelayCommand StringUpCommand { get; }

    /// <summary>選択中の音を1つ低い弦へ</summary>
    public RelayCommand StringDownCommand { get; }

    /// <summary>選択中の音の弦を自動に戻す</summary>
    public RelayCommand ResetStringsCommand { get; }

    /// <summary>選択中の音の長さを、入力する長さにする</summary>
    public RelayCommand ApplyLengthCommand { get; }

    /// <summary>ピアノロール</summary>
    public PianoRollViewModel PianoRoll { get; }

    /// <summary>アレンジ画面（全トラックを時間軸に並べた表示。Issue #160）</summary>
    public ArrangeViewModel Arrange { get; }

    /// <summary>アレンジ画面で、曲全体が幅に収まるように表示する</summary>
    public RelayCommand FitArrangeCommand { get; }

    /// <summary>オートメーション（選択中のトラックのレーン）</summary>
    public AutomationViewModel Automation { get; }

    /// <summary>ステップ入力</summary>
    public StepSequencerViewModel Steps { get; }

    /// <summary>ドラムの音の置き場所</summary>
    public DrumLibrary Drums { get; }

    /// <summary>ミキサー</summary>
    public MixerViewModel Mixer { get; }

    /// <summary>マスタリングの試聴（ミキサー画面の上の行に出す）</summary>
    public MasteringPreviewViewModel MasteringPreview { get; }

    /// <summary>表示中の画面（ピアノロール・ステップ入力・ミキサー・アレンジ）</summary>
    public SequencerViewKind View
    {
        get => _view;
        set
        {
            if (SetProperty(ref _view, value))
            {
                OnPropertyChanged(nameof(IsPianoRollView));
                OnPropertyChanged(nameof(IsStepView));
                OnPropertyChanged(nameof(IsMixerView));
                OnPropertyChanged(nameof(IsArrangeView));

                // ミキサーとアレンジは全画面の対象外のため、切り替えたら全画面を終える
                if (!CanUseFullScreen)
                {
                    ExitFullScreen();
                }

                ToggleFullScreenCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>ステップ入力の画面を表示しているか。false を入れるとステップ入力のときだけピアノロールに戻す</summary>
    public bool IsStepView
    {
        get => _view == SequencerViewKind.Steps;
        set => SetView(SequencerViewKind.Steps, value);
    }

    /// <summary>ピアノロールを表示しているか。false を入れるとステップ入力に切り替える（ピアノロール表示中のときだけ）</summary>
    public bool IsPianoRollView
    {
        get => _view == SequencerViewKind.PianoRoll;
        set
        {
            if (value)
            {
                View = SequencerViewKind.PianoRoll;
            }
            else if (_view == SequencerViewKind.PianoRoll)
            {
                View = SequencerViewKind.Steps;
            }
        }
    }

    /// <summary>ミキサーを表示しているか。false を入れるとミキサーのときだけピアノロールに戻す</summary>
    public bool IsMixerView
    {
        get => _view == SequencerViewKind.Mixer;
        set => SetView(SequencerViewKind.Mixer, value);
    }

    /// <summary>アレンジ画面を表示しているか。false を入れるとアレンジのときだけピアノロールに戻す</summary>
    public bool IsArrangeView
    {
        get => _view == SequencerViewKind.Arrange;
        set => SetView(SequencerViewKind.Arrange, value);
    }

    /// <summary>今の表示で全画面にできるか（ピアノロールとチャンネルラックだけ。ミキサーとアレンジは対象外）</summary>
    public bool CanUseFullScreen => _view is SequencerViewKind.PianoRoll or SequencerViewKind.Steps;

    /// <summary>
    /// アレンジ画面の帯をダブルクリックした：そのトラックを選んでピアノロールを開き、帯の始まりが左端に来るようにする。
    /// トラックの番号が範囲外なら何もせず false。
    /// </summary>
    /// <param name="trackIndex">トラックの番号（0 始まり）</param>
    /// <param name="tick">左端に出す位置（帯の始まり）</param>
    public bool OpenInPianoRoll(int trackIndex, long tick)
    {
        if (trackIndex < 0 || trackIndex >= Document.Project.Tracks.Count)
        {
            return false;
        }

        Document.SelectedTrackIndex = trackIndex;
        View = SequencerViewKind.PianoRoll;
        PianoRoll.ScrollTick = Math.Max(0, tick);
        return true;
    }

    /// <summary>ミキサーのメーターを更新する（画面のタイマーから呼ぶ。ミキサー表示中でなければ何もしない）。</summary>
    public void UpdateMixerMeters()
    {
        if (IsMixerView)
        {
            Mixer.UpdateMeters(Player.TakeMeters());
        }
    }

    /// <summary>WAV ファイルを選んでステップ入力の行を追加する</summary>
    public RelayCommand AddSoundFileRowsCommand { get; }
    /// <summary>コードトラックと自動伴奏</summary>
    public AccompanimentViewModel Accompaniment { get; }

    /// <summary>テンポと時間の換算</summary>
    public TransportClock Clock { get; }

    /// <summary>再生エンジン（IAudioOutput に登録済み）</summary>
    public SequencePlayer Player { get; }

    /// <summary>録音</summary>
    public MidiRecorder Recorder { get; } = new();

    /// <summary>トラック一覧</summary>
    public ObservableCollection<TrackViewModel> Tracks { get; } = new();

    /// <summary>選択中のトラック</summary>
    public TrackViewModel? SelectedTrack
    {
        get => _selectedTrack;
        set
        {
            if (value is not null && SetProperty(ref _selectedTrack, value))
            {
                Document.SelectedTrackIndex = Tracks.IndexOf(value);
            }
        }
    }

    /// <summary>選べるグリッド</summary>
    public IReadOnlyList<GridValue> Grids => Quantizer.Grids;

    /// <summary>選択中のグリッド</summary>
    public GridValue SelectedGrid
    {
        get => _selectedGrid;
        set
        {
            if (value is not null && SetProperty(ref _selectedGrid, value))
            {
                PianoRoll.GridTicks = value.Ticks;
                _settings.GridIndex = Quantizer.Grids.ToList().IndexOf(value);
                PianoRoll.Invalidate();
            }
        }
    }

    /// <summary>選べる拍子の分母</summary>
    public IReadOnlyList<int> Denominators { get; } = new[] { 2, 4, 8, 16 };

    /// <summary>MP3 への変換（Windows では画面側が Media Foundation の実装を入れる）</summary>
    public IMp3Encoder Mp3Encoder { get; set; } = new UnsupportedMp3Encoder();

    /// <summary>
    /// 書き出しダイアログを開く処理（画面側が入れる）。OK なら true。null ならダイアログを出さず書き出さない。
    /// </summary>
    public Func<ExportDialogViewModel, bool>? ExportDialogHandler { get; set; }

    /// <summary>
    /// 「ファイルの探し直し」画面（D-12）を開く処理（画面側が入れる）。反映なら true。null なら画面を出さない。
    /// </summary>
    public Func<ClipRelinkViewModel, bool>? RelinkDialogHandler { get; set; }

    /// <summary>ディザの乱数の種（テスト用。null なら毎回変わる）</summary>
    internal int? DitherSeed { get; set; }

    /// <summary>テンポ（20～300）</summary>
    public double Tempo
    {
        get => Document.Project.Tempo;
        set
        {
            double tempo = SequencerProject.ClampTempo(Math.Round(value, 2));
            double before = Document.Project.Tempo;
            if (Math.Abs(tempo - before) > 1e-9)
            {
                Document.Project.Tempo = tempo;
                RecordSetting("テンポの変更", before, tempo, v => Document.Project.Tempo = v, nameof(Tempo));
                WarnUnsyncedClips();
            }

            // 範囲外の値を入力された場合も、丸めた値を表示し直す
            OnPropertyChanged();
        }
    }

    /// <summary>拍子の分子（1～32）</summary>
    public int Numerator
    {
        get => Document.Project.Numerator;
        set
        {
            int n = Math.Clamp(value, 1, 32);
            int before = Document.Project.Numerator;
            if (n != before)
            {
                Document.Project.Numerator = n;
                RecordSetting("拍子の変更", before, n, v => Document.Project.Numerator = v, nameof(Numerator));
            }

            OnPropertyChanged();
        }
    }

    /// <summary>拍子の分母</summary>
    public int Denominator
    {
        get => Document.Project.Denominator;
        set
        {
            int before = Document.Project.Denominator;
            if (SequencerProject.IsValidDenominator(value) && value != before)
            {
                Document.Project.Denominator = value;
                RecordSetting("拍子の変更", before, value, v => Document.Project.Denominator = v, nameof(Denominator));
            }

            OnPropertyChanged();
        }
    }

    /// <summary>メトロノーム</summary>
    public bool MetronomeEnabled
    {
        get => Player.MetronomeEnabled;
        set
        {
            Player.MetronomeEnabled = value;
            _settings.Metronome = value;
            OnPropertyChanged();
        }
    }

    /// <summary>録音前のカウントイン</summary>
    public bool CountInEnabled
    {
        get => _settings.CountIn;
        set
        {
            _settings.CountIn = value;
            OnPropertyChanged();
        }
    }

    /// <summary>ループ</summary>
    public bool LoopEnabled
    {
        get => Document.Project.Loop.Enabled;
        set
        {
            bool before = Document.Project.Loop.Enabled;
            if (value != before)
            {
                Document.Project.Loop.Enabled = value;
                RecordSetting(value ? "ループをオン" : "ループをオフ", before, value, v => Document.Project.Loop.Enabled = v);
            }

            OnPropertyChanged();
        }
    }

    /// <summary>現在のツール</summary>
    public EditTool Tool
    {
        get => PianoRoll.Tool;
        set
        {
            PianoRoll.Tool = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSelectTool));
            OnPropertyChanged(nameof(IsPencilTool));
            OnPropertyChanged(nameof(IsEraserTool));
            OnPropertyChanged(nameof(IsChordTool));
        }
    }

    /// <summary>コードツールか</summary>
    public bool IsChordTool
    {
        get => Tool == EditTool.Chord;
        set => SetToolIf(value, EditTool.Chord);
    }

    /// <summary>コードツールで置くコード名（例 Am7、C/E）</summary>
    public string ChordText
    {
        get => _chordText;
        set
        {
            _chordText = value ?? string.Empty;
            PianoRoll.Chord = ChordSymbol.TryParse(_chordText, out ChordSymbol? chord) ? chord : null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ChordError));
            PianoRoll.Invalidate();
        }
    }

    /// <summary>コード名が読めないときのメッセージ（読めれば null）</summary>
    public string? ChordError => PianoRoll.Chord is null ? "コード名を読めません" : null;

    /// <summary>選べる転回形</summary>
    public IReadOnlyList<KeyValuePair<int, string>> Inversions => ChordVoicing.Inversions;

    /// <summary>コードの転回形（0～2）</summary>
    public int Inversion
    {
        get => PianoRoll.Inversion;
        set
        {
            PianoRoll.Inversion = Math.Clamp(value, 0, 2);
            OnPropertyChanged();
        }
    }

    /// <summary>コード進行（例 C | Am | F G7）</summary>
    public string ProgressionText
    {
        get => _progressionText;
        set
        {
            string text = value ?? string.Empty;
            if (!_fillingPreset && _selectedProgressionPreset is not null && text != _progressionText)
            {
                // 手で書き換えたら定番の進行の選択を外す（キーを変えても入れ直さない。同じ進行を選び直せるようにする）
                _selectedProgressionPreset = null;
                OnPropertyChanged(nameof(SelectedProgressionPreset));
            }

            _progressionText = text;
            OnPropertyChanged();
        }
    }

    /// <summary>選べる定番のコード進行</summary>
    public IReadOnlyList<ProgressionPreset> ProgressionPresets => MusicSoftware.Sequencer.Harmony.ProgressionPresets.All;

    /// <summary>
    /// 選んだ定番のコード進行。選ぶと今のキーに移調して <see cref="ProgressionText"/> に入れる。
    /// 選んだまま（文字を書き換えずに）キーやスケールを変えると、新しいキーで入れ直す。
    /// </summary>
    public ProgressionPreset? SelectedProgressionPreset
    {
        get => _selectedProgressionPreset;
        set
        {
            if (SetProperty(ref _selectedProgressionPreset, value))
            {
                FillProgressionPreset();
            }
        }
    }

    /// <summary>コード進行が読めなかったときのメッセージ</summary>
    public string? ProgressionError
    {
        get => _progressionError;
        private set => SetProperty(ref _progressionError, value);
    }

    /// <summary>ノート番号での入力（例 60 62 64、和音は 60+64+67、- は休み）</summary>
    public string NoteNumberText
    {
        get => _noteNumberText;
        set
        {
            _noteNumberText = value ?? string.Empty;
            OnPropertyChanged();
        }
    }

    /// <summary>ノート番号が読めなかったときのメッセージ</summary>
    public string? NoteNumberError
    {
        get => _noteNumberError;
        private set => SetProperty(ref _noteNumberError, value);
    }

    /// <summary>ノート番号で入力する</summary>
    public RelayCommand InputNoteNumbersCommand { get; }

    /// <summary>ピアノロールの鍵盤と選んだ音にノート番号を表示するか（設定に保存する）</summary>
    public bool ShowNoteNumbers
    {
        get => _settings.ShowNoteNumbers;
        set
        {
            if (_settings.ShowNoteNumbers != value)
            {
                _settings.ShowNoteNumbers = value;
                OnPropertyChanged();
                PianoRoll.Invalidate();
            }
        }
    }

    /// <summary>ピアノロールに他のトラックを薄く重ねる範囲の選択肢</summary>
    public IReadOnlyList<KeyValuePair<GhostTrackMode, string>> GhostTrackChoices => ViewModels.GhostTracks.Choices;

    /// <summary>ピアノロールに他のトラックを薄く重ねる範囲（設定に保存する。既定は「ドラム以外」）</summary>
    public GhostTrackMode GhostTrackMode
    {
        get => ViewModels.GhostTracks.Parse(_settings.GhostTracks);
        set
        {
            if (GhostTrackMode != value)
            {
                _settings.GhostTracks = value.ToString();
                OnPropertyChanged();
                PianoRoll.Invalidate();
            }
        }
    }

    /// <summary>ピアノロールの下にチャンネルラックを並べて表示するか（設定に保存する）</summary>
    public bool ShowRackBelowRoll
    {
        get => _settings.ShowRackBelowRoll;
        set
        {
            if (_settings.ShowRackBelowRoll != value)
            {
                _settings.ShowRackBelowRoll = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// トラック一覧を縮小表示にするか（設定に保存する）。縮小表示では音量・パンの行を隠して1トラック1行にし、
    /// トラックが多いとき（上限 <see cref="SequencerProject.MaxTracks"/>）でも一覧を見渡しやすくする。
    /// </summary>
    public bool CompactTrackList
    {
        get => _settings.CompactTrackList;
        set
        {
            if (_settings.CompactTrackList != value)
            {
                _settings.CompactTrackList = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowTrackDetails));
            }
        }
    }

    /// <summary>トラック一覧に音量・パンの行を出すか（<see cref="CompactTrackList"/> の逆。画面の表示切り替え用）</summary>
    public bool ShowTrackDetails => !CompactTrackList;

    /// <summary>ピアノロールの下のチャンネルラックの高さ（60～2000 に丸めて設定に保存する。仕切りを動かしたときに画面から入れる）</summary>
    public double RackHeight
    {
        get => _settings.RackHeight;
        set
        {
            double height = double.IsFinite(value) ? Math.Clamp(Math.Round(value), MinRackHeight, MaxRackHeight) : _settings.RackHeight;
            if (Math.Abs(_settings.RackHeight - height) > 1e-9)
            {
                _settings.RackHeight = height;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// チャンネルラックのスイング（0～100%）。ステップ入力の行の裏の 16 分音符を遅らせる。元に戻せる。
    /// </summary>
    public int Swing
    {
        get => Document.Project.Swing;
        set
        {
            int swing = StepSwing.Clamp(value);
            int before = Document.Project.Swing;
            if (swing != before)
            {
                Document.Project.Swing = swing;
                RecordSetting("スイングの変更", before, swing, v => Document.Project.Swing = v, nameof(Swing));
            }

            OnPropertyChanged();
        }
    }

    /// <summary>
    /// ノート番号の並び（<see cref="NoteNumberText"/>）を、選択中のトラックの再生位置（グリッドに合わせて切り捨て）から
    /// 1グリッドずつ順に置き、置いた分だけ再生位置を進める。まとめて1回で元に戻せる。
    /// 置ける音の制限（スケール・コード）はかけない。
    /// </summary>
    /// <returns>置いたら true。トラックがない・読めない番号があるときは false（何も置かない）</returns>
    public bool InputNoteNumbers()
    {
        if (NoteTrackOrReport() is not { } track)
        {
            return false;
        }

        NoteNumberParseResult result = NoteNumberInput.Parse(NoteNumberText);
        if (!result.IsValid)
        {
            NoteNumberError = result.Error;
            _context.Status.Report(result.Error!);
            return false;
        }

        NoteNumberError = null;
        int grid = PianoRoll.GridTicks;
        long start = Quantizer.Floor(Math.Max(0, PositionTick), grid);
        IReadOnlyList<NoteEvent> notes = NoteNumberInput.CreateNotes(result.Steps, start, grid, 100);
        Document.History.Execute(new AddNotesCommand(track, notes, "ノート番号の入力"));
        Seek(start + (result.Steps.Count * (long)grid));
        _context.Status.Report($"{notes.Count} 個の音を入力しました。");
        return true;
    }

    /// <summary>選べるキーの主音（0=C～11=B）</summary>
    public IReadOnlyList<KeyValuePair<int, string>> KeyRoots { get; } = new[]
    {
        "C", "C#/D♭", "D", "D#/E♭", "E", "F", "F#/G♭", "G", "G#/A♭", "A", "A#/B♭", "B",
    }.Select((name, i) => new KeyValuePair<int, string>(i, name)).ToArray();

    /// <summary>キーの主音（0=C～11=B）</summary>
    public int KeyRoot
    {
        get => Document.Project.KeyRoot;
        set => UpdatePlacement("キーの変更", Document.Project.KeyRoot, Scales.Mod12(value), v => Document.Project.KeyRoot = v);
    }

    /// <summary>選べるスケール</summary>
    public IReadOnlyList<ScaleType> ScaleTypes => Scales.All;

    /// <summary>キーのスケール</summary>
    public ScaleType SelectedScale
    {
        get => Scales.Find(Document.Project.ScaleName) ?? Scales.Major;
        set => UpdatePlacement("スケールの変更", Document.Project.ScaleName, value?.Name ?? Document.Project.ScaleName, v => Document.Project.ScaleName = v);
    }

    /// <summary>選べる置ける音の制限</summary>
    public IReadOnlyList<KeyValuePair<PlacementLimit, string>> PlacementLimits => PlacementRule.Choices;

    /// <summary>手で置ける音の制限</summary>
    public PlacementLimit PlacementLimit
    {
        get => Document.Project.PlacementLimit;
        set => UpdatePlacement("置ける音の制限の変更", Document.Project.PlacementLimit, value, v => Document.Project.PlacementLimit = v);
    }

    /// <summary>キー・コード・制限から、その音を手で置けるか。</summary>
    public bool IsNoteAllowed(int note) =>
        PlacementRule.IsAllowed(note, Document.Project.PlacementLimit, Document.Project.KeyRoot, SelectedScale, PianoRoll.Chord);

    /// <summary>コード進行を入力する</summary>
    public RelayCommand InputProgressionCommand { get; }

    /// <summary>トラックの VST3 楽器の画面を開く（引数は <see cref="TrackViewModel"/>）</summary>
    public RelayCommand OpenInstrumentEditorCommand { get; }

    /// <summary>選択ツールか（ラジオボタン用）</summary>
    public bool IsSelectTool
    {
        get => Tool == EditTool.Select;
        set => SetToolIf(value, EditTool.Select);
    }

    /// <summary>鉛筆ツールか</summary>
    public bool IsPencilTool
    {
        get => Tool == EditTool.Pencil;
        set => SetToolIf(value, EditTool.Pencil);
    }

    /// <summary>消しゴムツールか</summary>
    public bool IsEraserTool
    {
        get => Tool == EditTool.Eraser;
        set => SetToolIf(value, EditTool.Eraser);
    }

    /// <summary>再生位置（ティック）</summary>
    public long PositionTick
    {
        get => _positionTick;
        private set
        {
            if (SetProperty(ref _positionTick, value))
            {
                OnPropertyChanged(nameof(PositionText));
            }
        }
    }

    /// <summary>再生位置の表示（小節:拍:ティック）</summary>
    public string PositionText => Clock.FormatPosition(_positionTick);

    /// <summary>再生中か</summary>
    public bool IsPlaying
    {
        get => _isPlaying;
        private set => SetProperty(ref _isPlaying, value);
    }

    /// <summary>録音中か</summary>
    public bool IsRecording
    {
        get => _isRecording;
        private set => SetProperty(ref _isRecording, value);
    }

    /// <summary>書き出し中か</summary>
    public bool IsExporting
    {
        get => _isExporting;
        private set
        {
            // 書き出しの開始（false→true）と終了（true→false）でだけ呼ばれる
            _isExporting = value;
            OnPropertyChanged();
            ExportAudioCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>書き出しの進捗（0～1）</summary>
    public double ExportProgress
    {
        get => _exportProgress;
        private set => SetProperty(ref _exportProgress, value);
    }

    /// <summary>PC キーボードで弾くときのオクターブ（A キーの C の高さ。4 なら C4）</summary>
    public int KeyboardOctave
    {
        get => _keyboardOctave;
        set => SetProperty(ref _keyboardOctave, Math.Clamp(value, 0, 8));
    }

    /// <summary>画面の題名（ファイル名、変更があれば *）</summary>
    public string Title => DocumentName + (Document.IsDirty ? " *" : string.Empty);

    // 曲の名前（保存していなければ「無題」）
    private string DocumentName => Document.FilePath is null ? "無題" : Path.GetFileNameWithoutExtension(Document.FilePath);

    /// <summary>元に戻す操作の説明</summary>
    public string UndoText => Document.History.UndoName is { } n ? $"元に戻す：{n}" : "元に戻す";

    /// <summary>やり直す操作の説明</summary>
    public string RedoText => Document.History.RedoName is { } n ? $"やり直し：{n}" : "やり直し";

    /// <summary>新規</summary>
    public RelayCommand NewCommand { get; }

    /// <summary>開く</summary>
    public RelayCommand OpenCommand { get; }

    /// <summary>保存</summary>
    public RelayCommand SaveCommand { get; }

    /// <summary>名前を付けて保存</summary>
    public RelayCommand SaveAsCommand { get; }

    /// <summary>素材をまとめて保存（Issue #109）</summary>
    public RelayCommand CollectAndSaveCommand { get; }

    /// <summary>ファイルの探し直し（Issue #109）</summary>
    public RelayCommand RelinkFilesCommand { get; }

    /// <summary>MIDI 読み込み</summary>
    public RelayCommand ImportMidiCommand { get; }

    /// <summary>MIDI 書き出し</summary>
    public RelayCommand ExportMidiCommand { get; }

    /// <summary>音声ファイルへの書き出し（ダイアログを開く）</summary>
    public RelayCommand ExportAudioCommand { get; }

    /// <summary>書き出しの中止</summary>
    public RelayCommand CancelExportCommand { get; }

    /// <summary>元に戻す</summary>
    public RelayCommand UndoCommand { get; }

    /// <summary>やり直し</summary>
    public RelayCommand RedoCommand { get; }

    /// <summary>切り取り</summary>
    public RelayCommand CutCommand { get; }

    /// <summary>選んだ音をすぐ後ろへ複製（Ctrl+D、Issue #167）</summary>
    public RelayCommand DuplicateCommand { get; }

    /// <summary>コピー</summary>
    public RelayCommand CopyCommand { get; }

    /// <summary>貼り付け（再生位置へ）</summary>
    public RelayCommand PasteCommand { get; }

    /// <summary>削除</summary>
    public RelayCommand DeleteCommand { get; }

    /// <summary>すべて選択</summary>
    public RelayCommand SelectAllCommand { get; }

    /// <summary>クオンタイズ</summary>
    public RelayCommand QuantizeCommand { get; }

    /// <summary>打ち込み欄の全画面表示を切り替える（F11。ミキサー表示中は全画面にできない）</summary>
    public RelayCommand ToggleFullScreenCommand { get; }

    /// <summary>全画面表示を終える</summary>
    public RelayCommand ExitFullScreenCommand { get; }

    /// <summary><see cref="IsFullScreen"/> が変わった（モードの窓口からシェルへ伝える）</summary>
    public event EventHandler? FullScreenChanged;

    /// <summary>
    /// 打ち込み欄（ピアノロール・楽譜・ステップ入力）を全画面表示しているか。
    /// 全画面中は操作の帯・トラック一覧を隠し、細い帯だけを出す。状態は保存しない。
    /// </summary>
    public bool IsFullScreen
    {
        get => _isFullScreen;
        private set
        {
            if (SetProperty(ref _isFullScreen, value))
            {
                ToggleFullScreenCommand.RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(IsAssistPanelVisible));
                FullScreenChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>入力補助パネル（コード・キー・番号で入力・コードトラック・自動伴奏）の開閉を切り替える</summary>
    public RelayCommand ToggleAssistPanelCommand { get; }

    /// <summary>
    /// 入力補助パネルを開いているか（利用者の開閉ボタンの状態）。初期は閉じる（打ち込み欄を広く取るため）。状態は保存しない。
    /// </summary>
    public bool IsAssistPanelOpen
    {
        get => _isAssistPanelOpen;
        set
        {
            if (SetProperty(ref _isAssistPanelOpen, value))
            {
                OnPropertyChanged(nameof(IsAssistPanelVisible));
                OnPropertyChanged(nameof(AssistPanelArrow));
            }
        }
    }

    /// <summary>入力補助パネルを実際に表示するか。開いていて、かつ全画面表示でないときだけ表示する</summary>
    public bool IsAssistPanelVisible => IsAssistPanelOpen && !IsFullScreen;

    /// <summary>入力補助パネルの開閉ボタン（右端の縦のつまみ）の矢印。閉じているときは開く向き（◀）、開いているときは閉じる向き（▶）</summary>
    public string AssistPanelArrow => IsAssistPanelOpen ? "▶" : "◀";

    /// <summary>全画面表示を切り替える。</summary>
    /// <returns>切り替えたら true。ミキサー表示中で全画面にできないときは false</returns>
    public bool ToggleFullScreen()
    {
        if (IsFullScreen)
        {
            IsFullScreen = false;
            return true;
        }

        if (!CanUseFullScreen)
        {
            return false;
        }

        IsFullScreen = true;
        return true;
    }

    /// <summary>全画面表示を終える（全画面でなければ何もしない）。</summary>
    public void ExitFullScreen() => IsFullScreen = false;

    /// <summary>再生／一時停止</summary>
    public RelayCommand PlayCommand { get; }

    /// <summary>停止</summary>
    public RelayCommand StopCommand { get; }

    /// <summary>先頭へ</summary>
    public RelayCommand RewindCommand { get; }

    /// <summary>録音</summary>
    public RelayCommand RecordCommand { get; }

    /// <summary>トラックの追加</summary>
    public RelayCommand AddTrackCommand { get; }

    /// <summary>選択中のトラックの削除</summary>
    public RelayCommand RemoveTrackCommand { get; }

    // ───── ファイル ─────

    /// <summary>新しいプロジェクトにする。</summary>
    public bool New()
    {
        if (!ConfirmSaveChanges())
        {
            return false;
        }

        Document.Load(SequencerProject.CreateDefault(), null);
        return true;
    }

    /// <summary>プロジェクトを開く。</summary>
    public bool Open()
    {
        if (!ConfirmSaveChanges())
        {
            return false;
        }

        string? path = _context.Dialogs.OpenFiles("プロジェクトを開く", ProjectFilter, false).FirstOrDefault();
        return path is not null && LoadProjectFile(path);
    }

    /// <summary>
    /// 指定した曲ファイルを開く（ダブルクリック・起動引数・ドラッグ＆ドロップ・「最近使ったファイル」）。
    /// 保存していない変更があれば確認し、取り消したら false。
    /// </summary>
    public bool OpenFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return ConfirmSaveChanges() && LoadProjectFile(path);
    }

    /// <summary>
    /// ドロップされたファイルを受け取る。曲ファイル（.msproj）があれば最初の1つを開き、
    /// なければ音声ファイル（フォルダは中の音声ファイル）を音声トラックとして追加する。どちらもなければステータスバーで知らせる。
    /// </summary>
    /// <returns>開いた・追加したら true</returns>
    public bool DropFiles(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Core.FileOpen.DroppedFileSet set = Core.FileOpen.DroppedFiles.Split(paths);
        if (set.Projects.Count > 0)
        {
            return OpenFile(set.Projects[0]);
        }

        if (set.Audio.Count > 0)
        {
            return AddAudioTrackFiles(set.Audio) > 0;
        }

        _context.Status.ReportWarning(Core.FileOpen.DroppedFileSet.UnsupportedMessage(set));
        return false;
    }

    /// <summary>開いたり保存したりしたプロジェクトファイル（「最近使ったファイル」に記録する）</summary>
    public event EventHandler<string>? FileUsed;

    private bool LoadProjectFile(string path)
    {
        ClipLocateResult? located = null;
        bool opened = TryFile("プロジェクトを開けませんでした。", path, () =>
        {
            // 別の PC・Mac から持ってきた曲でも音声ファイルを見つけられるよう、読み込んだ直後に探す（Issue #109）
            SequencerProject project = ProjectSerializer.Load(path);
            located = ClipFileLocator.LocateAll(project, path);
            Document.Load(project, path);
            _context.Status.Report($"開きました：{Path.GetFileName(path)}");
        });
        if (opened)
        {
            FileUsed?.Invoke(this, path);
            if (located!.Missing.Count > 0)
            {
                ShowRelinkDialog(located.Missing);
            }
        }

        return opened;
    }

    /// <summary>
    /// 素材をまとめて保存する（Issue #109）。音声クリップのファイルを曲ファイルの隣の「曲名_素材」フォルダへコピーしてから保存する。
    /// 未保存なら先に保存先を選ばせる。コピーできなかったファイルは知らせ、そのクリップは元の場所のまま保存する。
    /// </summary>
    /// <returns>保存できたら true</returns>
    public bool CollectAndSave()
    {
        string? path = Document.FilePath ?? _context.Dialogs.SaveFile("素材をまとめて保存", ProjectFilter, DefaultFileName(ProjectSerializer.Extension));
        if (path is null)
        {
            return false;
        }

        ClipCollectResult result = ClipAssetCollector.Collect(Document.Project, path);
        if (result.Copied > 0)
        {
            Document.MarkSettingsChanged();
        }

        if (!SaveTo(path))
        {
            return false;
        }

        _context.Status.Report($"素材をまとめて保存しました：{result.Copied} 個のファイルを「{Path.GetFileName(result.Folder)}」へコピー");
        if (result.Failed.Count > 0)
        {
            _context.Dialogs.ShowError(DialogTitle, "次のファイルはコピーできませんでした（見つからない・読めない）。曲ファイルには元の場所のまま保存しました。\n" + string.Join("\n", result.Failed));
        }

        return true;
    }

    /// <summary>
    /// ファイルの探し直し（Issue #109）。見つからない音声ファイルを探し直し、それでもないものは「ファイルの探し直し」画面を出す。
    /// </summary>
    /// <returns>場所を直したクリップがあれば true</returns>
    public bool RelinkFiles()
    {
        ClipLocateResult located = ClipFileLocator.LocateAll(Document.Project, Document.FilePath);
        if (located.Relocated > 0)
        {
            RefreshClipDurations();
            Document.MarkSettingsChanged();
        }

        if (located.Missing.Count == 0)
        {
            _context.Status.Report(located.Relocated > 0 ? $"{located.Relocated} 個の音声クリップの場所を直しました。" : "見つからない音声ファイルはありません。");
            return located.Relocated > 0;
        }

        return ShowRelinkDialog(located.Missing) || located.Relocated > 0;
    }

    private bool ShowRelinkDialog(IReadOnlyList<string> missing)
    {
        if (RelinkDialogHandler is null)
        {
            return false;
        }

        var dialog = new ClipRelinkViewModel(
            Document.Project,
            missing,
            item => _context.Dialogs.OpenFiles($"「{item.FileName}」の場所を指定", AudioClips.Decoder.DialogFilter, false).FirstOrDefault());
        if (!RelinkDialogHandler(dialog))
        {
            return false;
        }

        int changed = dialog.Apply();
        if (changed == 0)
        {
            return false;
        }

        RefreshClipDurations();
        Document.MarkSettingsChanged();
        _context.Status.Report($"{changed} 個の音声クリップの場所を直しました。");
        return true;
    }

    /// <summary>
    /// サンプル曲（<see cref="SampleSong"/>）を「無題」として開く（ようこそ画面から）。
    /// 保存していない変更があれば確認し、取り消したら false。
    /// </summary>
    public bool OpenSampleSong()
    {
        if (!ConfirmSaveChanges())
        {
            return false;
        }

        Document.Load(SampleSong.Create(), null);
        _context.Status.Report($"開きました：{SampleSong.Name}");
        return true;
    }

    /// <summary>
    /// 自動保存用に今の曲を書き出す（本来のファイルは上書きしない）。止まっている間はプラグインの状態も写してから書き出す
    /// （再生中にプラグインへ触らないため。再生中は前に写した状態のまま）。
    /// </summary>
    public AutoSaveSnapshot CaptureAutoSave()
    {
        if (!Player.IsPlaying)
        {
            CapturePluginStates();
        }

        return new AutoSaveSnapshot(ProjectSerializer.Serialize(Document.Project), ProjectSerializer.Extension, Document.FilePath);
    }

    /// <summary>
    /// 自動保存のコピーから曲を開く（起動時の復元）。元のファイル名のまま、保存していない状態にする。
    /// 中身が壊れていれば例外を投げる（呼び出し側がコピーを残す）。
    /// </summary>
    /// <param name="content">自動保存した曲（.msproj と同じ形式）</param>
    /// <param name="originalPath">元のファイルの場所（無題なら null）</param>
    /// <returns>開けたら true</returns>
    public bool RestoreAutoSave(string content, string? originalPath)
    {
        SequencerProject project = ProjectSerializer.Deserialize(content);
        Document.Load(project, originalPath);
        Document.MarkSettingsChanged();
        _context.Status.Report($"前回の作業を復元しました：{(originalPath is null ? "無題" : Path.GetFileName(originalPath))}（まだ保存していません）");
        return true;
    }

    /// <summary>上書き保存する（未保存なら名前を付けて保存）。</summary>
    public bool Save() => Document.FilePath is { } path ? SaveTo(path) : SaveAs();

    /// <summary>名前を付けて保存する。</summary>
    public bool SaveAs()
    {
        string? path = _context.Dialogs.SaveFile("名前を付けて保存", ProjectFilter, DefaultFileName(ProjectSerializer.Extension));
        return path is not null && SaveTo(path);
    }

    /// <summary>MIDI ファイルを読み込む（今のプロジェクトと入れ替える）。</summary>
    public bool ImportMidi()
    {
        if (!ConfirmSaveChanges())
        {
            return false;
        }

        string? path = _context.Dialogs.OpenFiles("MIDI ファイルを読み込む", MidiFilter, false).FirstOrDefault();
        if (path is null)
        {
            return false;
        }

        return TryFile("MIDI ファイルを読み込めませんでした。", path, () =>
        {
            MidiImportResult result;
            using (FileStream stream = File.OpenRead(path))
            {
                result = MidiFileConverter.Import(stream);
            }

            Document.Load(result.Project, null);
            (string message, bool warning) = MidiImportMessage(result, Path.GetFileName(path));
            if (warning)
            {
                _context.Status.ReportWarning(message);
            }
            else
            {
                _context.Status.Report(message);
            }

            // ペダル・ピッチベンドなどを読み込んだら、オートメーションの欄を開いて見えるようにする（Issue #165）
            if (result.Project.Tracks.Any(t => t.Automation.Count > 0))
            {
                Automation.IsPanelVisible = true;
            }
        });
    }

    /// <summary>
    /// MIDI 読み込みのお知らせの文。テンポ・拍子の変化点を直したとき（Issue #164）は件数と位置（最初の 3 件）を足し、注意として出す。
    /// </summary>
    internal static (string Message, bool IsWarning) MidiImportMessage(MidiImportResult result, string fileName)
    {
        string skipped = result.SkippedTracks > 0 ? $"（上限{SequencerProject.MaxTracks}を超えた {result.SkippedTracks} トラックは読み込んでいません）" : string.Empty;
        string dropped = result.DroppedKinds.Count > 0 ? $"（読み込まなかった情報：{string.Join("、", result.DroppedKinds)}）" : string.Empty;
        string message = $"MIDI を読み込みました：{fileName}{skipped}{dropped}";
        IReadOnlyList<string> adjusted = result.AdjustedTimeChanges;
        if (adjusted.Count == 0)
        {
            return (message, false);
        }

        string more = adjusted.Count > 3 ? $" ほか {adjusted.Count - 3} 件" : string.Empty;
        return ($"{message}。テンポ・拍子の変化を {adjusted.Count} か所直しました：{string.Join("、", adjusted.Take(3))}{more}", true);
    }

    /// <summary>MIDI ファイルに書き出す。</summary>
    public bool ExportMidi()
    {
        string? path = _context.Dialogs.SaveFile("MIDI ファイルに書き出す", MidiFilter, DefaultFileName(".mid"));
        if (path is null)
        {
            return false;
        }

        return TryFile("MIDI ファイルに書き出せませんでした。", path, () =>
        {
            using (FileStream stream = File.Create(path))
            {
                MidiFileConverter.Export(Document.Project, stream);
            }

            int shared = MidiFileConverter.SharedChannelTrackCount(Document.Project);
            string note = shared > 0
                ? $"（MIDI のチャンネルは 16 までのため、{shared} トラックはほかのトラックとチャンネルを共有しています。他のソフトでは音色が混ざることがあります）"
                : string.Empty;
            _context.Status.Report($"MIDI に書き出しました：{Path.GetFileName(path)}{note}");
        });
    }

    /// <summary>
    /// 書き出しダイアログを開き、音声ファイルへ書き出す（裏で実行、中止できる）。
    /// ミックス全体なら終わったあと結果を示してプレイヤーで開くか尋ねる。ステムならフォルダを選ぶ。
    /// </summary>
    /// <returns>書き出せたら true</returns>
    public async Task<bool> ExportAudioAsync()
    {
        if (IsExporting || ExportDialogHandler is null)
        {
            return false;
        }

        var dialog = new ExportDialogViewModel(
            _settings,
            Mp3Encoder.IsAvailable,
            AudioExporter.StemTracks(Document.Project).Count,
            // 曲名の初期値は曲のファイル名（まだ保存していない曲は空にして「無題」を書き込まない）
            ExportSongInfo.From(Document.Project, Document.FilePath is null ? string.Empty : Path.GetFileNameWithoutExtension(Document.FilePath)));
        if (!ExportDialogHandler(dialog) || !dialog.CanExport)
        {
            return false;
        }

        dialog.SaveTo(_settings);
        MasteringPreview.ReloadSettings();
        ExportOptions options = dialog.ToOptions();
        string? target = options.Scope == ExportScope.Mix
            ? _context.Dialogs.SaveFile("音声ファイルに書き出す", ExportOptions.FilterOf(options.Format), DefaultFileName(ExportOptions.ExtensionOf(options.Format)))
            : _context.Dialogs.PickFolder("ステムを書き出すフォルダ");
        if (target is null || !ConfirmExportSpace(options, target))
        {
            return false;
        }

        StopTransport();
        CapturePluginStates();
        SequencerProject copy = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(Document.Project));
        string baseName = DefaultFileName(string.Empty);
        var exporter = new AudioExporter(_instruments, Mp3Encoder) { DitherSeed = DitherSeed, Clips = AudioClips, Stretch = ClipStretches };
        using var cts = new CancellationTokenSource();
        _exportCancel = cts;
        ExportProgress = 0;
        IsExporting = true;
        // ステータスバー・タスクバーにも出す（ほかのモードで作業しながら待てる、Issue #181）
        using IBackgroundTask task = _context.Tasks.Start("書き出し");
        var progress = new DispatcherProgress(_context, p =>
        {
            ExportProgress = p;
            task.Report(p);
        });
        try
        {
            if (options.Scope == ExportScope.Stems)
            {
                IReadOnlyList<string> files = await Task.Run(() => exporter.ExportStems(copy, target, baseName, options, progress, cts.Token)).ConfigureAwait(true);
                ExportProgress = 1;
                _context.Status.Report($"ステムを {files.Count} 個書き出しました：{target}");
                task.Complete();
                return true;
            }

            MixExportResult result = await Task.Run(() => exporter.ExportMix(copy, target, options, progress, cts.Token)).ConfigureAwait(true);
            ExportProgress = 1;
            LastExportReport = BuildReport(result, options.Tags is not null);
            _context.Status.Report($"書き出しました：{Path.GetFileName(target)}");
            task.Complete();
            if (_context.Dialogs.Confirm(DialogTitle, $"書き出しが終わりました。\n\n{LastExportReport}\n\nプレイヤーで開きますか？"))
            {
                _context.PlaylistSink.Enqueue(new[] { target }, true);
                _context.Navigator.SwitchTo(ModeIds.Player);
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            _context.Status.Report("書き出しを中止しました。");
            return false;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            _context.Logger.Warn($"書き出しに失敗：{target}", ex);
            _context.Dialogs.ShowError(DialogTitle, "書き出せませんでした。", ex);
            return false;
        }
        finally
        {
            _exportCancel = null;
            IsExporting = false;
        }
    }

    /// <summary>
    /// 書き出す前に空き容量を確かめる（Issue #183）。書き出すファイルの数と、中で使う一時ファイル 1 つ分を、
    /// いちばん大きくなる形（32bit float・ステレオ）で見積もる。足りないおそれがあれば尋ね、「いいえ」なら false。
    /// </summary>
    internal bool ConfirmExportSpace(ExportOptions options, string target)
    {
        double seconds = AudioExporter.CalculateFrames(Document.Project, options.Range, options.TailSeconds) / (double)AudioExporter.SampleRate;
        int files = options.Scope == ExportScope.Stems ? AudioExporter.StemTracks(Document.Project).Count : 1;
        long required = FreeSpaceCheck.PcmBytes(seconds * (files + 1), Math.Max(options.SampleRate, ExportOptions.InternalSampleRate), 2, 4);
        string folder = options.Scope == ExportScope.Stems ? target : Path.GetDirectoryName(Path.GetFullPath(target)) ?? target;
        return FreeSpaceCheck.ConfirmEnough(_context.FreeSpace, _context.Dialogs, DialogTitle, "書き出し", folder, required);
    }

    /// <summary>最後に書き出したミックスの解析と調整の内容（画面・確認に出す文）</summary>
    public string LastExportReport { get; private set; } = string.Empty;

    /// <summary>書き出しの結果を文にする。</summary>
    /// <param name="result">書き出しの結果</param>
    /// <param name="tagsRequested">曲の情報を書き込むよう頼んだか（書き込めなかったときに知らせる）</param>
    internal static string BuildReport(MixExportResult result, bool tagsRequested = false)
    {
        string before = Describe(result.Before);
        string tagNote = tagsRequested && !result.TagsWritten ? "\n曲名・作者名は書き込めませんでした（音は書き出せています）。" : string.Empty;
        if (result.Plan is null || result.After is null)
        {
            return $"音量：{before}{tagNote}";
        }

        MasteringPlan plan = result.Plan;
        return $"マスタリング補助：{before} → {Describe(result.After)}\n"
            + $"低域 {Signed(plan.LowShelfDb)}dB、高域 {Signed(plan.HighShelfDb)}dB、"
            + $"コンプ 最大 {result.CompReductionDb:0.0}dB、音量 {Signed(result.MakeupGainDb)}dB、"
            + $"リミッター 最大 {result.LimiterReductionDb:0.0}dB{tagNote}";
    }

    private static string Describe(AudioAnalysis analysis) =>
        analysis.IsSilent ? "無音" : $"{analysis.IntegratedLufs:0.0} LUFS（ピーク {analysis.PeakDb:0.0} dBFS）";

    private static string Signed(double value) => value.ToString("+0.0;-0.0;0.0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>書き出しを中止する。</summary>
    public void CancelExport() => _exportCancel?.Cancel();

    /// <summary>保存していない変更の名前（「無題」かファイル名）。変更がなければ null（終了時のまとめての確認に使う）。</summary>
    public string? UnsavedName => Document.IsDirty ? DocumentName : null;

    /// <summary>
    /// 続けてよいか（終了・新規・開くの前）。保存していない変更があれば「保存する／保存しない／キャンセル」を聞く。
    /// 「保存する」で保存できた、または「保存しない」なら true。キャンセル・保存を取りやめた・失敗したら false。
    /// </summary>
    public bool ConfirmSaveChanges()
    {
        if (!Document.IsDirty)
        {
            return true;
        }

        return _context.Dialogs.AskSave(DialogTitle, UnsavedChangesPrompt.SingleMessage(DocumentName)) switch
        {
            SaveChoice.Save => Save(),
            SaveChoice.DontSave => true,
            _ => false,
        };
    }

    // ───── 編集 ─────

    /// <summary>元に戻す。</summary>
    public bool Undo() => Document.History.Undo();

    /// <summary>やり直す。</summary>
    public bool Redo() => Document.History.Redo();

    /// <summary>トラックを追加して選択する（上限16）。</summary>
    public bool AddTrack()
    {
        SequencerProject project = Document.Project;
        if (project.Tracks.Count >= SequencerProject.MaxTracks)
        {
            _context.Status.Report($"トラックは {SequencerProject.MaxTracks} 個までです。");
            return false;
        }

        var track = new SequencerTrack { Name = $"トラック {project.Tracks.Count + 1}" };
        Document.History.Execute(new Editing.AddTrackCommand(project, track, project.Tracks.Count));
        Document.SelectedTrackIndex = project.Tracks.Count - 1;
        return true;
    }

    /// <summary>
    /// 音声ファイルを選び（複数可）、1ファイル1トラックの音声トラックとして追加する。
    /// クリップは再生位置のある小節の頭に置く。
    /// </summary>
    /// <returns>追加したトラックの数</returns>
    public int AddAudioTrackFromFiles()
    {
        IReadOnlyList<string> files = _context.Dialogs.OpenFiles("音声トラックにする音声ファイルを選ぶ", AudioClips.Decoder.DialogFilter, multiselect: true);
        return AddAudioTrackFiles(files);
    }

    /// <summary>
    /// 音声ファイルを1ファイル1トラックの音声トラックとして追加する（ファイルの選択・ドロップ）。
    /// クリップは再生位置のある小節の頭に置く。
    /// </summary>
    /// <returns>追加したトラックの数</returns>
    public int AddAudioTrackFiles(IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            return 0;
        }

        long start = Document.Project.BuildTimeline().FloorToBar(Math.Max(0, PositionTick));
        AudioTrackAddResult result = AddAudioTracks(files.Select(f => new AudioTrackSource(string.Empty, f, start)).ToList());
        return result.Added;
    }

    /// <summary>
    /// 音声ファイルを1つずつ音声トラック（クリップ1つ）にして末尾に追加する。まとめて1回で元に戻せる。
    /// 読めないファイルとトラックの上限（<see cref="SequencerProject.MaxTracks"/>）を超えた分は追加せず、数を返す。
    /// 最後に追加したトラックを選ぶ。結果はステータスバーにも出す。
    /// </summary>
    public AudioTrackAddResult AddAudioTracks(IReadOnlyList<AudioTrackSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        SequencerProject project = Document.Project;
        var problems = new List<string>();
        int added = 0;
        int skipped = 0;
        using (Document.History.BeginGroup("音声トラックの追加"))
        {
            foreach (AudioTrackSource source in sources)
            {
                if (project.Tracks.Count >= SequencerProject.MaxTracks)
                {
                    skipped++;
                    continue;
                }

                if (AudioClips.Get(source.FilePath) is not { } data)
                {
                    skipped++;
                    problems.Add(AudioClips.LastError!);
                    continue;
                }

                SequencerTrack track = CreateAudioTrack(source, data.DurationSeconds);
                Document.History.Execute(new Editing.AddTrackCommand(project, track, project.Tracks.Count));
                added++;
            }
        }

        if (added > 0)
        {
            Document.SelectedTrackIndex = project.Tracks.Count - 1;
        }

        string message = DescribeAudioTrackAdd(added, skipped, problems);
        _context.Status.Report(new StatusNotice(
            message, skipped > 0 || problems.Count > 0 ? StatusKind.Warning : StatusKind.Info, StatusNotice.ListDetail(problems)));
        return new AudioTrackAddResult(added, skipped, message);
    }

    /// <summary>
    /// 音声トラックを1つ作る（クリップ1つ）。名前が空ならファイル名にする。
    /// 元のテンポが分かっていれば（素材ブラウザの BPM など）、クリップを曲のテンポに合わせる（Issue #166）。
    /// </summary>
    internal static SequencerTrack CreateAudioTrack(AudioTrackSource source, double durationSeconds)
    {
        ArgumentNullException.ThrowIfNull(source);
        string fileName = Path.GetFileNameWithoutExtension(source.FilePath);
        string name = string.IsNullOrWhiteSpace(source.Name) ? fileName : source.Name.Trim();
        var track = new SequencerTrack { Name = name, Kind = TrackKind.Audio };
        double? tempo = AudioClipRegion.CleanTempo(source.SourceTempo);
        track.Clips.Add(new AudioClipRegion(source.FilePath, Math.Max(0, source.StartTick), durationSeconds, fileName)
        {
            SourceTempo = tempo,
            FollowTempo = tempo is not null,
        });
        return track;
    }

    /// <summary>音声トラックの追加の結果の説明（読めなかったファイルは最初の1つの理由を添える）。</summary>
    internal static string DescribeAudioTrackAdd(int added, int skipped, IReadOnlyList<string> problems)
    {
        if (skipped == 0)
        {
            return $"{added} 個の音声トラックを追加しました。";
        }

        string reason = problems.Count > 0 ? problems[0] : $"トラックは {SequencerProject.MaxTracks} 個までです。";
        return $"{added} 個の音声トラックを追加しました。{skipped} 個は追加できませんでした（{reason}）。";
    }

    /// <summary>選択中のものを削除する（音声トラックならクリップ、それ以外はノート）。</summary>
    public bool DeleteSelection() => IsAudioTrackSelected ? AudioClipEditor.DeleteSelected() : PianoRoll.DeleteSelection();

    /// <summary>
    /// 音声トラックのクリップを再生位置で2つに分ける（元に戻せる）。再生位置にクリップがなければステータスバーで知らせる。
    /// </summary>
    /// <returns>分けたら true</returns>
    public bool SplitClipAtPosition()
    {
        if (AudioClipEditor.SplitAt(PositionTick))
        {
            return true;
        }

        _context.Status.Report("再生位置にかかっている音声クリップがありません（クリップの端ちょうどでは分けられません）。");
        return false;
    }

    /// <summary>
    /// 受け取れるトラックの種類か（MIDI ノートのトラックと音声トラック）。
    /// 変換の種類が増えたら、ここと <see cref="CreateImportedTrack"/> に種類を足す。
    /// </summary>
    public static bool CanImportTracks(Core.Services.TrackImportKind kind) =>
        kind is Core.Services.TrackImportKind.Notes or Core.Services.TrackImportKind.Audio;

    /// <summary>
    /// ほかのモード（パート分離の採譜・音声のままの変換など）から受け取ったトラックを、末尾に新しいトラックとして追加する。
    /// テンポの変更とトラックの追加は1つの操作として元に戻せる。
    /// 曲に音符・音声クリップがまだないときは受け取ったテンポにし、あるときは今のテンポのまま拍の位置で置く。
    /// 受け取れない種類のトラック、読めない音声ファイル、トラック数の上限を超えた分は追加しない。
    /// </summary>
    public Core.Services.TrackImportResult ImportTracks(Core.Services.TrackImportRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        SequencerProject project = Document.Project;
        var candidates = request.Tracks.Where(t => t is not null && CanImportTracks(t.Kind)).ToList();
        int unsupported = request.Tracks.Count - candidates.Count;
        int room = Math.Max(0, SequencerProject.MaxTracks - project.Tracks.Count);
        int overLimit = Math.Max(0, candidates.Count - room);

        // 先にトラックを作る（読めない音声ファイルは除く）。上限を超えた分は読みもしない
        var problems = new List<string>();
        var tracks = new List<SequencerTrack>();
        foreach (Core.Services.ImportedTrack source in candidates.Take(room))
        {
            if (CreateImportedTrack(source, project.TicksPerQuarter, problems) is { } track)
            {
                tracks.Add(track);
            }
        }

        if (tracks.Count == 0)
        {
            string reason = overLimit > 0
                ? $"トラックは {SequencerProject.MaxTracks} 個までのため追加できません。"
                : problems.Count > 0
                    ? problems[0]
                    : "シーケンサーが受け取れる種類のトラックがありません。";
            _context.Status.ReportWarning(reason, StatusNotice.ListDetail(problems));
            return new Core.Services.TrackImportResult(0, request.Tracks.Count, reason);
        }

        bool useRequestTempo = ImportedTrackConverter.IsEmpty(project);
        int firstIndex = project.Tracks.Count;
        using (Document.History.BeginGroup($"トラックの取り込み（{request.SourceName}）"))
        {
            if (useRequestTempo)
            {
                Tempo = request.Tempo;
            }

            foreach (SequencerTrack track in tracks)
            {
                Document.History.Execute(new AddTrackCommand(project, track, project.Tracks.Count));
            }
        }

        Document.SelectedTrackIndex = firstIndex;
        var message = new System.Text.StringBuilder($"{tracks.Count} 個のトラックを追加しました");
        message.Append(useRequestTempo
            ? $"（テンポ {Tempo:0.##}）。"
            : Math.Abs(project.Tempo - request.Tempo) > 0.5
                ? $"（曲のテンポ {project.Tempo:0.##} のまま拍に合わせて置きました。元のテンポは {request.Tempo:0.##}）。"
                : "。");
        if (overLimit > 0)
        {
            message.Append($"上限 {SequencerProject.MaxTracks} 個を超えた {overLimit} 個は追加していません。");
        }

        if (unsupported > 0)
        {
            message.Append($"受け取れない種類の {unsupported} 個は追加していません。");
        }

        if (problems.Count > 0)
        {
            message.Append($"読めない音声の {problems.Count} 個は追加していません（{problems[0]}）。");
        }

        string text = message.ToString();
        bool partly = overLimit + unsupported + problems.Count > 0;
        _context.Status.Report(new StatusNotice(text, partly ? StatusKind.Warning : StatusKind.Info, StatusNotice.ListDetail(problems)));
        return new Core.Services.TrackImportResult(tracks.Count, overLimit + unsupported + problems.Count, text);
    }

    /// <summary>
    /// 受け取ったトラック1つをシーケンサーのトラックにする。音声ファイルが読めなければ理由を problems に足して null。
    /// 種類（<see cref="Core.Services.TrackImportKind"/>）ごとの変換はここに足す。
    /// </summary>
    private SequencerTrack? CreateImportedTrack(Core.Services.ImportedTrack source, int ticksPerQuarter, List<string> problems)
    {
        switch (source)
        {
            case Core.Services.NoteTrackImport notes:
                return ImportedTrackConverter.ToTrack(notes, ticksPerQuarter);
            case Core.Services.AudioTrackImport audio:
                AudioTrackSource clip = ImportedTrackConverter.ToAudioSource(audio, ticksPerQuarter);
                if (AudioClips.Get(clip.FilePath) is not { } data)
                {
                    problems.Add(AudioClips.LastError!);
                    return null;
                }

                return CreateAudioTrack(clip, data.DurationSeconds);
            default:
                problems.Add($"「{source.Name}」は受け取れない種類のトラックです。");
                return null;
        }
    }

    /// <summary>選択中のトラックを削除する（最後の1つは消さない）。</summary>
    public bool RemoveTrack()
    {
        SequencerTrack? track = Document.SelectedTrack;
        if (track is null || Document.Project.Tracks.Count <= 1)
        {
            return false;
        }

        Document.History.Execute(new Editing.RemoveTrackCommand(Document.Project, track));
        return true;
    }

    /// <summary>
    /// コード進行を、再生位置のある小節の頭から選択中のトラックに入力する（1つの操作として元に戻せる）。
    /// コードの音は置ける音の制限を受けない。
    /// </summary>
    public bool InputProgression()
    {
        if (NoteTrackOrReport() is not { } track)
        {
            return false;
        }

        // 拍子が途中で変わる曲では、入れ始める小節の長さで 1 小節を数える
        Arrangement.BarTimeline timeline = Document.Project.BuildTimeline();
        long start = timeline.FloorToBar(Math.Max(0, PositionTick));
        ProgressionParseResult result = ChordProgression.Parse(ProgressionText, timeline.BarLength(timeline.BarIndexAt(start)));
        if (!result.IsValid)
        {
            ProgressionError = result.Errors.Count > 0
                ? "読めないコード：" + string.Join("、", result.Errors)
                : "コードが入っていません。";
            _context.Status.Report(ProgressionError);
            return false;
        }

        ProgressionError = null;
        IReadOnlyList<NoteEvent> notes = ChordProgression.CreateNotes(result, start, Inversion);
        Document.History.Execute(new AddNotesCommand(track, notes, "コード進行の入力"));
        int count = result.Items.Count(i => i.Chord is not null);
        _context.Status.Report($"{count} 個のコードを入力しました。");
        return true;
    }

    /// <summary>トラックの設定（D-06）を反映する。</summary>
    public void ApplyTrackSettings(TrackViewModel track, string name, string? preset, bool isDrum)
    {
        ArgumentNullException.ThrowIfNull(track);
        SequencerTrack model = track.Model;
        string resolvedName = string.IsNullOrWhiteSpace(name) ? model.Name : name.Trim();

        // 音声トラックは楽器を持たないので、名前だけ変える
        if (model.IsAudio)
        {
            preset = null;
            isDrum = false;
        }

        // ドラムにしたとき音色を選んでいなければ（既定のままなら）、内蔵のドラムキットにする
        if (isDrum && !model.IsDrum && preset is null)
        {
            preset = DrumLibrary.DefaultKitPreset;
        }

        // 「VST3: 名前」を選んだら、そのプラグインの場所を覚える（同じものを選び直したときは設定ごと残す）
        Vst3PluginReference? plugin = ResolveInstrumentPlugin(model, preset);
        if (plugin is null && IsVst3Label(preset))
        {
            _context.Status.ReportWarning($"「{preset}」が見つからないため、既定の音色にしました。");
            preset = null;
        }

        var before = new TrackSettings(model.Name, model.InstrumentPreset, model.IsDrum, model.InstrumentPlugin);
        var after = new TrackSettings(resolvedName, preset, isDrum, plugin);
        ApplyTrackSettings(model, after);
        track.Refresh();
        Document.History.RecordChange("トラック設定の変更", before, after, v => ApplyTrackSettings(model, v));
    }

    /// <summary>
    /// 内蔵ドラムの音1つをステップ入力の行（新しいトラック）として追加し、選択する（元に戻せる）。
    /// </summary>
    /// <param name="kitPreset">内蔵キットの音色名（「ドラム: スタンダード」など）</param>
    /// <param name="sound">音</param>
    public bool AddDrumRow(string kitPreset, DrumSoundInfo sound)
    {
        ArgumentNullException.ThrowIfNull(kitPreset);
        ArgumentNullException.ThrowIfNull(sound);
        string kitName = kitPreset.StartsWith(DrumLibrary.KitPrefix, StringComparison.Ordinal) ? kitPreset[DrumLibrary.KitPrefix.Length..] : kitPreset;
        return AddStepRow(new SequencerTrack
        {
            Name = kitPreset == DrumLibrary.DefaultKitPreset ? sound.Name : $"{sound.Name}（{kitName}）",
            IsDrum = true,
            InstrumentPreset = kitPreset,
            StepNote = sound.Note,
        });
    }

    /// <summary>サンプラーのキットのパッド1つをステップ入力の行として追加する（元に戻せる）。</summary>
    /// <param name="samplerPreset">サンプラーの音色名（「サンプラー: 名前 (パッド)」）</param>
    /// <param name="padIndex">パッドの番号（0～15）</param>
    public bool AddSamplerPadRow(string samplerPreset, int padIndex)
    {
        ArgumentNullException.ThrowIfNull(samplerPreset);
        if (padIndex is < 0 or >= SamplerPadCount)
        {
            return false;
        }

        string kit = samplerPreset.StartsWith(SamplerPresetPrefix, StringComparison.Ordinal) && samplerPreset.EndsWith(SamplerPadsSuffix, StringComparison.Ordinal)
            ? samplerPreset[SamplerPresetPrefix.Length..^SamplerPadsSuffix.Length]
            : samplerPreset;
        return AddStepRow(new SequencerTrack
        {
            Name = $"{kit} パッド{padIndex + 1}",
            IsDrum = true,
            InstrumentPreset = samplerPreset,
            StepNote = SamplerFirstPadNote + padIndex,
        });
    }

    /// <summary>
    /// WAV ファイルを選んで取り込み、1ファイルを1行（新しいトラック）として追加する。
    /// 取り込めないファイルは飛ばしてステータスバーに知らせる。追加した行の数を返す。
    /// </summary>
    public int AddSoundFileRows()
    {
        IReadOnlyList<string> files = _context.Dialogs.OpenFiles("ドラムの音（WAV）を選ぶ", WavFilter, true);
        int added = 0;
        var failed = new List<string>();
        foreach (string file in files)
        {
            if (Document.Project.Tracks.Count >= SequencerProject.MaxTracks)
            {
                _context.Status.Report($"トラックは {SequencerProject.MaxTracks} 個までです。");
                break;
            }

            string? preset = Drums.Import(file, out _);
            if (preset is null)
            {
                failed.Add(Path.GetFileName(file));
                continue;
            }

            if (AddStepRow(new SequencerTrack
            {
                Name = Path.GetFileNameWithoutExtension(file),
                IsDrum = true,
                InstrumentPreset = preset,
                StepNote = DrumMap.Sounds[0].Note,
            }))
            {
                added++;
            }
        }

        if (failed.Count > 0)
        {
            _context.Status.ReportError("WAV ファイルとして読めませんでした：" + string.Join("、", failed), StatusNotice.ListDetail(failed));
        }

        return added;
    }

    /// <summary>前に取り込んだ音（「ドラム音: ファイル名」）をステップ入力の行として追加する（元に戻せる）。</summary>
    /// <param name="fileName">取り込んだ音のファイル名</param>
    public bool AddImportedSoundRow(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return AddStepRow(new SequencerTrack
        {
            Name = Path.GetFileNameWithoutExtension(fileName),
            IsDrum = true,
            InstrumentPreset = DrumLibrary.SoundPrefix + fileName,
            StepNote = DrumMap.Sounds[0].Note,
        });
    }

    /// <summary>ステップ入力の行に使えるサンプラーのキット（パッドの鳴らし方の音色名）。</summary>
    public IReadOnlyList<string> GetSamplerPadPresets() =>
        _instruments.InnerPresetNames()
            .Where(n => n.StartsWith(SamplerPresetPrefix, StringComparison.Ordinal) && n.EndsWith(SamplerPadsSuffix, StringComparison.Ordinal))
            .ToArray();

    /// <summary>トラックを選んでピアノロールに切り替える。</summary>
    public void OpenInPianoRoll(TrackViewModel track)
    {
        ArgumentNullException.ThrowIfNull(track);
        int index = Tracks.IndexOf(track);
        if (index >= 0)
        {
            Document.SelectedTrackIndex = index;
        }

        View = SequencerViewKind.PianoRoll;
    }

    /// <summary>
    /// トラックの楽器で選べる音色（内蔵の音色、ドラム、インストール済みの VST3 プラグイン「VST3: 名前」の順）。
    /// VST3 はこのときに探し直す。今のトラックの VST3 が見つからなくても、選んだままにできるよう残す。
    /// </summary>
    public IReadOnlyList<string> GetPresetNames(TrackViewModel track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (!_synths.ContainsKey(track.Model))
        {
            return Array.Empty<string>();
        }

        var names = _instruments.PresetNames().ToList();
        names.AddRange(ScanVst3Instruments());
        if (track.Model.InstrumentPlugin is { IsValid: true } && track.Model.InstrumentPreset is { } current && !names.Contains(current))
        {
            names.Add(current);
        }

        return names;
    }

    /// <summary>
    /// プラグインの今の設定を、保存する内容（トラックの楽器・インサート）へ写す。
    /// プラグインの画面で変えた設定は、保存と書き出しの前にここで取り込む（変えただけでは未保存の印は付かない）。
    /// </summary>
    public void CapturePluginStates()
    {
        foreach ((SequencerTrack track, ISynthesizer synth) in _synths)
        {
            // 楽器はトラックの InstrumentPlugin から作るので、場所が同じものだけ写す
            if (synth is Vst3Instrument instrument && track.InstrumentPlugin is { } reference && reference.Path == instrument.PluginPath)
            {
                reference.SetStateBytes(instrument.SaveState());
                reference.ClassId = instrument.ClassId;
            }
        }

        SequencerProject project = Document.Project;
        foreach (InsertSlot slot in project.Tracks.SelectMany(t => t.Inserts).Concat(project.Mixer.Buses.SelectMany(b => b.Inserts)))
        {
            Mixer.CapturePluginState(slot);
        }
    }

    /// <summary>トラックの VST3 楽器の状態（読み込めないときの理由など）。VST3 でなければ null。</summary>
    public string? GetInstrumentStatus(TrackViewModel track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return _synths.GetValueOrDefault(track.Model) is Vst3Instrument instrument
            ? instrument.LastError ?? (instrument.IsLoaded ? null : "読み込まれていません。")
            : null;
    }

    /// <summary>ループ範囲を設定してループを有効にする（グリッドに丸める）。</summary>
    public void SetLoopRange(long startTick, long endTick)
    {
        long start = Math.Max(0, Quantizer.Round(Math.Min(startTick, endTick), PianoRoll.GridTicks));
        long end = Quantizer.Round(Math.Max(startTick, endTick), PianoRoll.GridTicks);
        if (end <= start)
        {
            end = start + Math.Max(1, PianoRoll.GridTicks);
        }

        LoopRange loop = Document.Project.Loop;
        var before = (loop.StartTick, loop.EndTick, loop.Enabled);
        var after = (start, end, true);
        ApplyLoop(after);
        Document.History.RecordChange("ループ範囲の設定", before, after, ApplyLoop);
        OnPropertyChanged(nameof(LoopEnabled));
    }

    // ───── 再生・録音 ─────

    /// <summary>再生／停止を切り替える。</summary>
    public void TogglePlay()
    {
        if (IsPlaying)
        {
            StopTransport();
        }
        else if (OutputDeviceCheck.EnsureReady(_context))
        {
            MasteringPreview.OnPlaybackStarting();
            Player.StopAtEnd = true;
            Player.Start(PositionTick);
            RefreshPosition();
        }
    }

    /// <summary>止める。録音中なら録音したノートをトラックに加える。つまみの動きを記録していればレーンに書き込む。</summary>
    public void StopTransport()
    {
        FinishAutomationRecording();
        if (AudioRecording.IsRecording)
        {
            // 音声の録音：再生を止めてから閉じ、録った音を録り始めた位置に置く
            Player.Stop();
            IsRecording = false;
            Player.StopAtEnd = true;
            AudioRecording.Finish();
        }
        else if (IsRecording)
        {
            MidiRecording recording = Recorder.Finish(Player.PositionTick);
            IsRecording = false;
            Player.StopAtEnd = true;
            if (Document.SelectedNoteTrack is { } track)
            {
                AddRecording(track, recording);
            }
        }

        Player.Stop();
        RefreshPosition();
    }

    /// <summary>
    /// 録音したノートと、ペダル・ピッチベンド・モジュレーションの動きをトラックに加える（1 つの操作「録音」として履歴に積む）。
    /// 動きはオートメーションのレーンに、録り始めから止めた位置までの点を置き換えて書く。レーンがなければ作り、オートメーションの欄を開く。
    /// </summary>
    private void AddRecording(SequencerTrack track, MidiRecording recording)
    {
        if (recording.Notes.Count == 0 && recording.Controllers.Count == 0)
        {
            return;
        }

        using (Document.History.BeginGroup("録音"))
        {
            if (recording.Notes.Count > 0)
            {
                Document.History.Execute(new AddNotesCommand(track, recording.Notes, "録音"));
            }

            foreach ((string id, IReadOnlyList<AutomationPoint> points) in recording.Controllers)
            {
                if (track.Automation.FirstOrDefault(l => l.ParameterId == id) is { } lane)
                {
                    List<AutomationPoint> after = AutomationCurve.ReplaceRange(lane.Points, recording.StartTick, recording.EndTick, points);
                    Document.History.Execute(new SetAutomationPointsCommand(lane, lane.Points, after, "録音"));
                }
                else
                {
                    Document.History.Execute(new AddAutomationLaneCommand(track, new AutomationLane(id) { Points = points.ToList() }));
                }
            }
        }

        if (recording.Controllers.Count > 0)
        {
            Automation.IsPanelVisible = true;
        }

        string pedal = recording.Controllers.Count > 0 ? "（ペダル・ピッチベンドなどの動きも記録）" : string.Empty;
        _context.Status.Report($"{recording.Notes.Count} 個のノートを録音しました{pedal}。");
    }

    /// <summary>先頭（ループ中はループの始め）へ戻る。</summary>
    public void Rewind() => Seek(Document.Project.Loop.IsActive ? Document.Project.Loop.StartTick : 0);

    /// <summary>再生位置を移動する。</summary>
    public void Seek(long tick)
    {
        Player.Seek(tick);
        RefreshPosition();
    }

    /// <summary>録音を始める／止める。カウントインが ON なら1小節前からメトロノームを鳴らす。</summary>
    public void ToggleRecord()
    {
        if (IsRecording)
        {
            StopTransport();
            return;
        }

        if (AudioRecording.ArmedTrack is not null)
        {
            StartAudioRecording();
            return;
        }

        if (NoteTrackOrReport() is null)
        {
            return;
        }

        if (IsPlaying)
        {
            Player.Stop();
        }

        MasteringPreview.OnPlaybackStarting();
        Recorder.Start(PositionTick);
        Player.StopAtEnd = false;
        Player.Start(PositionTick, CountInEnabled ? CountInTicks(PositionTick) : 0);
        IsRecording = true;
        RefreshPosition();
    }

    /// <summary>
    /// 録音待ちの音声トラックへ、曲を再生しながら入力の音を録る（Issue #115）。
    /// ループがオンならループ範囲の始めから終わりまでを1回録って自動で止まる。オフなら再生位置から、止めるまで録る。
    /// カウントインがオンなら1小節前からメトロノームを鳴らす。
    /// </summary>
    private void StartAudioRecording()
    {
        if (IsPlaying)
        {
            Player.Stop();
        }

        LoopRange loop = Document.Project.Loop;
        long start = loop.IsActive ? loop.StartTick : Math.Max(0, PositionTick);
        if (!AudioRecording.Start(start, loop.IsActive ? loop.EndTick : null))
        {
            RefreshPosition();
            return;
        }

        MasteringPreview.OnPlaybackStarting();
        Player.StopAtEnd = false;
        Player.Start(start, CountInEnabled ? CountInTicks(start) : 0);
        IsRecording = true;
        RefreshPosition();
    }

    /// <summary>再生位置などを画面へ反映する（画面のタイマーから定期的に呼ぶ）。</summary>
    public void RefreshPosition()
    {
        PositionTick = Player.PositionTick;
        IsPlaying = Player.IsPlaying;
        AudioRecording.RefreshLevel();

        // 最後まで再生して自動で止まったときも、記録した動きを書き込む
        if (!Player.IsPlaying)
        {
            FinishAutomationRecording();
        }
    }

    /// <summary>鍵盤の入力（PC キーボード・MIDI キーボード・画面の鍵盤）。選択中のトラックの音で鳴らし、録音中なら記録する。</summary>
    public void NoteInput(int note, int velocity, bool isOn)
    {
        // MIDI のスレッドからも呼ばれるため、UI スレッドで決めた楽器（_inputSynth）だけを使う
        ISynthesizer? synth = _inputSynth;
        if (note is < 0 or > 127 || synth is null)
        {
            return;
        }

        if (isOn)
        {
            synth.NoteOn(note, Math.Clamp(velocity, 1, 127) / 127f);
            Recorder.NoteOn(note, velocity, Player.PositionTick);
        }
        else
        {
            synth.NoteOff(note);
            Recorder.NoteOff(note, Player.PositionTick);
        }
    }

    /// <summary>MIDI キーボードからの入力（MIDI のスレッドから呼ばれる）。</summary>
    public void OnMidiMessage(MidiMessage message)
    {
        switch (message.Type)
        {
            case MidiMessageType.NoteOn when message.Data2 > 0:
                NoteInput(message.Data1, message.Data2, true);
                break;
            case MidiMessageType.NoteOn:
            case MidiMessageType.NoteOff:
                NoteInput(message.Data1, 0, false);
                break;
            case MidiMessageType.ControlChange:
                SelectedSynth()?.SetControl(message.Data1, message.Data2 / 127f);

                // 録音中ならペダル（CC64）・モジュレーション（CC1）も記録する（Issue #165）
                Recorder.Control(message.Data1, message.Data2, Player.PositionTick);
                break;
            case MidiMessageType.PitchBend:
                SelectedSynth()?.SetPitchBend(message.Value14 / 8192f * MidiControllerLanes.PitchBendRange);
                Recorder.PitchBend(message.Value14, Player.PositionTick);
                break;
        }
    }

    /// <summary>トラック設定（名前・音色・ドラム）</summary>
    private readonly record struct TrackSettings(string Name, string? Preset, bool IsDrum, Vst3PluginReference? Plugin);

    /// <summary>キー入力。処理したら true。</summary>
    public bool HandleKey(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Alt)
        {
            return false;
        }

        if (key.Ctrl)
        {
            return key.IsDown && HandleCtrlKey(key);
        }

        // PC キーボードで演奏（押したまま押し続けたときの繰り返しは無視）
        if (PcKeyboardMap.GetOffset(key.Key) is int offset)
        {
            if (!key.IsRepeat)
            {
                NoteInput(((KeyboardOctave + 1) * 12) + offset, 100, key.IsDown);
            }

            return true;
        }

        return key.IsDown && HandlePlainKey(key);
    }

    /// <summary>設定を保存する。</summary>
    public void SaveSettings()
    {
        _settings.MetronomeVolume = Player.MetronomeVolume;
        _context.Settings.Save(ModeIds.Sequencer, _settings);
    }

    /// <summary>楽器を作り直す（シンセが後からつながった場合に、本物の音にするため）。</summary>
    public void RecreateSynths()
    {
        var old = _synths.Values.ToList();
        _synths.Clear();
        RebuildPlayback();
        foreach (ISynthesizer synth in old)
        {
            synth.Dispose();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _exportCancel?.Cancel();
        AudioRecording.Dispose();
        MasteringPreview.Dispose();
        Player.Stop();
        _sourceHandle.Dispose();
        Player.Dispose();
        foreach (ISynthesizer synth in _synths.Values)
        {
            synth.Dispose();
        }

        _synths.Clear();
    }

    /// <summary>ノートを置く操作の対象（選択中の MIDI トラック）。音声トラックを選んでいたら知らせて null。</summary>
    private SequencerTrack? NoteTrackOrReport()
    {
        if (Document.SelectedTrack is { IsAudio: true })
        {
            _context.Status.Report("音声トラックにはノートを置けません。MIDI のトラックを選んでください。");
        }

        return Document.SelectedNoteTrack;
    }

    private static bool IsVst3Label(string? preset) => preset?.StartsWith(Vst3Instrument.LabelPrefix, StringComparison.Ordinal) == true;

    /// <summary>音色名から VST3 楽器の情報を決める（VST3 でなければ null）。</summary>
    private Vst3PluginReference? ResolveInstrumentPlugin(SequencerTrack model, string? preset)
    {
        if (!IsVst3Label(preset))
        {
            return null;
        }

        if (preset == model.InstrumentPreset && model.InstrumentPlugin is { IsValid: true } current)
        {
            return current;
        }

        return _vst3Instruments.TryGetValue(preset!, out Vst3PluginInfo? info) ? Vst3PluginReference.From(info) : null;
    }

    /// <summary>インストール済みの VST3 を探し、「VST3: 名前」の一覧を返す（探せないときは空）。</summary>
    private IReadOnlyList<string> ScanVst3Instruments()
    {
        _vst3Instruments.Clear();
        if (!_context.Vst3Host.IsAvailable)
        {
            return Array.Empty<string>();
        }

        try
        {
            foreach (Vst3PluginInfo info in _context.Vst3Host.Scan())
            {
                _vst3Instruments.TryAdd(Vst3Instrument.LabelPrefix + info.Name, info);
            }
        }
        catch (Exception ex)
        {
            // 探せなくても内蔵の音色は選べるようにする
            _context.Status.ReportError(FailureExplainer.Short("VST3 プラグインを探せませんでした", ex), FailureExplainer.TechnicalDetail(ex));
        }

        return _vst3Instruments.Keys.ToArray();
    }

    /// <summary>トラックの VST3 楽器の画面を開く（読み込めていなければ読み込み直す）。</summary>
    private void OpenInstrumentEditor(TrackViewModel? track)
    {
        if (track is null || _synths.GetValueOrDefault(track.Model) is not Vst3Instrument instrument)
        {
            return;
        }

        if (!instrument.EnsureLoaded())
        {
            _context.Status.ReportError($"{track.Name}：{instrument.LastError}");
            return;
        }

        try
        {
            if (!_context.Vst3Host.ShowEditor(instrument.Instance!, $"{track.Name} - {instrument.Name}"))
            {
                _context.Status.Report($"{instrument.Name} には画面がありません。");
            }
        }
        catch (Exception ex)
        {
            _context.Status.ReportError(FailureExplainer.Short("画面を開けませんでした", ex), FailureExplainer.TechnicalDetail(ex));
        }
    }

    internal static bool IsFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or NotSupportedException or ArgumentException;

    private bool HandleCtrlKey(KeyInput key)
    {
        switch (key.Key)
        {
            case "Z" when key.Shift:
            case "Y":
                Redo();
                return true;
            case "Z":
                Undo();
                return true;
            case "C":
                PianoRoll.Copy();
                return true;
            case "X":
                PianoRoll.Cut();
                return true;
            case "V":
                PianoRoll.Paste(PositionTick);
                return true;
            case "A":
                PianoRoll.SelectAll();
                return true;
            case "D":
                PianoRoll.Duplicate();
                return true;
            case "T" when IsAudioTrackSelected:
                SplitClipAtPosition();
                return true;
            default:
                return false;
        }
    }

    private bool HandlePlainKey(KeyInput key)
    {
        switch (key.Key)
        {
            case "Space":
                TogglePlay();
                return true;
            case "Delete":
            case "Back":
                DeleteSelection();
                return true;
            case "Home":
                Rewind();
                return true;
            case "Z":
                KeyboardOctave--;
                return true;
            case "X":
                KeyboardOctave++;
                return true;
            case "Q":
                PianoRoll.Quantize();
                return true;

            // ツールの切り替え（鍵盤に使う文字キーと重ならない数字キー、Issue #167）
            case "D1":
                Tool = EditTool.Select;
                return true;
            case "D2":
                Tool = EditTool.Pencil;
                return true;
            case "D3":
                Tool = EditTool.Eraser;
                return true;
            case "D4":
                Tool = EditTool.Chord;
                return true;
            case "Up":
                PianoRoll.Transpose(key.Shift ? 12 : 1);
                return true;
            case "Down":
                PianoRoll.Transpose(key.Shift ? -12 : -1);
                return true;
            case "Left":
                PianoRoll.Nudge(-PianoRoll.GridTicks);
                return true;
            case "Right":
                PianoRoll.Nudge(PianoRoll.GridTicks);
                return true;
            case "F11":
                return ToggleFullScreen();
            case "Escape":
                // 全画面中は、選んだ音がなければ（ステップ入力では音の選択がないので常に）全画面を終える。
                // 選んだ音があれば、これまでどおり先に選択を外す
                if (IsFullScreen && (IsStepView || PianoRoll.Selection.Count == 0))
                {
                    ExitFullScreen();
                }
                else
                {
                    PianoRoll.ClearSelection();
                    AudioClipEditor.ClearSelection();
                }

                return true;
            default:
                return false;
        }
    }

    private void UpdatePlacement<T>(string operation, T before, T after, Action<T> apply, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(before, after))
        {
            apply(after);
            RecordSetting(operation, before, after, apply, name);
            PianoRoll.Invalidate();
        }

        OnPropertyChanged(name);
    }

    /// <summary>
    /// ソング全体の設定（テンポ・拍子・ループ・キーなど）の変更を履歴に積む。値の反映は済ませてから呼ぶ。
    /// 同じ設定を続けて変えた場合（テンポの数値をスピンで連続して変えたなど）は1つの操作にまとめる。
    /// </summary>
    private void RecordSetting<T>(string operation, T before, T after, Action<T> apply, string? mergeKey = null) =>
        Document.History.RecordChange(operation, before, after, apply, mergeKey is null ? null : (this, mergeKey));

    private void ApplyLoop((long Start, long End, bool Enabled) value)
    {
        LoopRange loop = Document.Project.Loop;
        loop.StartTick = value.Start;
        loop.EndTick = value.End;
        loop.Enabled = value.Enabled;
    }

    private void ApplyTrackSettings(SequencerTrack model, TrackSettings value)
    {
        model.Name = value.Name;
        model.IsDrum = value.IsDrum;
        if (value.Preset == model.InstrumentPreset && ReferenceEquals(value.Plugin, model.InstrumentPlugin))
        {
            return;
        }

        _synths.TryGetValue(model, out ISynthesizer? synth);
        if (synth is Vst3Instrument old && model.InstrumentPlugin is { } oldReference)
        {
            // 元に戻すときに同じ音で鳴るよう、切り替える前のプラグインの設定を残す
            oldReference.SetStateBytes(old.SaveState());
        }

        model.InstrumentPreset = value.Preset;
        model.InstrumentPlugin = value.Plugin;
        if (synth is null)
        {
            return;
        }

        // VST3 にした・VST3 から戻した・ドラムとそれ以外を切り替えたときは楽器を作り直す（下の再構築で新しく作る）
        bool recreate = value.Plugin is not null
            || synth is Vst3Instrument
            || (value.Preset is not null && !SequencerInstrumentFactory.IsSameKind(synth, value.Preset));
        if (recreate)
        {
            _synths.Remove(model);
            RebuildPlayback();
            synth.Dispose();
        }
        else if (value.Preset is not null)
        {
            synth.LoadPreset(value.Preset);
        }
    }

    /// <summary>選んでいる定番の進行を、今のキーとスケールで <see cref="ProgressionText"/> に入れる。</summary>
    private void FillProgressionPreset()
    {
        if (_selectedProgressionPreset is not { } preset)
        {
            return;
        }

        _fillingPreset = true;
        try
        {
            ProgressionText = preset.ToText(Document.Project.KeyRoot, SelectedScale);
        }
        finally
        {
            _fillingPreset = false;
        }

        ProgressionError = null;
    }

    private void OnOwnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(KeyRoot) or nameof(SelectedScale))
        {
            FillProgressionPreset();
        }
    }

    /// <summary>元に戻す・やり直しで変わった設定を画面へ反映する。</summary>
    private void RefreshSettingProperties()
    {
        OnPropertyChanged(nameof(Tempo));
        OnPropertyChanged(nameof(Numerator));
        OnPropertyChanged(nameof(Denominator));
        OnPropertyChanged(nameof(LoopEnabled));
        OnPropertyChanged(nameof(KeyRoot));
        OnPropertyChanged(nameof(SelectedScale));
        OnPropertyChanged(nameof(PlacementLimit));
        OnPropertyChanged(nameof(Swing));
        foreach (TrackViewModel track in Tracks)
        {
            track.Refresh();
        }

        PianoRoll.Invalidate();
    }

    private void SetToolIf(bool value, EditTool tool)
    {
        if (value)
        {
            Tool = tool;
        }
    }

    private ISynthesizer? SelectedSynth() => _inputSynth;

    private void UpdateInputSynth() =>
        _inputSynth = Document.SelectedTrack is { } track ? _synths.GetValueOrDefault(track) : null;

    private void PreviewNote(NotePreviewEventArgs e)
    {
        // 再生中は試し弾きしない（再生の音と重なるため）
        if (!IsPlaying)
        {
            NoteInputPreview(e);
        }
    }

    /// <summary>ステップをオンにしたとき、その音を1回鳴らす（再生中は鳴らさない）。</summary>
    private void PreviewStep(SequencerTrack track, int note)
    {
        if (!IsPlaying && _synths.TryGetValue(track, out ISynthesizer? synth))
        {
            synth.NoteOn(note, StepSequencerViewModel.DefaultVelocity / 127f);
            synth.NoteOff(note);
        }
    }

    /// <summary>ステップ入力の行（トラック）を追加して選択する。</summary>
    private bool AddStepRow(SequencerTrack track)
    {
        SequencerProject project = Document.Project;
        if (project.Tracks.Count >= SequencerProject.MaxTracks)
        {
            _context.Status.Report($"トラックは {SequencerProject.MaxTracks} 個までです。");
            return false;
        }

        Document.History.Execute(new Editing.AddTrackCommand(project, track, project.Tracks.Count));
        Document.SelectedTrackIndex = project.Tracks.Count - 1;
        return true;
    }

    private void NoteInputPreview(NotePreviewEventArgs e)
    {
        if (SelectedSynth() is { } synth)
        {
            if (e.IsOn)
            {
                synth.NoteOn(e.Note, Math.Clamp(e.Velocity, 1, 127) / 127f);
            }
            else
            {
                synth.NoteOff(e.Note);
            }
        }
    }

    private bool SaveTo(string path)
    {
        bool saved = TryFile("保存できませんでした。", path, () =>
        {
            CapturePluginStates();
            ClipFileLocator.UpdateRelativePaths(Document.Project, path);
            ProjectSerializer.Save(Document.Project, path);
            Document.MarkSaved(path);
            _context.Status.Report($"保存しました：{Path.GetFileName(path)}");
        });
        if (saved)
        {
            FileUsed?.Invoke(this, path);
        }

        return saved;
    }

    private bool TryFile(string message, string path, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            _context.Logger.Warn($"{message} {path}", ex);
            _context.Dialogs.ShowError(DialogTitle, $"{message}", ex);
            return false;
        }
    }

    private string DefaultFileName(string extension) =>
        (Document.FilePath is null ? "無題" : Path.GetFileNameWithoutExtension(Document.FilePath)) + extension;

    private void OnProjectReplaced()
    {
        // 開き直した曲では、テンポに合わせていないクリップのことをまた 1 回知らせる（Issue #166）
        _unsyncedClipsWarned = false;

        // 曲を開き直したときは、録った音は保存だけしてトラックには置かない
        AudioRecording.Finish(keep: false);
        if (IsRecording)
        {
            Recorder.Stop(0);
            IsRecording = false;
        }

        Player.Stop();
        Player.Seek(0);
        PianoRoll.ScrollTick = 0;
        RefreshClipDurations();
        RefreshPosition();
        OnPropertyChanged(nameof(Tempo));
        OnPropertyChanged(nameof(Numerator));
        OnPropertyChanged(nameof(Denominator));
        OnPropertyChanged(nameof(LoopEnabled));
        OnPropertyChanged(nameof(KeyRoot));
        OnPropertyChanged(nameof(SelectedScale));
        OnPropertyChanged(nameof(PlacementLimit));
        OnPropertyChanged(nameof(Swing));
    }

    private void OnDocumentChanged()
    {
        RebuildPlayback();
        SyncTracks();
        foreach (TrackViewModel track in Tracks)
        {
            track.Refresh();
        }

        Mixer.Refresh();
        Steps.Refresh();
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(UndoText));
        OnPropertyChanged(nameof(RedoText));
        UndoCommand.RaiseCanExecuteChanged();
        RedoCommand.RaiseCanExecuteChanged();
        AddTrackCommand.RaiseCanExecuteChanged();
        AddAudioTrackCommand.RaiseCanExecuteChanged();
        RemoveTrackCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(IsAudioTrackSelected));
        OnPropertyChanged(nameof(PianoRollHint));
        OnPropertyChanged(nameof(BarSectionText));
        AudioClipEditor.Invalidate();
    }

    /// <summary>
    /// 音声クリップの使う範囲をファイルの実際の長さに収める（ファイルが差し替えられた場合のため。長さが分からないクリップはファイルの残り全部にする。履歴には残さない）。
    /// 読めないファイルがあれば数をステータスバーに出す（そのクリップは無音で、保存した長さのまま表示する）。
    /// </summary>
    /// <returns>読めなかったクリップの数</returns>
    public int RefreshClipDurations()
    {
        int missing = 0;
        string? first = null;
        foreach (AudioClipRegion clip in Document.Project.Tracks.Where(t => t.IsAudio).SelectMany(t => t.Clips))
        {
            if (AudioClips.Get(clip.FilePath) is { } data)
            {
                clip.FitToSource(data.DurationSeconds);
            }
            else
            {
                missing++;
                first ??= AudioClips.LastError;
            }
        }

        if (missing > 0)
        {
            _context.Status.ReportWarning($"{missing} 個の音声クリップを読めません（{first}）。そのクリップは鳴りません。");
        }

        return missing;
    }

    /// <summary>
    /// カウントインの長さ（1 小節）。拍子が途中で変わる曲では、始める位置の直前の小節の長さにする（その小節の拍でクリックが鳴る）。
    /// 曲の頭から始めるときは最初の小節の長さ。
    /// </summary>
    internal long CountInTicks(long start)
    {
        Arrangement.BarTimeline timeline = Clock.Timeline;
        return timeline.BarLength(start > 0 ? timeline.BarIndexAt(start - 1) : 0);
    }

    /// <summary>楽器をトラックに合わせ、再生エンジンのデータを作り直す。</summary>
    private void RebuildPlayback()
    {
        SequencerProject project = Document.Project;
        Clock.Apply(project);
        var removed = _synths.Keys.Where(t => !project.Tracks.Contains(t)).ToList();
        foreach (SequencerTrack track in project.Tracks)
        {
            if (!_synths.ContainsKey(track))
            {
                ISynthesizer created = _instruments.CreateFor(track);
                _synths[track] = created;
                if (created is Vst3Instrument { LastError: { } error })
                {
                    _context.Status.ReportWarning($"{track.Name}：{error}");
                }
            }
        }

        // 曲のテンポに合わせるクリップは裏で伸び縮みさせ、できるまでは元の速さで鳴らす（Issue #166）
        Model.TempoMap map = project.BuildTempoMap();
        Player.SetSnapshot(PlaybackSnapshot.Build(
            project,
            project.Tracks.Select(t => _synths[t]).ToList(),
            isTouched: Automation.IsTouched,
            clipData: AudioClips.Get,
            stretched: (c, d) => ClipStretches.GetOrQueue(c, d, map)));
        foreach (SequencerTrack track in removed)
        {
            _synths[track].Dispose();
            _synths.Remove(track);
        }

        UpdateInputSynth();
    }

    /// <summary>
    /// オートメーションの「＋レーン」に出す、ミキサーのパラメーター（送り・インサートのつまみ）。
    /// 音量・パンはオートメーション側が持つので除く。値の表示は実際の値（単位なし）。
    /// </summary>
    private IEnumerable<AutomationParameterInfo> MixerAutomationParameters(SequencerTrack track) =>
        Player.GetAutomatableParameters(Document.Project.Tracks.IndexOf(track))
            .Where(p => p.Id is not (MixerParameterIds.TrackVolume or MixerParameterIds.TrackPan))
            .Select(p => new AutomationParameterInfo(
                p.Id,
                p.Name,
                p.ToNormalized(p.Default),
                v => p.FromNormalized(v).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>トラックの音量・パンのつまみが動いた。</summary>
    private void OnTrackKnobChanged(TrackViewModel row, string? property)
    {
        if (property == nameof(TrackViewModel.Volume))
        {
            Automation.OnKnobChanged(row.Model, AutomationParameters.Volume, row.Volume);
        }
        else if (property == nameof(TrackViewModel.Pan))
        {
            Automation.OnKnobChanged(row.Model, AutomationParameters.Pan, row.Pan);
        }
    }

    /// <summary>つまみの動きを記録していれば、レーンに書き込んで知らせる。</summary>
    private void FinishAutomationRecording()
    {
        if (!Automation.Recorder.IsRecording)
        {
            return;
        }

        int lanes = Automation.FinishRecording(Player.PositionTick);
        if (lanes > 0)
        {
            _context.Status.Report($"{lanes} 本のオートメーションを記録しました。");
        }
    }

    /// <summary>トラック一覧をプロジェクトに合わせる。</summary>
    private void SyncTracks()
    {
        List<SequencerTrack> tracks = Document.Project.Tracks;
        if (!Tracks.Select(t => t.Model).SequenceEqual(tracks))
        {
            Tracks.Clear();
            for (int i = 0; i < tracks.Count; i++)
            {
                var row = new TrackViewModel(tracks[i], i + 1, Document.History);

                // つまみの値が変わった直後（再生データを作り直す前）に、オートメーションの記録へ渡す
                row.PropertyChanged += (sender, e) => OnTrackKnobChanged((TrackViewModel)sender!, e.PropertyName);
                Tracks.Add(row);
            }
        }

        AudioRecording.AttachRows(Tracks);
        SyncSelectedTrack();
    }

    /// <summary>ラジオボタンの「選ぶ／外す」を表示の切り替えにする。外すのは表示中のときだけ（ピアノロールに戻す）。</summary>
    private void SetView(SequencerViewKind kind, bool selected)
    {
        if (selected)
        {
            View = kind;
        }
        else if (_view == kind)
        {
            View = SequencerViewKind.PianoRoll;
        }
    }

    private void SyncSelectedTrack()
    {
        UpdateInputSynth();
        Steps.UpdateSelection();
        OnPropertyChanged(nameof(IsAudioTrackSelected));
        OnPropertyChanged(nameof(PianoRollHint));
        int index = Document.SelectedTrackIndex;
        TrackViewModel? selected = index >= 0 && index < Tracks.Count ? Tracks[index] : null;
        if (!ReferenceEquals(selected, _selectedTrack))
        {
            _selectedTrack = selected;
            OnPropertyChanged(nameof(SelectedTrack));
        }
    }

    /// <summary>
    /// マスタリング試聴で、今の曲を表す文字列（保存形式の JSON）。止まっている間はプラグインの状態も写してから作る
    /// （再生中にプラグインへ触らないため）。
    /// </summary>
    private string PreviewProjectKey()
    {
        if (!Player.IsPlaying)
        {
            CapturePluginStates();
        }

        return ProjectSerializer.Serialize(Document.Project);
    }

    /// <summary>マスタリング試聴の解析：曲の写しを書き出しと同じ方法で鳴らして解析する（裏の低い優先度のスレッドで）。</summary>
    private Task<RenderedMix> RenderForPreview(string projectKey, IProgress<double> progress, CancellationToken token)
    {
        SequencerProject copy = ProjectSerializer.Deserialize(projectKey);
        var exporter = new AudioExporter(_instruments, Mp3Encoder) { Clips = AudioClips };
        return RunInBackground(() => exporter.RenderForMastering(copy, progress, token));
    }

    /// <summary>再生の邪魔をしないよう、優先度を下げたスレッドで動かす。</summary>
    internal static Task<T> RunInBackground<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (OperationCanceledException)
            {
                completion.SetCanceled();
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "マスタリング試聴の解析",
        };
        thread.Start();
        return completion.Task;
    }

    /// <summary>裏のスレッドからの進捗を UI スレッドへ渡す。</summary>
    private sealed class DispatcherProgress(ModeContext context, Action<double> report) : IProgress<double>
    {
        public void Report(double value) => context.Dispatcher.Post(() => report(value));
    }
}

/// <summary>シーケンサーの表示の種類。</summary>
public enum SequencerViewKind
{
    /// <summary>トラック一覧とピアノロール</summary>
    PianoRoll,

    /// <summary>ステップ入力</summary>
    Steps,

    /// <summary>ミキサー</summary>
    Mixer,

    /// <summary>アレンジ（全トラックを時間軸に並べる。Issue #160）</summary>
    Arrange,
}
