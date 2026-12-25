using System.Collections.ObjectModel;
using System.Globalization;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Recorder.Library;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.Processing;
using MusicSoftware.Recorder.Recording;
using MusicSoftware.Recorder.Tuning;
using NAudio.Wave;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Recorder.ViewModels;

/// <summary>
/// 録音・エフェクト画面（M-04）の ViewModel。
/// 入力デバイス・形式の選択、録音、モニター、チューナー、エフェクトチェーン、プリセット、録音一覧、ファイルへのエフェクト適用を扱う。
/// </summary>
public sealed class RecorderViewModel : ObservableObject, IDisposable
{
    /// <summary>入力を止めているときのレベル表示</summary>
    private const string NoLevelText = "-- dB";

    private readonly ModeContext _context;
    private readonly RecorderPlatform _platform;
    private readonly RecorderSettings _settings;
    private readonly RecordingSession _session;
    private readonly RecordingLibrary _library;
    private readonly EffectPresetStore _presets;
    private readonly FileEffectProcessor _processor;
    private readonly LevelAccumulator _levels = new();
    private readonly PeakHoldMeter _leftPeak = new();
    private readonly PeakHoldMeter _rightPeak = new();
    private readonly InputLevelCheck _inputCheck = new();
    private readonly Tuner _tuner;
    private readonly EffectChain _chain = new();

    private InputDeviceOption? _selectedDevice;
    private int _selectedSampleRate;
    private int _selectedBitDepth;
    private int _selectedChannels;
    private double _leftLevel;
    private double _rightLevel;
    private string _levelText = NoLevelText;
    private double _leftPeakLevel;
    private double _rightPeakLevel;
    private string _inputCheckText = "";
    private bool _clippedWhileRecording;
    private RecordingSpaceMonitor? _spaceMonitor;
    private RecordingState _state = RecordingState.Stopped;
    private string _elapsedText = "00:00:00";
    private bool _isMonitorOn;
    private volatile MonitorBuffer? _monitorBuffer;
    private IDisposable? _monitorHandle;
    private volatile bool _tunerEnabled;
    private volatile bool _previewWithEffects;
    private string _tunerText = "—";
    private EffectViewModel? _selectedEffect;
    private EffectTypeInfo? _selectedEffectType;
    private Vst3PluginInfo? _selectedVst3Plugin;
    private bool _vst3Scanned;
    private string? _selectedPreset;
    private string _presetName = "";
    private RecordingItemViewModel? _selectedRecording;
    private string _renameText = "";
    private IDisposable? _previewHandle;
    private IAudioFile? _previewFile;
    private bool _isProcessing;
    private double _processingProgress;
    private string _processingText = "";
    private CancellationTokenSource? _processingCts;
    private bool _isActive;
    private bool _isTakeMode;
    private bool _disposed;
    private RecordingClickSettings? _clickSettings;
    private int _clickRate;
    private volatile bool _countingIn;
    private int _countInBeatPosted = -1;
    private string? _countInText;

    /// <summary>作成する。</summary>
    public RecorderViewModel(ModeContext context, RecorderPlatform platform)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
        _settings = context.Settings.Load<RecorderSettings>(ModeIds.Recorder);

        RecordingFormat format = _settings.GetFormat();
        _selectedSampleRate = format.SampleRate;
        _selectedBitDepth = format.BitDepth;
        _selectedChannels = format.Channels;
        _tunerEnabled = _settings.TunerEnabled;
        _previewWithEffects = _settings.PreviewWithEffects;

        _session = new RecordingSession(platform.FileSystem);
        _session.WriteFailed += OnWriteFailed;
        string folder = string.IsNullOrWhiteSpace(_settings.RecordingFolder) ? platform.DefaultRecordingFolder : _settings.RecordingFolder;
        _library = new RecordingLibrary(platform.FileSystem, platform.RecycleBin, platform.FileOpener.TryGetDuration, folder);
        _presets = new EffectPresetStore(platform.FileSystem, platform.PresetFolder);
        _processor = new FileEffectProcessor(platform.FileOpener, platform.FileSystem, platform.Vst3Host);
        _tuner = new Tuner(platform.TunerScheduler);
        _tuner.ReadingAvailable += OnTunerReading;

        _chain.Changed += (_, _) => RebuildEffects();
        History.Applied += (_, _) => RefreshEffectValues();
        _chain.ReplaceAll(EffectChainSerializer.CreateEffects(_settings.Effects ?? EffectChainSerializer.DefaultStates(), platform.Vst3Host));

        _context.AudioInput.DataAvailable += OnInputData;
        _context.AudioInput.Stopped += OnInputStopped;
        TakeComp = new TakeCompViewModel(context, platform, new TakeCompHost(this));
        Click = new RecordingClickViewModel(context);

        RecordCommand = new RelayCommand(Record, () => _state != RecordingState.Recording && !TakeComp.IsLoopRecording);
        PauseCommand = new RelayCommand(Pause, () => _state == RecordingState.Recording && !_countingIn);
        StopCommand = new RelayCommand(() => RunSafe(StopRecordingAsync), () => _state != RecordingState.Stopped);
        ToggleMonitorCommand = new RelayCommand(ToggleMonitor);
        RefreshDevicesCommand = new RelayCommand(RefreshDevices);
        AddEffectCommand = new RelayCommand(AddEffect, () => _selectedEffectType is not null);
        RemoveEffectCommand = new RelayCommand(p => RemoveEffect((EffectViewModel)p!), p => p is EffectViewModel);
        MoveEffectUpCommand = new RelayCommand(p => MoveEffect((EffectViewModel)p!, -1), p => p is EffectViewModel);
        MoveEffectDownCommand = new RelayCommand(p => MoveEffect((EffectViewModel)p!, +1), p => p is EffectViewModel);
        AddVst3Command = new RelayCommand(AddVst3, () => _selectedVst3Plugin is not null);
        RescanVst3Command = new RelayCommand(() => RescanVst3(true), () => IsVst3Available);
        OpenPluginEditorCommand = new RelayCommand(p => OpenPluginEditor((EffectViewModel)p!), p => p is EffectViewModel { IsPlugin: true });
        SavePresetCommand = new RelayCommand(SavePreset);
        LoadPresetCommand = new RelayCommand(LoadPreset, () => _selectedPreset is not null);
        DeletePresetCommand = new RelayCommand(DeletePreset, () => _selectedPreset is not null && !BuiltInPresets.IsBuiltIn(_selectedPreset));
        ChangeFolderCommand = new RelayCommand(ChangeFolder, () => _state == RecordingState.Stopped && !TakeComp.IsLoopRecording);
        RefreshRecordingsCommand = new RelayCommand(RefreshRecordings);
        PlayRecordingCommand = new RelayCommand(TogglePreview, () => IsPreviewPlaying || _selectedRecording is not null);
        RenameRecordingCommand = new RelayCommand(RenameRecording, () => _selectedRecording is not null);
        DeleteRecordingCommand = new RelayCommand(DeleteRecording, () => _selectedRecording is not null);
        ConvertToMp3Command = new RelayCommand(() => RunSafe(ConvertToMp3Async), CanConvertToMp3);
        EditRecordingCommand = new RelayCommand(EditRecording, () => _selectedRecording is not null && _context.AudioSend.CanSendTo(ModeIds.AudioEdit));
        ApplyEffectsToFileCommand = new RelayCommand(() => RunSafe(ApplyEffectsToFileAsync), () => !_isProcessing);
        CancelProcessingCommand = new RelayCommand(CancelProcessing, () => _isProcessing);

