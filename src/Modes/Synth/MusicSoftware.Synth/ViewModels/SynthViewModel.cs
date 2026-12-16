using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Input;
using MusicSoftware.Synth.Presets;

namespace MusicSoftware.Synth.ViewModels;

/// <summary>
/// シンセ画面の ViewModel。つまみ・選択肢の値を音色（<see cref="SynthPatch"/>）に反映し、音源へ送る。
/// 画面の鍵盤・PC キーボード・MIDI キーボードからの演奏もここで受ける。
/// </summary>
public sealed class SynthViewModel : ObservableObject, ISynthSoundInfo
{
    /// <summary>画面の鍵盤・PC キーボードで鳴らすときのベロシティ</summary>
    public const float DefaultVelocity = 0.8f;

    /// <summary>オシロスコープに表示するサンプル数</summary>
    public const int ScopeDisplayLength = 1024;

    /// <summary>つまみを対数目盛にする値の範囲</summary>
    internal const double MinSeconds = 0.001, MaxSeconds = 10, MinCutoff = 20, MaxCutoff = 20000, MinLfoRate = 0.05, MaxLfoRate = 20;

    private readonly SynthEngine _engine;
    private readonly PresetRepository _presets;
    private readonly IDialogService _dialogs;
    private readonly IStatusReporter _status;
    private readonly IUiDispatcher _dispatcher;
    private readonly IMidiInput _midi;
    private readonly PcKeyboardMapper _mapper = new();
    private readonly ChordPlayer _chords = new();
    private readonly HashSet<int> _pressed = new();
    private SynthPatch _patch;
    private string _selectedPreset;
    private bool _isModified;
    private string _midiStatus = string.Empty;
    private IReadOnlyCollection<int> _pressedNotes = Array.Empty<int>();
    private float[] _scopeSamples = new float[ScopeDisplayLength];
    private volatile int _bendRange;
    private string _currentChordName = string.Empty;

    /// <summary>作成し、前回の設定を元に戻す。</summary>
    public SynthViewModel(
        SynthEngine engine,
        PresetRepository presets,
        IDialogService dialogs,
        IStatusReporter status,
        IUiDispatcher dispatcher,
        IMidiInput midi,
        SynthSettings? settings,
        SynthPluginViewModel? plugin = null,
        SynthSendTargets? send = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _presets = presets ?? throw new ArgumentNullException(nameof(presets));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _midi = midi ?? throw new ArgumentNullException(nameof(midi));
        Plugin = plugin;
        if (plugin is not null)
        {
            plugin.ActiveChanged += (_, _) => OnInstrumentChanged();
        }

        settings ??= new SynthSettings();

        PresetNames = new ObservableCollection<string>(_presets.Names);
        _selectedPreset = settings.PresetName is string saved && PresetNames.Contains(saved) ? saved : BuiltInPresets.DefaultName;

        // 前回の音色 → 前回のプリセット → 初期設定 の順に探す
        SynthPatch? restored = PatchSerializer.FromJson(settings.PatchJson);
        _patch = restored ?? _presets.Find(_selectedPreset) ?? new SynthPatch();
        _isModified = restored is not null && settings.IsModified;
        _mapper.Octave = settings.Octave;
        _chords.Enabled = settings.ChordEnabled;
        _chords.Type = ChordTypes.FindBySymbol(settings.ChordSymbol) ?? ChordTypes.Major;
        _chords.Inversion = settings.ChordInversion;
        _bendRange = _patch.PitchBendRange;
        _engine.SetPatch(_patch, _selectedPreset);

        OctaveUpCommand = new RelayCommand(() => Octave++, () => Octave < PcKeyboardMapper.MaxOctave);
        OctaveDownCommand = new RelayCommand(() => Octave--, () => Octave > PcKeyboardMapper.MinOctave);
        SavePresetCommand = new RelayCommand(AskAndSavePreset);
        DeletePresetCommand = new RelayCommand(DeletePreset, () => CanDeletePreset);
        Capture = new SynthCaptureViewModel(_engine, send ?? SynthSendTargets.None(), _dialogs, _status, this);
        UpdateMidiStatus();
    }

    /// <summary>「いま弾いた演奏を残す」と WAV の録音</summary>
    public SynthCaptureViewModel Capture { get; }

    /// <inheritdoc />
    string ISynthSoundInfo.PresetName => _selectedPreset;

    /// <inheritdoc />
    double ISynthSoundInfo.Tempo => _patch.ArpTempo;

    /// <inheritdoc />
    bool ISynthSoundInfo.IsUsingPlugin => Plugin?.IsUsing == true;

    /// <inheritdoc />
    bool ISynthSoundInfo.SaveAsPreset() => PresetNamePrompt?.Invoke(_selectedPreset) is string name && SavePreset(name);

    // ---- 選択肢 ----

    /// <summary>オシレーターの波形の選択肢</summary>
    public static IReadOnlyList<Choice<OscWaveform>> OscWaveforms { get; } = new[]
    {
        new Choice<OscWaveform>(OscWaveform.Sine, "サイン"),
        new Choice<OscWaveform>(OscWaveform.Square, "矩形"),
        new Choice<OscWaveform>(OscWaveform.Saw, "ノコギリ"),
        new Choice<OscWaveform>(OscWaveform.Triangle, "三角"),
        new Choice<OscWaveform>(OscWaveform.Noise, "ノイズ"),
    };

    /// <summary>フィルターの種類の選択肢</summary>
    public static IReadOnlyList<Choice<FilterMode>> FilterModes { get; } = new[]
    {
        new Choice<FilterMode>(FilterMode.LowPass, "ローパス"),
        new Choice<FilterMode>(FilterMode.HighPass, "ハイパス"),
        new Choice<FilterMode>(FilterMode.BandPass, "バンドパス"),
    };

    /// <summary>LFO の波形の選択肢</summary>
    public static IReadOnlyList<Choice<LfoWaveform>> LfoWaveforms { get; } = new[]
    {
        new Choice<LfoWaveform>(LfoWaveform.Sine, "サイン"),
        new Choice<LfoWaveform>(LfoWaveform.Triangle, "三角"),
        new Choice<LfoWaveform>(LfoWaveform.Square, "矩形"),
        new Choice<LfoWaveform>(LfoWaveform.Saw, "ノコギリ"),
        new Choice<LfoWaveform>(LfoWaveform.Random, "ランダム"),
    };

    /// <summary>LFO の適用先の選択肢</summary>
    public static IReadOnlyList<Choice<LfoTarget>> LfoTargets { get; } = new[]
    {
        new Choice<LfoTarget>(LfoTarget.Pitch, "音程"),
        new Choice<LfoTarget>(LfoTarget.Filter, "フィルター"),
        new Choice<LfoTarget>(LfoTarget.Volume, "音量"),
    };

    /// <summary>発音方式の選択肢</summary>
    public static IReadOnlyList<Choice<VoiceMode>> VoiceModes { get; } = new[]
    {
        new Choice<VoiceMode>(VoiceMode.Poly, "ポリ"),
        new Choice<VoiceMode>(VoiceMode.Mono, "モノ"),
        new Choice<VoiceMode>(VoiceMode.Legato, "レガート"),
    };

    /// <summary>アルペジエーターの並び順の選択肢</summary>
    public static IReadOnlyList<Choice<ArpMode>> ArpModes { get; } = new[]
    {
        new Choice<ArpMode>(ArpMode.Up, "上昇"),
        new Choice<ArpMode>(ArpMode.Down, "下降"),
        new Choice<ArpMode>(ArpMode.UpDown, "往復"),
        new Choice<ArpMode>(ArpMode.Random, "ランダム"),
    };

    /// <summary>アルペジエーターの音符の選択肢</summary>
    public static IReadOnlyList<Choice<int>> ArpDivisions { get; } = new[]
    {
        new Choice<int>(1, "4分音符"),
        new Choice<int>(2, "8分音符"),
        new Choice<int>(3, "3連符"),
        new Choice<int>(4, "16分音符"),
    };

    /// <summary>コードの種類の選択肢（コード表の順）</summary>
    public static IReadOnlyList<Choice<ChordType>> ChordTypeChoices { get; } = ChordTypes.All
        .Select(t => new Choice<ChordType>(t, t.Symbol.Length == 0 ? t.DisplayName : $"{t.Symbol}（{t.DisplayName}）"))
        .ToArray();

    /// <summary>転回形の選択肢</summary>
    public static IReadOnlyList<Choice<int>> ChordInversions { get; } = new[]
    {
        new Choice<int>(0, "基本形"),
        new Choice<int>(1, "第1転回形"),
        new Choice<int>(2, "第2転回形"),
    };

    // ---- 元に戻す・やり直し ----

    /// <summary>
    /// 音色（つまみ・選択肢・プリセットの読み込み）とコード演奏の設定の変更履歴。
    /// オクターブ・演奏（鍵盤）・プリセットのファイル保存と削除は積まない。
    /// </summary>
    public UndoHistory History { get; } = new();

    // ---- コード演奏 ----

    /// <summary>鍵盤1つでコードを鳴らすか</summary>
    public bool ChordEnabled
    {
        get => _chords.Enabled;
        set
        {
            bool before = _chords.Enabled;
            if (before != value)
            {
                _chords.Enabled = value;
                OnPropertyChanged();
                History.RecordChange(value ? "コード演奏をオン" : "コード演奏をオフ", before, value, v => ChordEnabled = v);
            }
        }
    }

    /// <summary>コードの種類</summary>
    public ChordType ChordType
    {
        get => _chords.Type;
        set
        {
            // 選択肢の作り直しで null が来ることがあるため無視する
            ChordType before = _chords.Type;
            if (value is not null && before != value)
            {
                _chords.Type = value;
                OnPropertyChanged();
                History.RecordChange("コードの種類の変更", before, value, v => ChordType = v);
            }
        }
    }