        RefreshPresets();
    }

    // ───────────── テイク録音（ループ録音・コンピング） ─────────────

    /// <summary>テイク録音（ループ録音・テイクフォルダ・コンピング）</summary>
    public TakeCompViewModel TakeComp { get; }

    /// <summary>通常録音のメトロノーム・カウントイン・テンポ（Issue #178）</summary>
    public RecordingClickViewModel Click { get; }

    /// <summary>カウントイン中か（ファイルにはまだ書いていない）</summary>
    public bool IsCountingIn => _countingIn;

    /// <summary>「テイク録音」を表示しているか（false なら通常の録音）</summary>
    public bool IsTakeMode
    {
        get => _isTakeMode;
        set
        {
            if (SetProperty(ref _isTakeMode, value) && value)
            {
                TakeComp.RefreshFolders();
            }
        }
    }

    // ───────────── 入力デバイスと形式 ─────────────

    /// <summary>入力デバイスの一覧（先頭は「既定のデバイス」）</summary>
    public ObservableCollection<InputDeviceOption> Devices { get; } = new();

    /// <summary>選んでいる入力デバイス</summary>
    public InputDeviceOption? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (value is null || !SetProperty(ref _selectedDevice, value))
            {
                return;
            }

            if (_settings.DeviceId != value.Id)
            {
                _settings.DeviceId = value.Id;
                RestartInputIfRunning();
            }
        }
    }

    /// <summary>選べるサンプリング周波数</summary>
    public IReadOnlyList<int> SampleRates => RecordingFormat.SampleRates;

    /// <summary>選べるビット数</summary>
    public IReadOnlyList<int> BitDepths => RecordingFormat.BitDepths;

    /// <summary>選べるチャンネル数</summary>
    public IReadOnlyList<ChannelOption> ChannelOptions { get; } = new[] { new ChannelOption(1, "モノラル"), new ChannelOption(2, "ステレオ") };

    /// <summary>サンプリング周波数（録音中は変えられない）</summary>
    public int SelectedSampleRate
    {
        get => _selectedSampleRate;
        set
        {
            if (!CanChangeFormat || !RecordingFormat.SampleRates.Contains(value) || !SetProperty(ref _selectedSampleRate, value))
            {
                return;
            }

            _settings.SampleRate = value;
            RestartInputIfRunning();
        }
    }

    /// <summary>ビット数（録音中は変えられない）</summary>
    public int SelectedBitDepth
    {
        get => _selectedBitDepth;
        set
        {
            if (!CanChangeFormat || !RecordingFormat.BitDepths.Contains(value) || !SetProperty(ref _selectedBitDepth, value))
            {
                return;
            }

            _settings.BitDepth = value;
        }
    }

    /// <summary>チャンネル数（録音中は変えられない）</summary>
    public int SelectedChannels
    {
        get => _selectedChannels;
        set
        {
            if (!CanChangeFormat || !RecordingFormat.ChannelCounts.Contains(value) || !SetProperty(ref _selectedChannels, value))
            {
                return;
            }

            _settings.Channels = value;
            RestartInputIfRunning();
        }
    }

    /// <summary>デバイスと形式を変えられるか（停止中のみ）</summary>
    public bool CanChangeFormat => _state == RecordingState.Stopped && !TakeComp.IsLoopRecording;

    /// <summary>入力デバイスが動いているか</summary>
    public bool IsInputRunning => _context.AudioInput.IsRunning;

    // ───────────── レベルメーター ─────────────

    /// <summary>左のレベル（0～1）</summary>
    public double LeftLevel
    {
        get => _leftLevel;
        private set => SetProperty(ref _leftLevel, value);
    }

    /// <summary>右のレベル（0～1）</summary>
    public double RightLevel
    {
        get => _rightLevel;
        private set => SetProperty(ref _rightLevel, value);
    }

    /// <summary>レベルの表示（例「L -12 dB（最大 -3） / R -14 dB（最大 -5）」。最大は保持しているピーク）</summary>
    public string LevelText
    {
        get => _levelText;
        private set => SetProperty(ref _levelText, value);
    }

    /// <summary>左の保持しているピーク（0～1。メーターの細い線）</summary>
    public double LeftPeakLevel
    {
        get => _leftPeakLevel;
        private set => SetProperty(ref _leftPeakLevel, value);
    }

    /// <summary>右の保持しているピーク（0～1）</summary>
    public double RightPeakLevel
    {
        get => _rightPeakLevel;
        private set => SetProperty(ref _rightPeakLevel, value);
    }

    /// <summary>左の音割れの印が点いているか。false を入れると印を消す（メーターを押したとき）。true は入れても変えない</summary>
    public bool LeftClipped
    {
        get => _leftPeak.IsClipped;
        set => ClearClipIf(!value, _leftPeak, nameof(LeftClipped));
    }

    /// <summary>右の音割れの印が点いているか（入れ方は <see cref="LeftClipped"/> と同じ）</summary>
    public bool RightClipped
    {
        get => _rightPeak.IsClipped;
        set => ClearClipIf(!value, _rightPeak, nameof(RightClipped));
    }

    /// <summary>録音前の入力の大きさの判定（録音していないあいだ入力が動いているときだけ。それ以外は空）</summary>
    public string InputCheckText
    {
        get => _inputCheckText;
        private set => SetProperty(ref _inputCheckText, value);
    }

    /// <summary>録音前の入力の大きさの判定の結果</summary>
    public InputLevelVerdict InputCheckVerdict => _inputCheck.Verdict;

    /// <summary>音が割れたときにステータスバーへ出す文</summary>
    public const string ClipWarningText = "音が割れました。大きすぎます。マイクやオーディオインターフェースの音量を下げてください。";

    /// <summary>レベルの表示を作る（今のピークと保持しているピーク、dB は整数に丸める）。</summary>
    public static string FormatLevel(float leftDb, float rightDb, float leftPeakDb, float rightPeakDb) =>
        string.Create(CultureInfo.InvariantCulture, $"L {leftDb:0} dB（最大 {leftPeakDb:0}） / R {rightDb:0} dB（最大 {rightPeakDb:0}）");

    private void ClearClipIf(bool clear, PeakHoldMeter meter, string propertyName)
    {
        if (clear && meter.IsClipped)
        {
            meter.ClearClip();
            OnPropertyChanged(propertyName);
        }
    }

    /// <summary>
    /// 一定間隔で届いた左右のピークでメーター・ピーク保持・音割れの印・入力の判定を更新する（UI スレッド）。
    /// </summary>
    /// <param name="left">左のピーク（dB）</param>
    /// <param name="right">右のピーク（dB）</param>
    /// <param name="seconds">前回からの秒数</param>
    private void UpdateLevels(float left, float right, double seconds)
    {
        LeftLevel = LevelMeter.ToRatio(left);
        RightLevel = LevelMeter.ToRatio(right);
        bool leftNew = _leftPeak.Update(left, seconds);
        bool rightNew = _rightPeak.Update(right, seconds);
        LeftPeakLevel = _leftPeak.PeakRatio;
        RightPeakLevel = _rightPeak.PeakRatio;
        LevelText = FormatLevel(left, right, _leftPeak.PeakDb, _rightPeak.PeakDb);
        if (leftNew)
        {
            OnPropertyChanged(nameof(LeftClipped));
        }

        if (rightNew)
        {
            OnPropertyChanged(nameof(RightClipped));
        }

        float louder = Math.Max(left, right);
        if (_state == RecordingState.Recording && louder >= PeakHoldMeter.ClipDb)
        {
            _clippedWhileRecording = true;
        }

        if (leftNew || rightNew)
        {
            _context.Status.Report(ClipWarningText);
        }

        if (_state == RecordingState.Stopped && !TakeComp.IsLoopRecording)
        {
            _inputCheck.Add(louder, seconds);
            InputCheckText = InputLevelCheck.TextOf(_inputCheck.Verdict);
        }
        else
        {
            _inputCheck.Reset();
            InputCheckText = "";
        }

        OnPropertyChanged(nameof(InputCheckVerdict));
    }

    // ───────────── 録音 ─────────────

    /// <summary>録音の状態</summary>
    public RecordingState State
    {
        get => _state;
        private set
        {
            // 呼ばれるのは状態が変わるときだけ
            _state = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanChangeFormat));
            OnPropertyChanged(nameof(IsRecording));
            OnPropertyChanged(nameof(IsPaused));
            OnPropertyChanged(nameof(StateText));
            Click.SetBusy(value != RecordingState.Stopped);
            RaiseAllCanExecuteChanged();
        }
    }

    /// <summary>録音中か</summary>
    public bool IsRecording => _state == RecordingState.Recording;

    /// <summary>一時停止中か</summary>
    public bool IsPaused => _state == RecordingState.Paused;

    /// <summary>状態の表示</summary>
    public string StateText => _countInText ?? _state switch
    {
        RecordingState.Recording => "録音中",
        RecordingState.Paused => "一時停止中",
        _ => "停止中",
    };

    /// <summary>録音時間の表示（時:分:秒）</summary>
    public string ElapsedText
    {
        get => _elapsedText;
        private set => SetProperty(ref _elapsedText, value);
    }

    /// <summary>今録音しているファイル（停止後は最後のファイル）</summary>
    public string? CurrentFilePath => _session.FilePath;

    /// <summary>録音（停止中なら開始、一時停止中なら再開）</summary>
    public RelayCommand RecordCommand { get; }

    /// <summary>一時停止</summary>
    public RelayCommand PauseCommand { get; }

    /// <summary>停止して保存</summary>
    public RelayCommand StopCommand { get; }

    /// <summary>入力デバイスの一覧を取り直す</summary>
    public RelayCommand RefreshDevicesCommand { get; }

    // ───────────── モニター・チューナー ─────────────

    /// <summary>モニター（入力をエフェクトつきで聞く）が ON か</summary>
    public bool IsMonitorOn
    {
        get => _isMonitorOn;
        private set
        {
            if (SetProperty(ref _isMonitorOn, value))
            {
                OnPropertyChanged(nameof(MonitorText));
            }
        }
    }

    /// <summary>モニターボタンの表示</summary>
    public string MonitorText => _isMonitorOn ? "モニター ON" : "モニター OFF";

    /// <summary>モニターの ON/OFF</summary>
    public RelayCommand ToggleMonitorCommand { get; }

    /// <summary>チューナーを使うか</summary>
    public bool TunerEnabled
    {
        get => _tunerEnabled;
        set
        {
            if (_tunerEnabled == value)
            {
                return;
            }

            _tunerEnabled = value;
            _settings.TunerEnabled = value;
            OnPropertyChanged();
            TunerText = "—";
        }
    }

    /// <summary>チューナーの表示（例「A4 +3¢（441.2 Hz）」、検出できないときは「—」）</summary>
    public string TunerText
    {
        get => _tunerText;
        private set => SetProperty(ref _tunerText, value);
    }

    // ───────────── エフェクトチェーン ─────────────

    /// <summary>エフェクトチェーン（モニターで使う）</summary>
    public EffectChain Chain => _chain;

    /// <summary>並び順のエフェクト</summary>
    public ObservableCollection<EffectViewModel> Effects { get; } = new();

    /// <summary>
    /// エフェクトチェーンの変更履歴（追加・削除・並べ替え・ON/OFF・つまみ・プリセットの読み込み）。
    /// 録音そのもの、録音ファイルの名前変更・削除（ごみ箱へ）、プリセットのファイル保存・削除は積まない。
    /// </summary>
    public UndoHistory History { get; } = new();

    /// <summary>選んでいるエフェクト</summary>
    public EffectViewModel? SelectedEffect
    {
        get => _selectedEffect;
        set => SetProperty(ref _selectedEffect, value);
    }

    /// <summary>追加できるエフェクトの種類</summary>
    public IReadOnlyList<EffectTypeInfo> EffectTypes => EffectFactory.Types;

    /// <summary>追加するエフェクトの種類</summary>
    public EffectTypeInfo? SelectedEffectType
    {
        get => _selectedEffectType;
        set
        {
            if (SetProperty(ref _selectedEffectType, value))
            {
                AddEffectCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>エフェクトを追加</summary>
    public RelayCommand AddEffectCommand { get; }

    /// <summary>エフェクトを削除（引数は EffectViewModel）</summary>
    public RelayCommand RemoveEffectCommand { get; }

    /// <summary>エフェクトを上へ（引数は EffectViewModel）</summary>
    public RelayCommand MoveEffectUpCommand { get; }

    /// <summary>エフェクトを下へ（引数は EffectViewModel）</summary>
    public RelayCommand MoveEffectDownCommand { get; }

    // ───────────── VST3 プラグイン ─────────────

    /// <summary>この環境で VST3 プラグインを使えるか（Windows のみ）</summary>
    public bool IsVst3Available => _platform.Vst3Host.IsAvailable;

    /// <summary>インストールされている VST3 プラグイン</summary>
    public ObservableCollection<Vst3PluginInfo> Vst3Plugins { get; } = new();

    /// <summary>追加する VST3 プラグイン</summary>
    public Vst3PluginInfo? SelectedVst3Plugin
    {
        get => _selectedVst3Plugin;
        set
        {
            if (SetProperty(ref _selectedVst3Plugin, value))
            {
                AddVst3Command.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>選んだ VST3 プラグインをチェーンの末尾に追加</summary>
    public RelayCommand AddVst3Command { get; }

    /// <summary>VST3 プラグインを探し直す</summary>
    public RelayCommand RescanVst3Command { get; }

    /// <summary>プラグインの画面を開く（引数は VST3 の EffectViewModel）</summary>
    public RelayCommand OpenPluginEditorCommand { get; }

    // ───────────── プリセット ─────────────

    /// <summary>保存されているプリセット</summary>
    public ObservableCollection<string> Presets { get; } = new();

    /// <summary>選んでいるプリセット</summary>
    public string? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (SetProperty(ref _selectedPreset, value))
            {
                if (value is not null)
                {
                    PresetName = value;
                }

                LoadPresetCommand.RaiseCanExecuteChanged();
                DeletePresetCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>保存するプリセットの名前（D-03 の代わりに画面の入力欄を使う）</summary>
    public string PresetName
    {
        get => _presetName;
        set => SetProperty(ref _presetName, value ?? "");
    }

    /// <summary>プリセットを保存</summary>
    public RelayCommand SavePresetCommand { get; }

    /// <summary>プリセットを読み込む</summary>
    public RelayCommand LoadPresetCommand { get; }

    /// <summary>プリセットを削除</summary>
    public RelayCommand DeletePresetCommand { get; }

    // ───────────── 録音一覧 ─────────────

    /// <summary>録音フォルダ</summary>
    public string RecordingFolder => _library.Folder;

    /// <summary>録音一覧</summary>
    public ObservableCollection<RecordingItemViewModel> Recordings { get; } = new();

    /// <summary>選んでいる録音</summary>
    public RecordingItemViewModel? SelectedRecording
    {
        get => _selectedRecording;
        set
        {
            if (SetProperty(ref _selectedRecording, value))
            {
                RenameText = value is null ? "" : Path.GetFileNameWithoutExtension(value.FileName);
                RaiseAllCanExecuteChanged();
            }
        }
    }

    /// <summary>新しい名前の入力欄</summary>
    public string RenameText
    {
        get => _renameText;
        set => SetProperty(ref _renameText, value ?? "");
    }

    /// <summary>試聴中か</summary>
    public bool IsPreviewPlaying => _previewHandle is not null;

    /// <summary>試聴にエフェクトをかけるか（録音ファイルそのものは変えない。試聴中に切り替えてもすぐ反映される）</summary>
    public bool PreviewWithEffects
    {
        get => _previewWithEffects;
        set
        {
            if (_previewWithEffects == value)
            {
                return;
            }

            _previewWithEffects = value;
            _settings.PreviewWithEffects = value;
            OnPropertyChanged();
        }
    }

    /// <summary>MP3 変換が使えるか</summary>
    public bool IsMp3Available => _platform.Mp3Encoder.IsAvailable;

    /// <summary>録音フォルダを変える（D-01）</summary>
    public RelayCommand ChangeFolderCommand { get; }

    /// <summary>一覧を取り直す</summary>
    public RelayCommand RefreshRecordingsCommand { get; }

    /// <summary>試聴の開始／停止</summary>
    public RelayCommand PlayRecordingCommand { get; }

    /// <summary>名前を変える</summary>
    public RelayCommand RenameRecordingCommand { get; }

    /// <summary>ごみ箱へ移動（D-02 で確認）</summary>
    public RelayCommand DeleteRecordingCommand { get; }

    /// <summary>MP3 に変換</summary>
    public RelayCommand ConvertToMp3Command { get; }

    /// <summary>選んでいる録音をオーディオ編集の「切り貼り」ページで開く（Issue #170）</summary>
    public RelayCommand EditRecordingCommand { get; }

    // ───────────── ファイルへのエフェクト適用・MP3 変換の進捗 ─────────────

    /// <summary>ファイルにエフェクトをかける（D-01 → D-01 → D-05）</summary>
    public RelayCommand ApplyEffectsToFileCommand { get; }

    /// <summary>処理を中止</summary>
    public RelayCommand CancelProcessingCommand { get; }

    /// <summary>処理中か（エフェクト適用・MP3 変換）</summary>
    public bool IsProcessing
    {
        get => _isProcessing;
        private set
        {
            // 呼ばれるのは true ⇔ false が変わるときだけ
            _isProcessing = value;
            OnPropertyChanged();
            RaiseAllCanExecuteChanged();
        }
    }

    /// <summary>進み具合（0～100）</summary>
    public double ProcessingProgress
    {
        get => _processingProgress;
        private set => SetProperty(ref _processingProgress, value);
    }

    /// <summary>処理の説明</summary>
    public string ProcessingText
    {
        get => _processingText;
        private set => SetProperty(ref _processingText, value);
    }

    // ───────────── モードの切替 ─────────────

    /// <summary>タブが表示された：デバイス一覧と録音一覧を取り直し、メーターのために入力を開く。</summary>
    public void Activate()
    {
        _isActive = true;
        RefreshDevices();
        RefreshRecordings();
        EnsureInput();
        if (!_vst3Scanned)
        {
            RescanVst3(false);
        }
    }

    /// <summary>別のタブへ：録音中・モニター中でなければ入力を止める。</summary>
    public void Deactivate()
    {
        _isActive = false;
        StopInputIfIdle();
    }

    /// <summary>終了してよいか。録音中・処理中なら確認する。</summary>
    public async Task<bool> CanCloseAsync()
    {
        if (_state != RecordingState.Stopped)
        {
            if (!_context.Dialogs.Confirm("録音中です", "録音を停止して保存し、終了しますか？"))
            {
                return false;
            }

            await StopRecordingAsync();
        }

        if (TakeComp.IsLoopRecording)
        {
            if (!_context.Dialogs.Confirm("ループ録音中です", "ループ録音を止めてテイクを保存し、終了しますか？"))
            {
                return false;
            }

            await TakeComp.StopLoopRecordingAsync();
        }

        if (_isProcessing)
        {
            if (!_context.Dialogs.Confirm("処理中です", "ファイルの処理を中止して終了しますか？"))
            {
                return false;
            }

            CancelProcessing();
        }

        return true;
    }

    /// <summary>設定を保存する。</summary>
    public void SaveState()
    {
        _settings.Effects = EffectChainSerializer.ToStates(_chain);
        _settings.RecordingFolder = _library.Folder;
        _context.Settings.Save(ModeIds.Recorder, _settings);
        TakeComp.SaveState();
        Click.SaveState();
    }

    /// <summary>
    /// キー入力（詳細設計書 2.9、Issue #122）。楽器を構えたまま操作できるよう、R で録音開始／停止、
    /// Space で一時停止／再開、T でチューナーのオン／オフをする。キーの付け替えと MIDI（フットスイッチなど）は
    /// キー割り当てで行い、ここへは「元のキー」で届く。文字入力欄にフォーカスがあるときは画面側でキーを渡さないので、
    /// 名前の入力中に録音が始まることはない。Ctrl・Alt 付きはシェルのショートカット用に残す。
    /// 押したときだけ動かし、押しっぱなしの繰り返しでは動かさない。離したときも処理済みとして返す
    /// （フォーカスのあるボタンが Space を離したときに押されないように）。
    /// </summary>
    /// <returns>処理した場合 true</returns>
    public bool HandleKey(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Ctrl || key.Alt)
        {
            return false;
        }

        Action? action = key.Key switch
        {
            "R" => ToggleRecordByKey,
            "Space" => TogglePauseByKey,
            "T" => ToggleTunerByKey,
            _ => null,
        };
        if (action is null)
        {
            return false;
        }

        if (key.IsDown && !key.IsRepeat)
        {
            action();
        }

        return true;
    }

    // R：ループ録音中ならループ録音を止める → 録音中・一時停止中なら停止して保存 →
    // テイク録音の画面ならループ録音を始める → それ以外は録音を始める
    private void ToggleRecordByKey()
    {
        if (TakeComp.IsLoopRecording)
        {
            TakeComp.StopCommand.Execute(null);
        }
        else if (_state != RecordingState.Stopped)
        {
            StopCommand.Execute(null);
        }
        else if (IsTakeMode)
        {
            if (TakeComp.StartCommand.CanExecute(null))
            {
                TakeComp.StartCommand.Execute(null);
            }
            else
            {
                _context.Status.Report("今はループ録音を始められません。");
            }
        }
        else
        {
            RecordCommand.Execute(null);
        }
    }

    // Space：録音中なら一時停止、一時停止中なら再開。停止中は何もしない
    private void TogglePauseByKey()
    {
        if (_state == RecordingState.Recording)
        {
            Pause();
        }
        else if (_state == RecordingState.Paused)
        {
            Record();
        }
    }

    // T：チューナーのオン／オフ
    private void ToggleTunerByKey()
    {
        TunerEnabled = !TunerEnabled;
        _context.Status.Report(TunerEnabled ? "チューナーをオンにしました。" : "チューナーをオフにしました。");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _context.AudioInput.DataAvailable -= OnInputData;
        _context.AudioInput.Stopped -= OnInputStopped;
        _processingCts?.Cancel();
        StopPreview();
        SetMonitor(false);
        _chain.DisposeEffects();
        _session.Dispose();
        Click.Dispose();
        TakeComp.Dispose();
        if (_context.AudioInput.IsRunning)
        {
            _context.AudioInput.Stop();
        }
    }

    // ───────────── 入力 ─────────────

    /// <summary>入力デバイスの一覧を取り直す。保存してあったデバイスがなければ既定のデバイスを選ぶ。</summary>
    public void RefreshDevices()
    {
        IReadOnlyList<AudioDeviceInfo> devices;
        try
        {
            devices = _context.AudioInput.GetDevices();
        }
        catch (Exception ex)
        {
            _context.Logger.Warn("録音デバイスの一覧を取得できませんでした", ex);
            devices = Array.Empty<AudioDeviceInfo>();
        }

        Devices.Clear();
        Devices.Add(new InputDeviceOption(null, "既定のデバイス"));
        foreach (AudioDeviceInfo d in devices)
        {
            Devices.Add(new InputDeviceOption(d.Id, d.Name));
        }

        InputDeviceOption selected = Devices.FirstOrDefault(d => d.Id == _settings.DeviceId) ?? Devices[0];
        _settings.DeviceId = selected.Id;
        _selectedDevice = selected;
        OnPropertyChanged(nameof(SelectedDevice));
    }

    /// <summary>入力が止まっていれば開く。開けなければ false（ステータスバーで知らせる）。</summary>
    public bool EnsureInput()
    {
        if (_context.AudioInput.IsRunning)
        {
            return true;
        }

        try
        {
            _context.AudioInput.Start(_settings.DeviceId, CurrentFormat.ToInputFormat());
            OnPropertyChanged(nameof(IsInputRunning));
            return true;
        }
        catch (Exception ex)
        {
            _context.Logger.Warn("録音デバイスを開けませんでした", ex);
            _context.Status.ReportError("録音デバイスを開けませんでした。デバイスがつながっているか確認してください。");
            return false;
        }
    }

    private RecordingFormat CurrentFormat => new(_selectedSampleRate, _selectedBitDepth, _selectedChannels);

    private void StopInputIfIdle()
    {
        if (!_isActive && _state == RecordingState.Stopped && !_isMonitorOn && !TakeComp.IsLoopRecording && _context.AudioInput.IsRunning)
        {
            _context.AudioInput.Stop();
            OnPropertyChanged(nameof(IsInputRunning));
            ResetLevels();
        }
    }

    private void RestartInputIfRunning()
    {
        if (!_context.AudioInput.IsRunning)
        {
            return;
        }

        bool monitor = _isMonitorOn;
        SetMonitor(false);
        _context.AudioInput.Stop();
        ResetLevels();
        if (EnsureInput() && monitor)
        {
            SetMonitor(true);
        }
    }

    /// <summary>入力のサンプルが届いた（入力スレッド）。録音・モニター・チューナー・メーターへ配る。</summary>
    private void OnInputData(object? sender, AudioInputEventArgs e)
    {
        WaveFormat? format = _context.AudioInput.CurrentFormat;
        if (format is null)
        {
            return;
        }

        ReadOnlySpan<float> samples = e.Samples.AsSpan(0, e.Count);
        _session.Write(samples);
        if (_countingIn)
        {
            TrackCountIn();
        }

        TakeComp.OnInput(samples);
        _monitorBuffer?.Write(samples);
        if (_tunerEnabled)
        {
            _tuner.Push(samples, format.Channels, format.SampleRate);
        }

        if (_levels.Add(samples, format.Channels, format.SampleRate, out float left, out float right))
        {
            TimeSpan elapsed = _session.Elapsed;
            double seconds = _levels.LastSeconds;
            _context.Dispatcher.Post(() =>
            {
                UpdateLevels(left, right, seconds);
                if (_state != RecordingState.Stopped)
                {
                    ElapsedText = FormatElapsed(elapsed);
                    CheckSpace(elapsed);
                }
            });
        }
    }

    /// <summary>入力デバイスが止まった。エラー（デバイスが外れたなど）なら録音を保存して止める（詳細設計書 7.3）。</summary>
    private void OnInputStopped(object? sender, Exception? error)
    {
        if (error is null)
        {
            return;
        }

        _context.Dispatcher.Post(() => OnDeviceLost(error));
    }

    private void OnDeviceLost(Exception error) => RunSafe(() => HandleDeviceLostAsync(error));

    /// <summary>入力デバイスが外れたときの処理。</summary>
    public async Task HandleDeviceLostAsync(Exception error)
    {
        _context.Logger.Warn("録音デバイスが使えなくなりました", error);
        SetMonitor(false);
        ResetLevels();
        OnPropertyChanged(nameof(IsInputRunning));
        if (TakeComp.IsLoopRecording)
        {
            await TakeComp.StopLoopRecordingAsync();
            _context.Dialogs.ShowError("録音デバイス", "録音デバイスが使えなくなったため、ループ録音を止めて、そこまでのテイクを保存しました。");
        }
        else if (_state != RecordingState.Stopped)
        {
            await StopRecordingAsync();
            _context.Dialogs.ShowError("録音デバイス", "録音デバイスが使えなくなったため、そこまでの録音を保存して停止しました。");
        }
        else
        {
            _context.Status.ReportError("録音デバイスが使えなくなりました。");
        }
    }

    /// <summary>メーターを空に戻す（入力を止めたとき）。音割れの印は押すまで消さないので残す。</summary>
    private void ResetLevels()
    {
        LeftLevel = 0;
        RightLevel = 0;
        LevelText = NoLevelText;
        _leftPeak.ResetPeak();
        _rightPeak.ResetPeak();
        LeftPeakLevel = 0;
        RightPeakLevel = 0;
        _inputCheck.Reset();
        InputCheckText = "";
        OnPropertyChanged(nameof(InputCheckVerdict));
    }

    // ───────────── 録音の操作 ─────────────

    private void Record()
    {
        if (_state == RecordingState.Paused)
        {
            _session.Resume();

            // 再開はカウントインなしですぐ録る。メトロノームがオンなら再開の瞬間から鳴らし直す
            // （一時停止中なら、録音を始めたときの設定が必ず入っている）
            Click.ResumeSound(_clickSettings!, _clickRate);

            State = RecordingState.Recording;
            _context.Status.Report("録音を再開しました。");
            return;
        }

        // ここに来るのは停止中だけ（録音中は RecordCommand が押せない）
        if (!EnsureInput())
        {
            return;
        }

        // 長さは分からないので 10 分ぶんを目安に、足りないおそれがあれば始める前に尋ねる（Issue #183）
        RecordingFormat format = CurrentFormat;
        if (!FreeSpaceCheck.ConfirmEnough(_context.FreeSpace, _context.Dialogs, "録音", "録音（10 分）",
                _library.Folder, format.BytesPerSecond * (long)FreeSpaceCheck.UnknownLengthSeconds))
        {
            StopInputIfIdle();
            return;
        }

        try
        {
            string path = _library.CreateNewFilePath(_platform.Clock());
            int inputChannels = _context.AudioInput.CurrentFormat?.Channels ?? _selectedChannels;
            int rate = _context.AudioInput.CurrentFormat?.SampleRate ?? _selectedSampleRate;
            RecordingClickSettings click = Click.Snapshot();
            double latencyMs = _context.AudioOutput.Latency.TotalMilliseconds + _context.AudioInput.Latency.TotalMilliseconds;
            long leadIn = click.LeadInFrames(rate, latencyMs);
            _session.Start(path, format, inputChannels, leadIn);
            _spaceMonitor = new RecordingSpaceMonitor(_context.FreeSpace, path, format.BytesPerSecond);
            _clickSettings = click;
            _clickRate = rate;
            _clippedWhileRecording = false;
            ElapsedText = FormatElapsed(TimeSpan.Zero);
            bool countIn = click.CountInBars > 0;
            _countInBeatPosted = countIn ? 0 : -1;
            _countInText = countIn ? "カウントイン 1-1" : null;
            _countingIn = leadIn > 0;

            // メトロノームは録音の開始と同時に鳴らす（聞こえるまでの遅れは頭を捨てる分に含めてある）
            Click.StartSound(click, rate);
            State = RecordingState.Recording;
            OnPropertyChanged(nameof(CurrentFilePath));
            OnPropertyChanged(nameof(IsCountingIn));
            _context.Status.Report(countIn
                ? $"カウントインのあと録音します: {Path.GetFileName(path)}"
                : $"録音を開始しました: {Path.GetFileName(path)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _context.Logger.Error("録音を開始できませんでした", ex);
            _context.Dialogs.ShowError("録音", "録音を開始できませんでした。", ex);
        }
    }

    private void Pause()
    {
        // ここに来るのは録音中だけ（PauseCommand の条件。キーからも録音中だけ呼ぶ）
        if (_countingIn)
        {
            _context.Status.Report("カウントイン中は一時停止できません。止めるときは停止を押してください。");
            return;
        }

        _session.Pause();
        Click.StopSound();
        State = RecordingState.Paused;
        _context.Status.Report("録音を一時停止しました。");
    }

    /// <summary>録音を停止して保存し、一覧に反映する。</summary>
    public async Task StopRecordingAsync()
    {
        if (_state == RecordingState.Stopped)
        {
            return;
        }

        bool cancelled = _countingIn && _session.Elapsed == TimeSpan.Zero;
        Click.StopSound();
        string? path = await _session.StopAsync();
        _spaceMonitor = null;
        EndCountIn();
        if (cancelled && path is not null)
        {
            // カウントイン中に止めた：中身のないファイルは残さない
            _clippedWhileRecording = false;
            TryDeleteEmptyRecording(path);
            State = RecordingState.Stopped;
            ElapsedText = FormatElapsed(TimeSpan.Zero);
            _context.Status.Report("カウントイン中に止めたため、録音は残していません。");
            StopInputIfIdle();
            return;
        }

        State = RecordingState.Stopped;
        ElapsedText = FormatElapsed(_session.Elapsed);
        bool clipped = _clippedWhileRecording && path is not null;
        if (clipped)
        {
            MarkClipped(path!);
        }

        _clippedWhileRecording = false;
        RefreshRecordings();
        RecordingItemViewModel? saved = Recordings.FirstOrDefault(r => r.FilePath == path);
        if (saved is not null)
        {
            SelectedRecording = saved;
        }

        if (_session.Failure is Exception failure)
        {
            _context.Dialogs.ShowError("録音", "録音の保存中にエラーが起きました。途中までの内容を保存しました。", failure);
        }
        else
        {
            _context.Status.Report(clipped
                ? $"録音を保存しました: {Path.GetFileName(path)}（音が割れたところがあります。一覧の「割れ」の印を見てください）"
                : $"録音を保存しました: {Path.GetFileName(path)}");
        }

        StopInputIfIdle();
    }

    /// <summary>
    /// カウントインの進み具合を見る（入力スレッド）。拍が変わったら表示を、頭を捨て終わったら録音中の表示に戻す。
    /// </summary>
    private void TrackCountIn()
    {
        // カウントイン中なら、録音を始めたときの設定が必ず入っている（設定してからカウントイン中にする）
        RecordingClickSettings click = _clickSettings!;
        long remaining = _session.LeadInRemainingFrames;
        if (remaining <= 0)
        {
            _countingIn = false;
            _context.Dispatcher.Post(OnCountInFinished);
            return;
        }

        if (click.CountInBars == 0)
        {
            return;   // 遅れの分だけ捨てているとき（表示は変えない）
        }

        long elapsed = _session.LeadInFrames - remaining;
        (int bar, int beat) = click.CountInPosition(elapsed, _clickRate);
        int index = ((bar - 1) * click.BeatsPerBar) + beat - 1;
        if (index != _countInBeatPosted)
        {
            _countInBeatPosted = index;
            string text = $"カウントイン {bar}-{beat}";
            _context.Dispatcher.Post(() => SetCountInText(text));
        }
    }

    private void SetCountInText(string text)
    {
        if (_state == RecordingState.Stopped)
        {
            return;   // 止めた後に届いた表示は使わない
        }

        _countInText = text;
        OnPropertyChanged(nameof(StateText));
    }

    private void OnCountInFinished()
    {
        if (_state == RecordingState.Stopped)
        {
            return;
        }

        EndCountIn();
        _context.Status.Report("録音を開始しました。");
    }

    private void EndCountIn()
    {
        _countingIn = false;
        _countInBeatPosted = -1;
        _countInText = null;
        OnPropertyChanged(nameof(IsCountingIn));
        OnPropertyChanged(nameof(StateText));
        PauseCommand.RaiseCanExecuteChanged();
    }

    private void TryDeleteEmptyRecording(string path)
    {
        try
        {
            if (_platform.FileSystem.FileExists(path))
            {
                _platform.FileSystem.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("カウントイン中に止めた録音ファイルを消せませんでした", ex);
        }
    }

    /// <summary>録音中の空き容量を確かめる（UI スレッド）。少なくなったら知らせ、ほとんど無くなったら止めて保存する。</summary>
    private void CheckSpace(TimeSpan elapsed)
    {
        if (_spaceMonitor is not { } monitor)
        {
            return;
        }

        switch (monitor.Check(elapsed))
        {
            case RecordingSpaceSignal.Low:
                _context.Status.ReportWarning(monitor.LowMessage("録音"));
                break;
            case RecordingSpaceSignal.Critical:
                RunSafe(StopForLowSpaceAsync);
                break;
        }
    }

    private async Task StopForLowSpaceAsync()
    {
        await StopRecordingAsync();
        _context.Dialogs.ShowError("録音", RecordingSpaceMonitor.CriticalMessage("録音"));
    }

    private void OnWriteFailed(object? sender, Exception e) =>
        _context.Logger.Error("録音ファイルへの書き込みに失敗しました", e);

    /// <summary>録音時間を「時:分:秒」にする。</summary>
    public static string FormatElapsed(TimeSpan t) =>
        $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    // ───────────── モニター ─────────────

    private void ToggleMonitor()
    {
        if (_isMonitorOn)
        {
            SetMonitor(false);
            StopInputIfIdle();
            return;
        }

        // 出力先のスピーカーを開いていなければ、メッセージを出して ON にしない
        if (!OutputDeviceCheck.EnsureReady(_context))
        {
            return;
        }

        // ハウリング防止のため、ON にするときはヘッドホンの使用を確認する（D-02）
        if (!_context.Dialogs.Confirm("モニター", "ハウリングを防ぐため、ヘッドホンを使ってください。\nヘッドホンを使っていますか？"))
        {
            return;
        }

        if (EnsureInput())
        {
            SetMonitor(true);
        }
    }

    private void SetMonitor(bool on)
    {
        if (!on)
        {
            _monitorBuffer = null;
            _monitorHandle?.Dispose();
            _monitorHandle = null;
            IsMonitorOn = false;
            return;
        }

        WaveFormat format = _context.AudioInput.CurrentFormat ?? CurrentFormat.ToInputFormat();
        var buffer = new MonitorBuffer(format.SampleRate, format.Channels);
        LoadPlugins(format.SampleRate);
        _chain.Reset();
        _monitorHandle = _context.AudioOutput.AddSource(_chain.Attach(buffer), "録音モニター");
        _monitorBuffer = buffer;
        IsMonitorOn = true;
    }

    // ───────────── チューナー ─────────────

    private void OnTunerReading(object? sender, TunerReading? reading)
    {
        string text = reading is TunerReading r
            ? string.Create(CultureInfo.InvariantCulture, $"{r.NoteName} {r.Cents:+0;-0;±0}¢（{r.Frequency:0.0} Hz）")
            : "—";
        _context.Dispatcher.Post(() =>
        {
            if (_tunerEnabled)
            {
                TunerText = text;
            }
        });
    }

    // ───────────── エフェクト ─────────────

    private void RebuildEffects()
    {
        IEffect? selected = _selectedEffect?.Effect;
        foreach (EffectViewModel old in Effects)
        {
            old.Detach();
        }

        Effects.Clear();
        foreach (IEffect effect in _chain.Effects)
        {
            Effects.Add(new EffectViewModel(effect, History));
        }

        SelectedEffect = Effects.FirstOrDefault(e => ReferenceEquals(e.Effect, selected));
    }

    private void AddEffect()
    {
        IEffect effect = EffectFactory.Create(_selectedEffectType!.TypeId);
        ChangeChain($"エフェクトの追加：{effect.Name}", () => _chain.Add(effect));
        SelectedEffect = Effects.Last();
    }

    private void RemoveEffect(EffectViewModel effect) =>
        ChangeChain($"エフェクトの削除：{effect.Name}", () => _chain.Remove(effect.Effect));

    private void MoveEffect(EffectViewModel effect, int delta)
    {
        int index = Effects.IndexOf(effect);
        if (ChangeChain("エフェクトの並べ替え", () => _chain.Move(index, index + delta)))
        {
            SelectedEffect = Effects[index + delta];
        }
    }

    /// <summary>
    /// チェーンの並びを変える操作を行い、並びが変わったら履歴に積む（前後の並びをまるごと覚える）。
    /// エフェクトそのもの（つまみの値）は同じものを使い回すので、元に戻してもつまみの値は保たれる。
    /// </summary>
    /// <returns>並びが変わったら true</returns>
    private bool ChangeChain(string name, Action change)
    {
        IEffect[] before = [.. _chain.Effects];
        change();
        IEffect[] after = [.. _chain.Effects];
        if (before.SequenceEqual(after))
        {
            return false;
        }

        History.Record(new DelegateEditCommand(name, () => _chain.ReplaceAll(after), () => _chain.ReplaceAll(before)));
        return true;
    }

    /// <summary>元に戻す・やり直しで変わった ON/OFF とつまみの表示を合わせ直す。</summary>
    private void RefreshEffectValues()
    {
        foreach (EffectViewModel effect in Effects)
        {
            effect.Refresh();
        }
    }

    // ───────────── VST3 プラグイン ─────────────

    /// <summary>プラグインを読み込むサンプリング周波数（入力を開いていればその周波数、なければ選んでいる周波数）</summary>
    private int PluginSampleRate => _context.AudioInput.CurrentFormat?.SampleRate ?? _selectedSampleRate;

    /// <summary>インストールされている VST3 プラグインを探し直す。report が true なら結果をステータスバーで知らせる。</summary>
    private void RescanVst3(bool report)
    {
        _vst3Scanned = true;
        if (!IsVst3Available)
        {
            return;
        }

        IReadOnlyList<Vst3PluginInfo> found;
        try
        {
            found = _platform.Vst3Host.Scan();
        }
        catch (Exception ex)
        {
            // 探す場所が読めないなど。一覧が空になるだけで、ほかの機能は使える
            _context.Logger.Warn("VST3 プラグインを探せませんでした", ex);
            found = Array.Empty<Vst3PluginInfo>();
        }

        string? selectedPath = _selectedVst3Plugin?.Path;
        Vst3Plugins.Clear();
        foreach (Vst3PluginInfo info in found)
        {
            Vst3Plugins.Add(info);
        }

        SelectedVst3Plugin = Vst3Plugins.FirstOrDefault(p => p.Path == selectedPath) ?? Vst3Plugins.FirstOrDefault();
        if (report)
        {
            _context.Status.Report(Vst3Plugins.Count == 0
                ? "VST3 プラグインが見つかりませんでした。インストールしてから「探し直す」を押してください。"
                : $"VST3 プラグインが {Vst3Plugins.Count} 個見つかりました。");
        }
    }

    private void AddVst3()
    {
        Vst3PluginInfo info = _selectedVst3Plugin!;
        var effect = new Vst3Effect(_platform.Vst3Host, info.Path, null, info.Name, null);
        if (!effect.EnsureLoaded(PluginSampleRate))
        {
            _context.Logger.Warn($"VST3 プラグインを読み込めませんでした: {info.Name} {effect.LastError}");
            _context.Dialogs.ShowError("VST3 プラグイン", $"「{info.Name}」を読み込めませんでした。\n{effect.LastError}");
            effect.Dispose();
            return;
        }

        ChangeChain($"エフェクトの追加：{effect.Name}", () => _chain.Add(effect));
        SelectedEffect = Effects.Last();
    }

    private void OpenPluginEditor(EffectViewModel item)
    {
        var plugin = (Vst3Effect)item.Effect;
        try
        {
            if (!plugin.EnsureLoaded(PluginSampleRate))
            {
                _context.Dialogs.ShowError("VST3 プラグイン", $"「{plugin.Name}」を読み込めませんでした。\n{plugin.LastError}");
                return;
            }

            if (!_platform.Vst3Host.ShowEditor(plugin.Instance!, plugin.Name))
            {
                _context.Status.Report($"「{plugin.Name}」には設定画面がありません。");
            }
        }
        catch (Exception ex)
        {
            // プラグインの画面はプラグイン側のコードなので、何が起きてもアプリは落とさない
            _context.Logger.Error("プラグインの画面を開けませんでした", ex);
            _context.Dialogs.ShowError("VST3 プラグイン", $"「{plugin.Name}」の画面を開けませんでした。", ex);
        }
        finally
        {
            item.RefreshStatus();
        }
    }

    /// <summary>チェーンの VST3 プラグインを読み込み、読み込めないものがあればステータスバーで知らせる。</summary>
    private void LoadPlugins(int sampleRate)
    {
        IReadOnlyList<string> failures = _chain.LoadPlugins(sampleRate);
        if (failures.Count > 0)
        {
            _context.Logger.Warn("VST3 プラグインを読み込めませんでした: " + string.Join(" / ", failures));
            _context.Status.ReportWarning($"VST3 プラグインを読み込めなかったため素通しにしています: {string.Join(" / ", failures)}");
        }

        foreach (EffectViewModel item in Effects)
        {
            item.RefreshStatus();
        }
    }

    // ───────────── プリセット ─────────────

    private void RefreshPresets()
    {
        string? selected = _selectedPreset;
        Presets.Clear();
        foreach (string builtIn in BuiltInPresets.Names)
        {
            Presets.Add(builtIn);
        }

        try
        {
            foreach (string name in _presets.List())
            {
                Presets.Add(name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("プリセットの一覧を取得できませんでした", ex);
        }

        _selectedPreset = Presets.Contains(selected ?? "") ? selected : null;
        OnPropertyChanged(nameof(SelectedPreset));
        LoadPresetCommand.RaiseCanExecuteChanged();
        DeletePresetCommand.RaiseCanExecuteChanged();
    }

    private void SavePreset()
    {
        string name = _presetName.Trim();
        string? error = BuiltInPresets.IsBuiltIn(name)
            ? $"「{BuiltInPresets.Prefix}」で始まる名前は内蔵プリセット用のため使えません。"
            : EffectPresetStore.ValidateName(name);
        if (error is not null)
        {
            _context.Dialogs.ShowError("プリセットの保存", error);
            return;
        }

        if (_presets.Exists(name) && !_context.Dialogs.Confirm("プリセットの保存", $"「{name}」はすでにあります。上書きしますか？"))
        {
            return;
        }

        try
        {
            _presets.Save(new EffectPreset { Name = name, Effects = EffectChainSerializer.ToStates(_chain) });
            _selectedPreset = name;
            RefreshPresets();
            _context.Status.Report($"プリセット「{name}」を保存しました。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Error("プリセットを保存できませんでした", ex);
            _context.Dialogs.ShowError("プリセットの保存", "保存できませんでした。", ex);
        }
    }

    private void LoadPreset() => LoadPresetByName(_selectedPreset!);

    /// <summary>プリセットの名前の一覧（素材ブラウザから使う）。読めなければ空。</summary>
    public IReadOnlyList<string> ListPresetNames()
    {
        try
        {
            return _presets.List();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("プリセットの一覧を取得できませんでした", ex);
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// 名前を指定してプリセットを読み込む（素材ブラウザからも使う）。読めなければメッセージを出して false。
    /// </summary>
    public bool LoadPresetByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        EffectPreset? preset;
        try
        {
            preset = BuiltInPresets.Find(name) ?? _presets.Load(name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("プリセットを読み込めませんでした", ex);
            preset = null;
        }

        if (preset is null)
        {
            _context.Dialogs.ShowError("プリセット", $"「{name}」を読み込めませんでした。ファイルが壊れている可能性があります。");
            return false;
        }

        ChangeChain($"プリセットの読み込み：{preset.Name}", () => _chain.ReplaceAll(EffectChainSerializer.CreateEffects(preset.Effects, _platform.Vst3Host)));
        _context.Status.Report($"プリセット「{preset.Name}」を読み込みました。");
        if (_isMonitorOn)
        {
            // モニター中は今の周波数で読み込む（読み込めないものは素通しになり、ステータスバーで知らせる）
            LoadPlugins(PluginSampleRate);
        }

        return true;
    }

    private void DeletePreset()
    {
        string name = _selectedPreset!;
        if (!_context.Dialogs.Confirm("プリセットの削除", $"「{name}」を削除しますか？"))
        {
            return;
        }

        try
        {
            _presets.Delete(name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Error("プリセットを削除できませんでした", ex);
            _context.Dialogs.ShowError("プリセットの削除", "削除できませんでした。", ex);
        }

        RefreshPresets();
    }

    // ───────────── 録音一覧 ─────────────

    /// <summary>録音一覧を取り直す（選択はできるだけ保つ）。</summary>
    public void RefreshRecordings()
    {
        string? selected = _selectedRecording?.FilePath;
        Recordings.Clear();
        try
        {
            foreach (RecordingInfo info in _library.GetRecordings())
            {
                Recordings.Add(new RecordingItemViewModel(info, IsMarkedClipped(info.FilePath)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("録音一覧を取得できませんでした", ex);
            _context.Status.ReportError("録音フォルダを読めませんでした。");
        }

        SelectedRecording = Recordings.FirstOrDefault(r => r.FilePath == selected);
    }

    // ───────────── 録音中の音割れの印（録音一覧） ─────────────

    /// <summary>覚えておく「割れあり」の録音の数の上限（古いものから忘れる）</summary>
    public const int MaxClipMarks = 200;

    private bool IsMarkedClipped(string path) =>
        _settings.ClippedRecordings?.Contains(path, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>録音中に音が割れた録音として覚え、設定に保存する。</summary>
    private void MarkClipped(string path)
    {
        List<string> list = _settings.ClippedRecordings ??= new List<string>();
        list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        list.Add(path);
        if (list.Count > MaxClipMarks)
        {
            list.RemoveRange(0, list.Count - MaxClipMarks);
        }

        _context.Settings.Save(ModeIds.Recorder, _settings);
    }

    /// <summary>名前を変えた・消した録音の「割れあり」の印を付け替える（newPath が null なら外す）。印のない録音は何もしない。</summary>
    private void MoveClipMark(string oldPath, string? newPath)
    {
        List<string>? list = _settings.ClippedRecordings;
        if (list is null || list.RemoveAll(p => string.Equals(p, oldPath, StringComparison.OrdinalIgnoreCase)) == 0)
        {
            return;
        }

        if (newPath is not null)
        {
            list.Add(newPath);
        }

        _context.Settings.Save(ModeIds.Recorder, _settings);
    }

    /// <summary>
    /// ほかの場所（スマホからの取り込みなど）から届いた音声ファイルを録音フォルダへ移し、一覧に加える。
    /// 同じ名前があれば _2 などを付ける。移せなかったファイルは元の場所に残す。
    /// </summary>
    /// <param name="filePaths">取り込むファイル（WAV または MP3）</param>
    public void ImportFiles(IReadOnlyList<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        string? last = null;
        foreach (string source in filePaths)
        {
            try
            {
                _platform.FileSystem.CreateDirectory(_library.Folder);
                string destination = _library.MakeUniquePath(
                    _library.Folder, Path.GetFileNameWithoutExtension(source), Path.GetExtension(source).ToLowerInvariant());
                _platform.FileSystem.Move(source, destination);
                last = destination;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _context.Logger.Warn("取り込んだファイルを録音フォルダへ移せませんでした", ex);
                _context.Status.ReportError($"「{Path.GetFileName(source)}」を録音フォルダへ移せませんでした。");
            }
        }

        if (last is null)
        {
            return;
        }

        RefreshRecordings();
        if (_state == RecordingState.Stopped)
        {
            // 録音中は選択を変えない（録音の操作を邪魔しない）
            SelectedRecording = Recordings.FirstOrDefault(r => r.FilePath == last) ?? SelectedRecording;
        }

        _context.Status.Report($"録音一覧に「{Path.GetFileName(last)}」を加えました");
    }

    /// <summary>
    /// ほかのアプリから渡されたファイル（DJ1 で録ったミックスなど）を録音フォルダへ写し、一覧で選ぶ。元のファイルは残す。
    /// すでに録音フォルダにあるファイルは写さずに選ぶ。写すのは裏で行う（大きいファイルでも画面を止めない）。
    /// 録音中は一覧に加えるが選択は変えない。
    /// </summary>
    /// <param name="filePaths">開くファイル（WAV または MP3）</param>
    /// <returns>一覧に加えた（または選んだ）ファイルの数</returns>
    public async Task<int> OpenCopiesAsync(IReadOnlyList<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        if (filePaths.Count == 0)
        {
            return 0;
        }

        string folder = _library.Folder;
        var added = new List<string>();
        using IBackgroundTask task = _context.Tasks.Start("録音フォルダへ写す");
        foreach (string source in filePaths)
        {
            if (IsInFolder(source, folder))
            {
                added.Add(Path.GetFullPath(source));
                continue;
            }

            _context.Status.Report($"「{Path.GetFileName(source)}」を録音フォルダへ写しています…");
            try
            {
                string destination = await Task.Run(() =>
                {
                    _platform.FileSystem.CreateDirectory(folder);
                    string path = _library.MakeUniquePath(folder, Path.GetFileNameWithoutExtension(source), Path.GetExtension(source).ToLowerInvariant());
                    _platform.FileSystem.Copy(source, path);
                    return path;
                });
                added.Add(destination);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _context.Logger.Warn("渡されたファイルを録音フォルダへ写せませんでした", ex);
                _context.Status.ReportError($"「{Path.GetFileName(source)}」を録音フォルダへ写せませんでした。");
            }
        }

        task.Complete();
        if (added.Count == 0)
        {
            return 0;
        }

        _context.Dispatcher.Post(() => ShowOpened(added[^1], added.Count));
        return added.Count;
    }

    /// <summary>写し終えたファイルを一覧に出して選び、知らせる（UI スレッド）。</summary>
    private void ShowOpened(string last, int count)
    {
        RefreshRecordings();
        if (_state == RecordingState.Stopped)
        {
            SelectedRecording = Recordings.FirstOrDefault(r => string.Equals(r.FilePath, last, StringComparison.OrdinalIgnoreCase)) ?? SelectedRecording;
        }

        string name = Path.GetFileName(last);
        _context.Status.Report(count > 1 ? $"録音一覧に「{name}」ほか {count - 1} 件を開きました" : $"録音一覧に「{name}」を開きました");
    }

    /// <summary>ファイルがそのフォルダの直下にあるか。</summary>
    internal static bool IsInFolder(string path, string folder)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        return directory is not null
            && string.Equals(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    }

    private void ChangeFolder()
    {
        string? folder = _context.Dialogs.PickFolder("録音フォルダを選ぶ");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        _library.Folder = folder;
        _settings.RecordingFolder = folder;
        OnPropertyChanged(nameof(RecordingFolder));
        RefreshRecordings();
    }

    private void TogglePreview()
    {
        if (IsPreviewPlaying)
        {
            StopPreview();
            return;
        }

        if (!OutputDeviceCheck.EnsureReady(_context))
        {
            return;
        }

        try
        {
            IAudioFile file = _platform.FileOpener.Open(_selectedRecording!.FilePath);
            var withEffects = new MirroredEffectChainSampleProvider(_chain, file.Samples, () => _previewWithEffects);
            var provider = new EndNotifyingSampleProvider(withEffects, () => _context.Dispatcher.Post(StopPreview));
            _previewFile = file;
            _previewHandle = _context.AudioOutput.AddSource(provider, "録音の試聴");
            OnPropertyChanged(nameof(IsPreviewPlaying));
        }
        catch (Exception ex)
        {
            _previewFile?.Dispose();
            _previewFile = null;
            _context.Logger.Warn("録音を再生できませんでした", ex);
            _context.Dialogs.ShowError("再生", "再生できませんでした。", ex);
        }
    }

    /// <summary>試聴を止める。</summary>
    public void StopPreview()
    {
        if (_previewHandle is null)
        {
            return;
        }

        _previewHandle.Dispose();
        _previewHandle = null;
        _previewFile!.Dispose();
        _previewFile = null;
        OnPropertyChanged(nameof(IsPreviewPlaying));
        PlayRecordingCommand.RaiseCanExecuteChanged();
    }

    private void RenameRecording()
    {
        StopPreview();
        try
        {
            string oldPath = _selectedRecording!.FilePath;
            string newPath = _library.Rename(oldPath, _renameText);
            MoveClipMark(oldPath, newPath);
            _selectedRecording = null;
            RefreshRecordings();
            SelectedRecording = Recordings.FirstOrDefault(r => r.FilePath == newPath);
            _context.Status.Report($"名前を変えました: {Path.GetFileName(newPath)}");
        }
        catch (RecordingLibraryException ex)
        {
            _context.Dialogs.ShowError("名前の変更", ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Error("名前を変えられませんでした", ex);
            _context.Dialogs.ShowError("名前の変更", "名前を変えられませんでした。", ex);
        }
    }

    private void DeleteRecording()
    {
        RecordingItemViewModel item = _selectedRecording!;
        if (!_context.Dialogs.Confirm("削除", $"「{item.FileName}」をごみ箱へ移動しますか？"))
        {
            return;
        }

        StopPreview();
        try
        {
            _library.Delete(item.FilePath);
            MoveClipMark(item.FilePath, null);
            _context.Status.Report($"ごみ箱へ移動しました: {item.FileName}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _context.Logger.Error("ごみ箱へ移動できませんでした", ex);
            _context.Dialogs.ShowError("削除", "ごみ箱へ移動できませんでした。", ex);
        }

        RefreshRecordings();
    }

    /// <summary>
    /// 録音一覧の「送る ▾」メニューの項目（開くたびに作る）。選んでいる録音を、試聴を止めてから送り先のモードへ送る。
    /// </summary>
    public IReadOnlyList<AudioSendMenuItem> CreateSendMenu() =>
        _context.AudioSend.CreateMenu(ModeIds.Recorder, () => _selectedRecording?.FilePath, StopPreview);

    /// <summary>選んでいる録音を、試聴を止めてからオーディオ編集の「切り貼り」ページで開く（元の録音ファイルは変えない）。</summary>
    private void EditRecording()
    {
        if (_selectedRecording is not { } item)
        {
            return;
        }

        StopPreview();
        if (!_context.AudioSend.SendTo(ModeIds.AudioEdit, item.FilePath, AudioSendService.AudioEditCutHint))
        {
            _context.Status.Report($"オーディオ編集で開けませんでした: {item.FileName}");
        }
    }

    private bool CanConvertToMp3() => !_isProcessing && _selectedRecording is not null && _selectedRecording.IsWav;

    /// <summary>選んでいる WAV を MP3 に変換して、同じフォルダに保存する。</summary>
    public async Task ConvertToMp3Async()
    {
        RecordingItemViewModel? item = _selectedRecording;
        if (item is null || _isProcessing)
        {
            return;
        }

        if (!_platform.Mp3Encoder.IsAvailable)
        {
            _context.Dialogs.ShowError("MP3 に変換", "この環境では MP3 に変換できません。");
            return;
        }

        string folder = Path.GetDirectoryName(Path.GetFullPath(item.FilePath))!;
        string mp3Path = _library.MakeUniquePath(folder, Path.GetFileNameWithoutExtension(item.FileName), ".mp3");
        int bitrate = _settings.Mp3BitrateKbps;
        IsProcessing = true;
        ProcessingProgress = 0;
        ProcessingText = $"MP3 に変換しています: {item.FileName}";
        // ステータスバー・タスクバーにも出す（変換は進み具合が分からない、Issue #181）
        using IBackgroundTask task = _context.Tasks.Start("MP3 に変換");
        try
        {
            await Task.Run(() => _platform.Mp3Encoder.Encode(item.FilePath, mp3Path, bitrate));
            RefreshRecordings();
            _context.Status.Report($"MP3 に変換しました: {Path.GetFileName(mp3Path)}");
            task.Complete();
        }
        catch (Exception ex)
        {
            _context.Logger.Error("MP3 に変換できませんでした", ex);
            _context.Dialogs.ShowError("MP3 に変換", "MP3 に変換できませんでした。", ex);
        }
        finally
        {
            ProcessingProgress = 100;
            IsProcessing = false;
        }
    }

    // ───────────── ファイルへのエフェクト適用 ─────────────

    /// <summary>既存の音声ファイルを選び、今のエフェクトチェーンをかけて WAV で保存する。</summary>
    public async Task ApplyEffectsToFileAsync()
    {
        if (_isProcessing)
        {
            return;
        }

        IReadOnlyList<string> files = _context.Dialogs.OpenFiles("エフェクトをかけるファイルを開く", _platform.FileOpener.DialogFilter, false);
        if (files.Count == 0)
        {
            return;
        }

        string source = files[0];
        string? destination = _context.Dialogs.SaveFile("エフェクトをかけたファイルの保存", "WAV ファイル|*.wav", Path.GetFileNameWithoutExtension(source) + "_エフェクト.wav");
        if (destination is null)
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        _processingCts = cts;
        IsProcessing = true;
        ProcessingProgress = 0;
        ProcessingText = $"エフェクトをかけています: {Path.GetFileName(source)}";
        using IBackgroundTask task = _context.Tasks.Start("エフェクトの適用");
        var progress = new DispatcherProgress(_context, v =>
        {
            ProcessingProgress = Math.Round(v * 100, 1);
            task.Report(v);
        });
        try
        {
            await _processor.ProcessAsync(source, destination, EffectChainSerializer.ToStates(_chain), _selectedBitDepth, progress, cts.Token);
            _context.Status.Report($"エフェクトをかけて保存しました: {Path.GetFileName(destination)}");
            RefreshRecordings();
            task.Complete();
        }
        catch (OperationCanceledException)
        {
            _context.Status.Report("エフェクトの適用を中止しました。");
        }
        catch (Exception ex)
        {
            _context.Logger.Error("エフェクトをかけられませんでした", ex);
            _context.Dialogs.ShowError("エフェクトの適用", "エフェクトをかけられませんでした。", ex);
        }
        finally
        {
            _processingCts = null;
            IsProcessing = false;
        }
    }

    /// <summary>処理を中止する（処理中にだけ呼ばれる）。</summary>
    private void CancelProcessing() => _processingCts!.Cancel();

    // ───────────── 共通 ─────────────

    /// <summary>非同期の処理をコマンドから呼ぶ。想定外の例外はログとメッセージで知らせる（アプリは落とさない）。</summary>
    private async void RunSafe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _context.Logger.Error("録音・エフェクトで想定外のエラーが起きました", ex);
            _context.Dialogs.ShowError("エラー", "想定外のエラーが起きました。", ex);
        }
    }

    private void RaiseAllCanExecuteChanged()
    {
        RecordCommand.RaiseCanExecuteChanged();
        PauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        ChangeFolderCommand.RaiseCanExecuteChanged();
        PlayRecordingCommand.RaiseCanExecuteChanged();
        RenameRecordingCommand.RaiseCanExecuteChanged();
        DeleteRecordingCommand.RaiseCanExecuteChanged();
        ConvertToMp3Command.RaiseCanExecuteChanged();
        EditRecordingCommand.RaiseCanExecuteChanged();
        ApplyEffectsToFileCommand.RaiseCanExecuteChanged();
        CancelProcessingCommand.RaiseCanExecuteChanged();
        TakeComp.RaiseAllCanExecuteChanged();
    }

    /// <summary>テイク録音に、入力デバイス・形式・録音フォルダを貸す。</summary>
    private sealed class TakeCompHost(RecorderViewModel owner) : ITakeCompHost
    {
        public bool CanStartLoopRecording => owner._state == RecordingState.Stopped && !owner._isProcessing;

        public RecordingFormat Format => owner.CurrentFormat;

        public string RecordingFolder => owner._library.Folder;

        public bool EnsureInput() => owner.EnsureInput();

        public void StopInputIfIdle() => owner.StopInputIfIdle();

        public void OnLoopRecordingChanged()
        {
            owner.OnPropertyChanged(nameof(CanChangeFormat));
            owner.RecordCommand.RaiseCanExecuteChanged();
            owner.ChangeFolderCommand.RaiseCanExecuteChanged();
        }

        public void OnCompExported(string path)
        {
            // 書き出したファイルは録音フォルダの直下にあるので、一覧に必ず出る
            owner.RefreshRecordings();
            owner.SelectedRecording = owner.Recordings.FirstOrDefault(r => r.FilePath == path);
        }
    }

    /// <summary>進み具合を UI スレッドへ渡す。</summary>
    private sealed class DispatcherProgress(ModeContext context, Action<double> report) : IProgress<double>
    {
        public void Report(double value) => context.Dispatcher.Post(() => report(value));
    }
}

/// <summary>音を素通しし、読み終わったら1回だけ知らせる（試聴の終わりを知るため）。Read は音声スレッドの1か所からだけ呼ばれる。</summary>
public sealed class EndNotifyingSampleProvider(ISampleProvider source, Action ended) : ISampleProvider
{
    private int _notified;

    /// <inheritdoc />
    public WaveFormat WaveFormat => source.WaveFormat;

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        // 知らせたあとはファイルが閉じられるので、元の音源には触らない
        if (Volatile.Read(ref _notified) != 0)
        {
            return 0;
        }

        int read = source.Read(buffer);
        if (read == 0)
        {
            Volatile.Write(ref _notified, 1);
            ended();
        }

        return read;
    }
}