    /// <summary>転回形（0～2）</summary>
    public int ChordInversion
    {
        get => _chords.Inversion;
        set
        {
            int before = _chords.Inversion;
            _chords.Inversion = value;
            if (before != _chords.Inversion)
            {
                OnPropertyChanged();
                History.RecordChange("転回形の変更", before, _chords.Inversion, v => ChordInversion = v);
            }
        }
    }

    /// <summary>最後に鳴らしたコード名（コード演奏がオフ、またはまだ鳴らしていなければ空）</summary>
    public string CurrentChordName
    {
        get => _currentChordName;
        private set => SetProperty(ref _currentChordName, value);
    }

    // ---- プリセット ----

    /// <summary>プリセット名の一覧</summary>
    public ObservableCollection<string> PresetNames { get; }

    /// <summary>VST3 楽器の欄（null なら出さない）</summary>
    public SynthPluginViewModel? Plugin { get; }

    /// <summary>VST3 楽器の欄を出すか（VST3 を使える環境のとき）</summary>
    public bool ShowPlugin => Plugin?.IsAvailable == true;

    /// <summary>演奏を送る先（VST3 楽器を使っていればそれ、なければ内蔵シンセ）。MIDI スレッドからも読む</summary>
    private ISynthesizer Target => (ISynthesizer?)Plugin?.Active ?? _engine;

    /// <summary>選んでいるプリセット。選ぶとその音色を読み込む</summary>
    public string? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            // 一覧の作り直しで null が来ることがあるため無視する
            if (value is not null && value != _selectedPreset)
            {
                LoadPreset(value);
            }
        }
    }

    /// <summary>プリセットから音色を変えたか</summary>
    public bool IsModified
    {
        get => _isModified;
        private set => SetProperty(ref _isModified, value);
    }

    /// <summary>選んでいるプリセットを削除できるか（利用者のプリセットだけ）</summary>
    public bool CanDeletePreset => !PresetRepository.IsBuiltIn(_selectedPreset);

    /// <summary>プリセット名を入力する処理（画面側が設定する。キャンセルなら null を返す）</summary>
    public Func<string, string?>? PresetNamePrompt { get; set; }

    /// <summary>プリセットを保存する</summary>
    public RelayCommand SavePresetCommand { get; }

    /// <summary>プリセットを削除する</summary>
    public RelayCommand DeletePresetCommand { get; }

    // ---- 演奏 ----

    /// <summary>PC キーボードのオクターブ（1～7）</summary>
    public int Octave
    {
        get => _mapper.Octave;
        set
        {
            int before = _mapper.Octave;
            _mapper.Octave = value;
            if (before != _mapper.Octave)
            {
                OnOctaveChanged();
            }
        }
    }

    /// <summary>画面の鍵盤の左端（オクターブの1つ下の C から3オクターブ表示）</summary>
    public int KeyboardLowestNote => _mapper.Octave * 12;

    /// <summary>オクターブを上げる</summary>
    public RelayCommand OctaveUpCommand { get; }

    /// <summary>オクターブを下げる</summary>
    public RelayCommand OctaveDownCommand { get; }

    /// <summary>押されている鍵盤（画面の表示用）</summary>
    public IReadOnlyCollection<int> PressedNotes
    {
        get => _pressedNotes;
        private set => SetProperty(ref _pressedNotes, value);
    }

    /// <summary>MIDI の接続状態の表示</summary>
    public string MidiStatus
    {
        get => _midiStatus;
        private set => SetProperty(ref _midiStatus, value);
    }

    /// <summary>MIDI キーボードがつながっているか</summary>
    public bool IsMidiConnected => _midi.CurrentDevice is not null;

    /// <summary>オシロスコープの表示用サンプル</summary>
    public float[] ScopeSamples
    {
        get => _scopeSamples;
        private set => SetProperty(ref _scopeSamples, value);
    }

    // ---- 音色のパラメーター ----

    /// <summary>オシレーター1の波形</summary>
    public OscWaveform Osc1Waveform { get => _patch.Osc1Waveform; set => Update(value, static p => p.Osc1Waveform, static (p, v) => p.Osc1Waveform = v); }

    /// <summary>オシレーター2の波形</summary>
    public OscWaveform Osc2Waveform { get => _patch.Osc2Waveform; set => Update(value, static p => p.Osc2Waveform, static (p, v) => p.Osc2Waveform = v); }

    /// <summary>オシレーター2の音程（半音）</summary>
    public int Osc2Semitone { get => _patch.Osc2Semitone; set => Update(value, static p => p.Osc2Semitone, static (p, v) => p.Osc2Semitone = v); }

    /// <summary>デチューン（セント）</summary>
    public double Osc2Detune { get => _patch.Osc2Detune; set => Update(value, static p => p.Osc2Detune, static (p, v) => p.Osc2Detune = v); }

    /// <summary>ミックス（0～1）</summary>
    public double OscMix { get => _patch.OscMix; set => Update(value, static p => p.OscMix, static (p, v) => p.OscMix = v); }

    /// <summary>ユニゾンの重ね数（1～8）</summary>
    public int UnisonVoices { get => _patch.UnisonVoices; set => Update(value, static p => p.UnisonVoices, static (p, v) => p.UnisonVoices = v); }

    /// <summary>ユニゾンのデチューン（セント）</summary>
    public double UnisonDetune { get => _patch.UnisonDetune; set => Update(value, static p => p.UnisonDetune, static (p, v) => p.UnisonDetune = v); }

    /// <summary>ユニゾンの左右の広がり（0～1）</summary>
    public double UnisonSpread { get => _patch.UnisonSpread; set => Update(value, static p => p.UnisonSpread, static (p, v) => p.UnisonSpread = v); }

    /// <summary>音量のアタック（秒）</summary>
    public double AmpAttack { get => _patch.AmpAttack; set => Update(value, static p => p.AmpAttack, static (p, v) => p.AmpAttack = v); }

    /// <summary>音量のアタック（つまみの位置）</summary>
    public double AmpAttackKnob { get => ToKnob(AmpAttack, MinSeconds, MaxSeconds); set => AmpAttack = FromKnob(value, MinSeconds, MaxSeconds); }

    /// <summary>音量のディケイ（秒）</summary>
    public double AmpDecay { get => _patch.AmpDecay; set => Update(value, static p => p.AmpDecay, static (p, v) => p.AmpDecay = v); }

    /// <summary>音量のディケイ（つまみの位置）</summary>
    public double AmpDecayKnob { get => ToKnob(AmpDecay, MinSeconds, MaxSeconds); set => AmpDecay = FromKnob(value, MinSeconds, MaxSeconds); }

    /// <summary>音量のサステイン（0～1）</summary>
    public double AmpSustain { get => _patch.AmpSustain; set => Update(value, static p => p.AmpSustain, static (p, v) => p.AmpSustain = v); }

    /// <summary>音量のリリース（秒）</summary>
    public double AmpRelease { get => _patch.AmpRelease; set => Update(value, static p => p.AmpRelease, static (p, v) => p.AmpRelease = v); }

    /// <summary>音量のリリース（つまみの位置）</summary>
    public double AmpReleaseKnob { get => ToKnob(AmpRelease, MinSeconds, MaxSeconds); set => AmpRelease = FromKnob(value, MinSeconds, MaxSeconds); }

    /// <summary>フィルターの種類</summary>
    public FilterMode FilterMode { get => _patch.FilterMode; set => Update(value, static p => p.FilterMode, static (p, v) => p.FilterMode = v); }

    /// <summary>カットオフ (Hz)</summary>
    public double FilterCutoff { get => _patch.FilterCutoff; set => Update(value, static p => p.FilterCutoff, static (p, v) => p.FilterCutoff = v); }

    /// <summary>カットオフ（つまみの位置）</summary>
    public double FilterCutoffKnob { get => ToKnob(FilterCutoff, MinCutoff, MaxCutoff); set => FilterCutoff = FromKnob(value, MinCutoff, MaxCutoff); }

    /// <summary>レゾナンス（0～1）</summary>
    public double FilterResonance { get => _patch.FilterResonance; set => Update(value, static p => p.FilterResonance, static (p, v) => p.FilterResonance = v); }

    /// <summary>フィルターエンベロープのかかり具合（-1～1）</summary>
    public double FilterEnvAmount { get => _patch.FilterEnvAmount; set => Update(value, static p => p.FilterEnvAmount, static (p, v) => p.FilterEnvAmount = v); }

    /// <summary>フィルターのアタック（秒）</summary>
    public double FilterAttack { get => _patch.FilterAttack; set => Update(value, static p => p.FilterAttack, static (p, v) => p.FilterAttack = v); }

    /// <summary>フィルターのアタック（つまみの位置）</summary>
    public double FilterAttackKnob { get => ToKnob(FilterAttack, MinSeconds, MaxSeconds); set => FilterAttack = FromKnob(value, MinSeconds, MaxSeconds); }

    /// <summary>フィルターのディケイ（秒）</summary>
    public double FilterDecay { get => _patch.FilterDecay; set => Update(value, static p => p.FilterDecay, static (p, v) => p.FilterDecay = v); }

    /// <summary>フィルターのディケイ（つまみの位置）</summary>
    public double FilterDecayKnob { get => ToKnob(FilterDecay, MinSeconds, MaxSeconds); set => FilterDecay = FromKnob(value, MinSeconds, MaxSeconds); }

    /// <summary>フィルターのサステイン（0～1）</summary>
    public double FilterSustain { get => _patch.FilterSustain; set => Update(value, static p => p.FilterSustain, static (p, v) => p.FilterSustain = v); }

    /// <summary>フィルターのリリース（秒）</summary>
    public double FilterRelease { get => _patch.FilterRelease; set => Update(value, static p => p.FilterRelease, static (p, v) => p.FilterRelease = v); }

    /// <summary>フィルターのリリース（つまみの位置）</summary>
    public double FilterReleaseKnob { get => ToKnob(FilterRelease, MinSeconds, MaxSeconds); set => FilterRelease = FromKnob(value, MinSeconds, MaxSeconds); }

    /// <summary>LFO の波形</summary>
    public LfoWaveform LfoWaveform { get => _patch.LfoWaveform; set => Update(value, static p => p.LfoWaveform, static (p, v) => p.LfoWaveform = v); }

    /// <summary>LFO の速さ (Hz)</summary>
    public double LfoRate { get => _patch.LfoRate; set => Update(value, static p => p.LfoRate, static (p, v) => p.LfoRate = v); }

    /// <summary>LFO の速さ（つまみの位置）</summary>
    public double LfoRateKnob { get => ToKnob(LfoRate, MinLfoRate, MaxLfoRate); set => LfoRate = FromKnob(value, MinLfoRate, MaxLfoRate); }

    /// <summary>LFO の適用先</summary>
    public LfoTarget LfoTarget { get => _patch.LfoTarget; set => Update(value, static p => p.LfoTarget, static (p, v) => p.LfoTarget = v); }

    /// <summary>LFO の深さ（0～1）</summary>
    public double LfoDepth { get => _patch.LfoDepth; set => Update(value, static p => p.LfoDepth, static (p, v) => p.LfoDepth = v); }

    /// <summary>発音方式</summary>
    public VoiceMode VoiceMode { get => _patch.VoiceMode; set => Update(value, static p => p.VoiceMode, static (p, v) => p.VoiceMode = v); }

    /// <summary>ポルタメント（秒）</summary>
    public double Portamento { get => _patch.Portamento; set => Update(value, static p => p.Portamento, static (p, v) => p.Portamento = v); }

    /// <summary>ピッチベンドの幅（半音）</summary>
    public int PitchBendRange { get => _patch.PitchBendRange; set => Update(value, static p => p.PitchBendRange, static (p, v) => p.PitchBendRange = v); }

    /// <summary>マスター音量（0～1）</summary>
    public double MasterVolume { get => _patch.MasterVolume; set => Update(value, static p => p.MasterVolume, static (p, v) => p.MasterVolume = v); }

    /// <summary>アルペジエーターを使うか</summary>
    public bool ArpEnabled { get => _patch.ArpEnabled; set => Update(value, static p => p.ArpEnabled, static (p, v) => p.ArpEnabled = v); }

    /// <summary>アルペジエーターの並び順</summary>
    public ArpMode ArpMode { get => _patch.ArpMode; set => Update(value, static p => p.ArpMode, static (p, v) => p.ArpMode = v); }

    /// <summary>アルペジエーターのテンポ (BPM)</summary>
    public double ArpTempo { get => _patch.ArpTempo; set => Update(value, static p => p.ArpTempo, static (p, v) => p.ArpTempo = v); }

    /// <summary>アルペジエーターの音符（1拍あたりの音の数）</summary>
    public int ArpStepsPerBeat { get => _patch.ArpStepsPerBeat; set => Update(value, static p => p.ArpStepsPerBeat, static (p, v) => p.ArpStepsPerBeat = v); }

    /// <summary>アルペジエーターのオクターブ範囲</summary>
    public int ArpOctaves { get => _patch.ArpOctaves; set => Update(value, static p => p.ArpOctaves, static (p, v) => p.ArpOctaves = v); }

    /// <summary>アルペジエーターのゲート（0.1～1）</summary>
    public double ArpGate { get => _patch.ArpGate; set => Update(value, static p => p.ArpGate, static (p, v) => p.ArpGate = v); }

    /// <summary>コーラスを使うか</summary>
    public bool ChorusEnabled { get => _patch.ChorusEnabled; set => Update(value, static p => p.ChorusEnabled, static (p, v) => p.ChorusEnabled = v); }

    /// <summary>コーラスの速さ (Hz)</summary>
    public double ChorusRate { get => _patch.ChorusRate; set => Update(value, static p => p.ChorusRate, static (p, v) => p.ChorusRate = v); }

    /// <summary>コーラスの深さ (ms)</summary>
    public double ChorusDepth { get => _patch.ChorusDepth; set => Update(value, static p => p.ChorusDepth, static (p, v) => p.ChorusDepth = v); }

    /// <summary>コーラスのミックス (%)</summary>
    public double ChorusMix { get => _patch.ChorusMix; set => Update(value, static p => p.ChorusMix, static (p, v) => p.ChorusMix = v); }

    /// <summary>ディレイを使うか</summary>
    public bool DelayEnabled { get => _patch.DelayEnabled; set => Update(value, static p => p.DelayEnabled, static (p, v) => p.DelayEnabled = v); }

    /// <summary>ディレイの時間 (ms)</summary>
    public double DelayTime { get => _patch.DelayTime; set => Update(value, static p => p.DelayTime, static (p, v) => p.DelayTime = v); }

    /// <summary>ディレイのフィードバック (%)</summary>
    public double DelayFeedback { get => _patch.DelayFeedback; set => Update(value, static p => p.DelayFeedback, static (p, v) => p.DelayFeedback = v); }

    /// <summary>ディレイのミックス (%)</summary>
    public double DelayMix { get => _patch.DelayMix; set => Update(value, static p => p.DelayMix, static (p, v) => p.DelayMix = v); }

    /// <summary>リバーブを使うか</summary>
    public bool ReverbEnabled { get => _patch.ReverbEnabled; set => Update(value, static p => p.ReverbEnabled, static (p, v) => p.ReverbEnabled = v); }

    /// <summary>リバーブの部屋の大きさ (%)</summary>
    public double ReverbSize { get => _patch.ReverbSize; set => Update(value, static p => p.ReverbSize, static (p, v) => p.ReverbSize = v); }

    /// <summary>リバーブの残響時間（秒）</summary>
    public double ReverbDecay { get => _patch.ReverbDecay; set => Update(value, static p => p.ReverbDecay, static (p, v) => p.ReverbDecay = v); }

    /// <summary>リバーブのミックス (%)</summary>
    public double ReverbMix { get => _patch.ReverbMix; set => Update(value, static p => p.ReverbMix, static (p, v) => p.ReverbMix = v); }

    /// <summary>今の音色の複製</summary>
    public SynthPatch CurrentPatch => _patch.Clone();

    // ---- 操作 ----

    /// <summary>プリセットを読み込む。読めなければステータスバーで知らせて false。</summary>
    public bool LoadPreset(string name) => LoadPreset(name, record: true);

    /// <summary>プリセットを読み込む。<paramref name="record"/> が true なら「プリセットの読み込み」として履歴に積む。</summary>
    private bool LoadPreset(string name, bool record)
    {
        SynthPatch? patch = _presets.Find(name);
        if (patch is null)
        {
            _status.Report($"プリセット「{name}」を読めませんでした");
            RefreshPresetNames();
            return false;
        }

        SoundState before = CurrentSound;
        ApplySound(new SoundState(patch, name, false));
        if (record)
        {
            History.Record(new ValueChangeCommand<SoundState>($"プリセットの読み込み：{name}", ApplySound, before, CurrentSound));
        }

        return true;
    }

    /// <summary>
    /// 今の音色をプリセットとして保存する。同じ名前があれば上書きを確認する。
    /// </summary>
    /// <returns>保存した場合 true</returns>
    public bool SavePreset(string name)
    {
        PresetSaveResult result = _presets.Save(name, _patch, overwrite: false);
        if (result == PresetSaveResult.AlreadyExists)
        {
            if (!_dialogs.Confirm("プリセットの保存", $"「{name.Trim()}」はすでにあります。上書きしますか？"))
            {
                return false;
            }

            result = _presets.Save(name, _patch, overwrite: true);
        }

        switch (result)
        {
            case PresetSaveResult.Saved:
                string saved = PresetRepository.NormalizeName(name)!;
                RefreshPresetNames();
                _selectedPreset = saved;
                IsModified = false;
                _engine.SetPatch(_patch, saved);
                OnPropertyChanged(nameof(SelectedPreset));
                OnPropertyChanged(nameof(CanDeletePreset));
                DeletePresetCommand.RaiseCanExecuteChanged();
                _status.Report($"プリセット「{saved}」を保存しました");
                return true;
            case PresetSaveResult.InvalidName:
                _dialogs.ShowError("プリセットの保存", $"名前が正しくありません。1～{PresetRepository.MaxNameLength}文字で、\\ / : * ? \" < > | は使えません。");
                return false;
            case PresetSaveResult.BuiltInName:
                _dialogs.ShowError("プリセットの保存", "初期プリセットと同じ名前は使えません。別の名前にしてください。");
                return false;
            default:
                _dialogs.ShowError("プリセットの保存", "プリセットを保存できませんでした。");
                return false;
        }
    }

    /// <summary>画面の鍵盤・PC キーボードで音を鳴らす。</summary>
    public void PressKey(int note, float velocity = DefaultVelocity)
    {
        foreach (int n in StartKey(note, velocity))
        {
            SetPressed(n, true);
        }

        UpdateChordName(note);
    }

    /// <summary>画面の鍵盤・PC キーボードで音を止める。</summary>
    public void ReleaseKey(int note)
    {
        foreach (int n in StopKey(note))
        {
            SetPressed(n, false);
        }
    }

    /// <summary>
    /// PC キーボードの入力を処理する。シンセで使ったキーなら true。
    /// 鍵盤のほか、PageUp（Prior）／PageDown（Next）で前／次のプリセットへ切り替える（Issue #122）。
    /// </summary>
    public bool HandleKey(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (PresetStepOf(key) is int step)
        {
            if (key.IsDown && !key.IsRepeat)
            {
                StepPreset(step);
            }

            return true;
        }

        KeyAction action = _mapper.Handle(key);
        switch (action.Type)
        {
            case KeyActionType.NoteOn:
                PressKey(action.Note);
                return true;
            case KeyActionType.NoteOff:
                ReleaseKey(action.Note);
                return true;
            case KeyActionType.OctaveChanged:
                OnOctaveChanged();
                return true;
            case KeyActionType.Consumed:
                return true;
            default:
                return false;
        }
    }

    /// <summary>PC キーボードで押しているキーをすべて離す（タブを切り替えたとき）。</summary>
    public void ReleasePcKeys()
    {
        foreach (int note in _mapper.ReleaseAll())
        {
            ReleaseKey(note);
        }
    }

    /// <summary>
    /// MIDI キーボードからのメッセージを処理する（MIDI スレッドから呼ばれる）。
    /// 音源へはそのまま渡し、画面の更新は UI スレッドへ回す。チャンネルは問わない。
    /// </summary>
    public void HandleMidi(MidiMessage message)
    {
        switch (message.Type)
        {
            case MidiMessageType.NoteOn:
            {
                IReadOnlyList<int> started = StartKey(message.Data1, message.Data2 / 127f);
                _dispatcher.Post(() =>
                {
                    foreach (int n in started)
                    {
                        SetPressed(n, true);
                    }

                    UpdateChordName(message.Data1);
                });
                break;
            }

            case MidiMessageType.NoteOff:
            {
                IReadOnlyList<int> stopped = StopKey(message.Data1);
                _dispatcher.Post(() =>
                {
                    foreach (int n in stopped)
                    {
                        SetPressed(n, false);
                    }
                });
                break;
            }

            case MidiMessageType.ControlChange:
                Target.SetControl(message.Data1, message.Data2 / 127f);
                break;
            case MidiMessageType.PitchBend:
                // VST3 楽器はベンド幅をプラグイン側で決めるので、MIDI の標準の幅で送る
                ISynthesizer target = Target;
                target.SetPitchBend(message.Value14 / 8192f * (target is Vst3Instrument ? Vst3Instrument.PitchBendRange : _bendRange));
                break;
            default:
                // プログラムチェンジ：番号の順のプリセットに切り替える
                _dispatcher.Post(() => SelectPresetByIndex(message.Data1));
                break;
        }
    }

    /// <summary>
    /// 一覧の並びで前（step=-1）・次（step=+1）のプリセットへ切り替える。端では反対の端へ回る。
    /// 今のプリセットが一覧にないとき（消した直後など）は先頭から数える。
    /// </summary>
    public void StepPreset(int step)
    {
        int count = PresetNames.Count;
        if (count == 0)
        {
            return;
        }

        int current = PresetNames.IndexOf(_selectedPreset!);   // ないとき（null も）は -1
        int from = current < 0 ? (step > 0 ? -1 : 0) : current;
        SelectedPreset = PresetNames[(((from + step) % count) + count) % count];
    }

    // プリセット切り替えのキーなら、進む向き（-1 か +1）。それ以外は null（修飾キー付きはシェルのショートカット用に残す）
    private static int? PresetStepOf(KeyInput key)
    {
        if (key.Ctrl || key.Alt || key.Shift)
        {
            return null;
        }

        return key.Key switch
        {
            "Prior" => -1,
            "Next" => +1,
            _ => null,
        };
    }

    /// <summary>番号（0 から）でプリセットを選ぶ。範囲外なら何もしない。</summary>
    public void SelectPresetByIndex(int index)
    {
        if (index >= 0 && index < PresetNames.Count)
        {
            SelectedPreset = PresetNames[index];
        }
    }

    /// <summary>MIDI の接続状態の表示を更新する。</summary>
    public void UpdateMidiStatus()
    {
        string? device = _midi.CurrentDevice;
        MidiStatus = device is null ? "MIDI: 未接続" : $"MIDI: 接続中（{device}）";
        OnPropertyChanged(nameof(IsMidiConnected));
    }

    /// <summary>オシロスコープの表示を更新する（画面のタイマーから呼ぶ）。</summary>
    public void UpdateScope()
    {
        var samples = new float[ScopeDisplayLength];
        _engine.CopyScope(samples);
        ScopeSamples = samples;
    }

    /// <summary>保存用の設定を作る。</summary>
    public SynthSettings CreateSettings() => new()
    {
        PresetName = _selectedPreset,
        Octave = Octave,
        PatchJson = PatchSerializer.ToJson(_patch),
        Vst3Instrument = Plugin?.CreateSettings(),
        IsModified = IsModified,
        ChordEnabled = ChordEnabled,
        ChordSymbol = ChordType.Symbol,
        ChordInversion = ChordInversion,
    };

    private static double ToKnob(double value, double min, double max) => ParamScale.ToKnob(value, min, max);

    private static double FromKnob(double position, double min, double max) => ParamScale.FromKnob(position, min, max);

    /// <summary>音色の値を1つ変え、音源へ送る。</summary>
    private void Update<T>(T value, Func<SynthPatch, T> get, Action<SynthPatch, T> set, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(get(_patch), value))
        {
            return;
        }

        SoundState before = CurrentSound;
        SynthPatch next = _patch.Clone();
        set(next, value);
        _patch = next.Normalize();
        _bendRange = _patch.PitchBendRange;
        _engine.SetPatch(_patch);
        IsModified = true;
        OnPropertyChanged(name);
        OnPropertyChanged(name + "Knob");

        // つまみのドラッグで続けて変えた同じ値は1つの操作にまとめる
        History.Record(new ValueChangeCommand<SoundState>("音色の変更", ApplySound, before, CurrentSound, name));
    }

    /// <summary>音色とプリセット名の組（元に戻す単位）</summary>
    private readonly record struct SoundState(SynthPatch Patch, string Preset, bool Modified);

    private SoundState CurrentSound => new(_patch, _selectedPreset, _isModified);

    /// <summary>音色とプリセット名をまとめて反映し、すべての表示を更新する。</summary>
    private void ApplySound(SoundState state)
    {
        _patch = state.Patch;
        _selectedPreset = state.Preset;
        _bendRange = state.Patch.PitchBendRange;
        _isModified = state.Modified;
        _engine.SetPatch(_patch, state.Preset);
        OnPropertyChanged(string.Empty);
        DeletePresetCommand.RaiseCanExecuteChanged();
    }

    private void AskAndSavePreset()
    {
        string? name = PresetNamePrompt?.Invoke(_selectedPreset);
        if (name is not null)
        {
            SavePreset(name);
        }
    }

    private void DeletePreset()
    {
        // コマンドの実行可否（CanDeletePreset）で、利用者のプリセットを選んでいることは保証される
        string name = _selectedPreset;
        if (!_dialogs.Confirm("プリセットの削除", $"「{name}」を削除しますか？"))
        {
            return;
        }

        if (_presets.Delete(name))
        {
            RefreshPresetNames();
            // 消したプリセットへは戻せないので、この読み込みは履歴に積まない
            LoadPreset(BuiltInPresets.DefaultName, record: false);
            _status.Report($"プリセット「{name}」を削除しました");
        }
        else
        {
            _dialogs.ShowError("プリセットの削除", "プリセットを削除できませんでした。");
            RefreshPresetNames();
        }
    }

    private void RefreshPresetNames()
    {
        _presets.Refresh();
        PresetNames.Clear();
        foreach (string n in _presets.Names)
        {
            PresetNames.Add(n);
        }

        OnPropertyChanged(nameof(SelectedPreset));
    }

    private void OnOctaveChanged()
    {
        OnPropertyChanged(nameof(Octave));
        OnPropertyChanged(nameof(KeyboardLowestNote));
        OctaveUpCommand.RaiseCanExecuteChanged();
        OctaveDownCommand.RaiseCanExecuteChanged();
    }

    /// <summary>鍵盤（コード演奏ならその構成音）を鳴らす。新しく鳴らした音を返す。</summary>
    private IReadOnlyList<int> StartKey(int key, float velocity)
    {
        IReadOnlyList<int> notes = _chords.Press(key);
        ISynthesizer target = Target;
        foreach (int n in notes)
        {
            target.NoteOn(n, velocity);
            Capture.Phrases.NoteOn(n, velocity);
        }

        return notes;
    }

    /// <summary>鍵盤（コード演奏ならその構成音）を止める。止めた音を返す。</summary>
    private IReadOnlyList<int> StopKey(int key)
    {
        IReadOnlyList<int> notes = _chords.Release(key);
        ISynthesizer target = Target;
        foreach (int n in notes)
        {
            target.NoteOff(n);
            Capture.Phrases.NoteOff(n);
        }

        return notes;
    }

    /// <summary>
    /// 楽器を切り替えた：内蔵シンセで鳴っている音を止める（前の VST3 楽器は閉じてある）。
    /// 押したままのキーは、離したときに新しい楽器へノートオフが届くだけなので害はない。
    /// </summary>
    private void OnInstrumentChanged() => _engine.AllNotesOff();

    private void UpdateChordName(int key)
    {
        CurrentChordName = _chords.Enabled ? ChordPlayer.ChordName(key, _chords.Type, _chords.Inversion) : string.Empty;
    }

    /// <summary>
    /// 押された表示を変える。ChordPlayer が音ごとに押している数を数えているため、
    /// ここへは「新しく鳴らした音」「止めた音」だけが来る。
    /// </summary>
    private void SetPressed(int note, bool pressed)
    {
        if (pressed)
        {
            _pressed.Add(note);
        }
        else
        {
            _pressed.Remove(note);
        }

        PressedNotes = _pressed.ToArray();
    }
}
