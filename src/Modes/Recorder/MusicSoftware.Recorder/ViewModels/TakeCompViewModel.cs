using System.Collections.ObjectModel;
using System.Globalization;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Recorder.Comping;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.Recording;
using NAudio.Wave;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Recorder.ViewModels;

/// <summary>テイク録音が録音画面から借りるもの（入力デバイス・形式・録音フォルダなど）。</summary>
public interface ITakeCompHost
{
    /// <summary>入力が止まっていれば開く。開けなければ false。</summary>
    bool EnsureInput();

    /// <summary>使っていなければ入力を止める。</summary>
    void StopInputIfIdle();

    /// <summary>ループ録音を始めてよいか（通常の録音中・処理中でない）</summary>
    bool CanStartLoopRecording { get; }

    /// <summary>今の録音形式</summary>
    RecordingFormat Format { get; }

    /// <summary>録音フォルダ</summary>
    string RecordingFolder { get; }

    /// <summary>ループ録音の開始・停止を知らせる（ボタンの状態を更新するため）。</summary>
    void OnLoopRecordingChanged();

    /// <summary>完成版を書き出した（録音一覧を更新するため）。</summary>
    void OnCompExported(string path);
}

/// <summary>区間の選択の要求（画面のドラッグから）。</summary>
/// <param name="Take">テイク番号</param>
/// <param name="StartRatio">始まり（0～1）</param>
/// <param name="EndRatio">終わり（0～1）</param>
public sealed record CompRangeRequest(int Take, double StartRatio, double EndRatio);

/// <summary>テイクのレーン1本（画面表示用）。</summary>
public sealed class TakeLaneViewModel : ObservableObject
{
    private bool _isUsed;

    /// <summary>作成する。</summary>
    public TakeLaneViewModel(int take, long frames, float[] peaks)
    {
        Take = take;
        Frames = frames;
        Peaks = peaks;
    }

    /// <summary>テイク番号</summary>
    public int Take { get; }

    /// <summary>表示名</summary>
    public string Name => string.Create(CultureInfo.InvariantCulture, $"テイク {Take}");

    /// <summary>長さ（フレーム）</summary>
    public long Frames { get; }

    /// <summary>波形</summary>
    public float[] Peaks { get; }

    /// <summary>完成版で使っているか</summary>
    public bool IsUsed
    {
        get => _isUsed;
        set => SetProperty(ref _isUsed, value);
    }
}

/// <summary>
/// テイク録音（ループ録音・テイクフォルダ・コンピング）の ViewModel。録音・エフェクト画面の中で切り替えて使う。
/// </summary>
public sealed class TakeCompViewModel : ObservableObject, IDisposable
{
    /// <summary>設定の保存先</summary>
    public const string SettingsSection = ModeIds.Recorder + ".takes";

    /// <summary>波形の区間数</summary>
    public const int PeakBins = 600;

    private const string IdleStatus = "停止中";

    private readonly ModeContext _context;
    private readonly RecorderPlatform _platform;
    private readonly ITakeCompHost _host;
    private readonly LoopSettings _settings;
    private readonly TakeRecorder _recorder;
    private readonly TakeFolderStore _store;
    private readonly Dictionary<int, float[]> _takeData = new();
    private IDisposable? _clickHandle;
    private IDisposable? _backingHandle;
    private IDisposable? _previewHandle;
    private LoopingBufferProvider? _preview;
    private LoopSettings? _recordingSettings;
    private int _recordingRate;
    private bool _isLoopRecording;
    private bool _isStopping;
    private RecordingSpaceMonitor? _spaceMonitor;
    private string _statusText = IdleStatus;
    private TakeFolderEntry? _selectedFolder;
    private string? _currentFolder;
    private TakeFolder? _info;
    private CompSelection? _selection;
    private IReadOnlyList<CompSegment> _segments = Array.Empty<CompSegment>();
    private float[] _compPeaks = Array.Empty<float>();
    private int _previewTake = -1;
    private double _playheadRatio;
    private bool _disposed;

    /// <summary>作成する。</summary>
    public TakeCompViewModel(ModeContext context, RecorderPlatform platform, ITakeCompHost host)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _settings = context.Settings.Load<LoopSettings>(SettingsSection).Normalized();
        _recorder = new TakeRecorder(platform.FileSystem);
        _store = new TakeFolderStore(platform.FileSystem);

        StartCommand = new RelayCommand(Start, CanStart);
        StopCommand = new RelayCommand(() => RunSafe(StopLoopRecordingAsync), () => _isLoopRecording);
        ChooseBackingCommand = new RelayCommand(ChooseBacking, () => !_isLoopRecording);
        ClearBackingCommand = new RelayCommand(ClearBacking, () => !_isLoopRecording && _settings.BackingFile is not null);
        PlayCompCommand = new RelayCommand(() => TogglePreview(0), () => _selection is not null && !_isLoopRecording);
        PlayTakeCommand = new RelayCommand(p => TogglePreview(((TakeLaneViewModel)p!).Take), p => p is TakeLaneViewModel && !_isLoopRecording);
        UseWholeTakeCommand = new RelayCommand(p => UseWholeTake(((TakeLaneViewModel)p!).Take), p => p is TakeLaneViewModel && _selection is not null);
        AssignCommand = new RelayCommand(p => Assign((CompRangeRequest)p!), p => p is CompRangeRequest && _selection is not null);
        ExportCommand = new RelayCommand(Export, () => _selection is not null && !_isLoopRecording);
        OpenFolderCommand = new RelayCommand(OpenSelectedFolder, () => _selectedFolder is not null && !_isLoopRecording);
        RefreshFoldersCommand = new RelayCommand(RefreshFolders);
    }

    // ───────────── ループの設定 ─────────────

    /// <summary>テンポ（BPM）</summary>
    public int Bpm
    {
        get => _settings.Bpm;
        set => SetSetting(Math.Clamp(value, LoopSettings.MinBpm, LoopSettings.MaxBpm), _settings.Bpm, v => _settings.Bpm = v);
    }

    /// <summary>1小節の拍数</summary>
    public int BeatsPerBar
    {
        get => _settings.BeatsPerBar;
        set => SetSetting(Math.Clamp(value, LoopSettings.MinBeatsPerBar, LoopSettings.MaxBeatsPerBar), _settings.BeatsPerBar, v => _settings.BeatsPerBar = v);
    }

    /// <summary>ループの小節数</summary>
    public int Bars
    {
        get => _settings.Bars;
        set => SetSetting(Math.Clamp(value, LoopSettings.MinBars, LoopSettings.MaxBars), _settings.Bars, v => _settings.Bars = v);
    }

    /// <summary>カウントイン（小節）</summary>
    public int CountInBars
    {
        get => _settings.CountInBars;
        set => SetSetting(Math.Clamp(value, 0, LoopSettings.MaxCountInBars), _settings.CountInBars, v => _settings.CountInBars = v);
    }

    /// <summary>出力の遅れ＋入力の遅れを自動で補正するか</summary>
    public bool AutoLatency
    {
        get => _settings.AutoLatency;
        set
        {
            if (_settings.AutoLatency != value)
            {
                _settings.AutoLatency = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>今の出力の遅れ＋入力の遅れ（ミリ秒）。入力を開いていなければ出力の分だけ</summary>
    public double AutoLatencyMs =>
        _context.AudioOutput.Latency.TotalMilliseconds + _context.AudioInput.Latency.TotalMilliseconds;

    /// <summary>遅れ補正の手動調整（ミリ秒）</summary>
    public int LatencyMs
    {
        get => _settings.LatencyMs;
        set => SetSetting(Math.Clamp(value, 0, LoopSettings.MaxLatencyMs), _settings.LatencyMs, v => _settings.LatencyMs = v);
    }

    /// <summary>ループ中もクリックを鳴らすか（カウントインは常に鳴らす）</summary>
    public bool ClickEnabled
    {
        get => _settings.ClickEnabled;
        set
        {
            if (_settings.ClickEnabled != value)
            {
                _settings.ClickEnabled = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>区間を拍にそろえるか</summary>
    public bool SnapToBeat
    {
        get => _settings.SnapToBeat;
        set
        {
            if (_settings.SnapToBeat != value)
            {
                _settings.SnapToBeat = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>選べる拍数</summary>
    public IReadOnlyList<int> BeatsPerBarOptions { get; } = Enumerable.Range(LoopSettings.MinBeatsPerBar, LoopSettings.MaxBeatsPerBar - LoopSettings.MinBeatsPerBar + 1).ToList();

    /// <summary>選べる小節数</summary>
    public IReadOnlyList<int> BarOptions { get; } = Enumerable.Range(LoopSettings.MinBars, LoopSettings.MaxBars).ToList();

    /// <summary>選べるカウントイン</summary>
    public IReadOnlyList<int> CountInOptions { get; } = Enumerable.Range(0, LoopSettings.MaxCountInBars + 1).ToList();

    /// <summary>ループの長さの表示（例「4/4拍子 4小節 = 8.0秒」）</summary>
    public string LoopInfoText => _settings.IsLoopLengthAllowed
        ? string.Create(CultureInfo.InvariantCulture, $"{_settings.BeatsPerBar}拍子 {_settings.Bars}小節 = {_settings.LoopSeconds:0.0}秒")
        : string.Create(CultureInfo.InvariantCulture, $"{_settings.LoopSeconds:0.0}秒：1周は{LoopSettings.MaxLoopSeconds:0}秒までにしてください");

    /// <summary>伴奏ファイルの名前（なければ「なし」）</summary>
    public string BackingName => _settings.BackingFile is null ? "なし" : Path.GetFileName(_settings.BackingFile);

    /// <summary>設定を変えられるか（ループ録音中は変えられない）</summary>
    public bool CanEditSettings => !_isLoopRecording;

    /// <summary>伴奏ファイルを選ぶ</summary>
    public RelayCommand ChooseBackingCommand { get; }

    /// <summary>伴奏をなしにする</summary>
    public RelayCommand ClearBackingCommand { get; }

    // ───────────── ループ録音 ─────────────

    /// <summary>ループ録音中か</summary>
    public bool IsLoopRecording
    {
        get => _isLoopRecording;
        private set
        {
            // 呼ばれるのは状態が変わるときだけ
            _isLoopRecording = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanEditSettings));
            RaiseAllCanExecuteChanged();
            _host.OnLoopRecordingChanged();
        }
    }

    /// <summary>状態の表示（例「テイク 2 録音中（3小節 1拍）」）</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>ループ録音を始める</summary>
    public RelayCommand StartCommand { get; }

    /// <summary>ループ録音を止める</summary>
    public RelayCommand StopCommand { get; }

    // ───────────── テイクフォルダ ─────────────

    /// <summary>テイクフォルダの一覧（新しい順）</summary>
    public ObservableCollection<TakeFolderEntry> Folders { get; } = new();

    /// <summary>一覧で選んでいるフォルダ</summary>
    public TakeFolderEntry? SelectedFolder
    {
        get => _selectedFolder;
        set
        {
            if (SetProperty(ref _selectedFolder, value))
            {
                OpenFolderCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>開いているフォルダの名前（なければ空）</summary>
    public string CurrentFolderName => _currentFolder is null ? "" : Path.GetFileName(_currentFolder);

    /// <summary>開いているフォルダのパス</summary>
    public string? CurrentFolderPath => _currentFolder;

    /// <summary>フォルダを開いているか</summary>
    public bool HasFolder => _selection is not null;

    /// <summary>選んだフォルダを開く</summary>
    public RelayCommand OpenFolderCommand { get; }

    /// <summary>一覧を取り直す</summary>
    public RelayCommand RefreshFoldersCommand { get; }

    // ───────────── コンピング ─────────────

    /// <summary>テイクのレーン（上から テイク1, 2, …）</summary>
    public ObservableCollection<TakeLaneViewModel> Lanes { get; } = new();

    /// <summary>完成版の区間</summary>
    public IReadOnlyList<CompSegment> Segments
    {
        get => _segments;
        private set => SetProperty(ref _segments, value);
    }

    /// <summary>完成版の波形</summary>
    public float[] CompPeaks
    {
        get => _compPeaks;
        private set => SetProperty(ref _compPeaks, value);
    }

    /// <summary>完成版の長さ（フレーム）</summary>
    public long LengthFrames => _info?.LoopFrames ?? 0;

    /// <summary>1拍のフレーム数（グリッド表示用）</summary>
    public long BeatFrames => _info?.BeatFrames ?? 0;

    /// <summary>1小節の拍数（グリッド表示用）</summary>
    public int FolderBeatsPerBar => _info?.BeatsPerBar ?? 4;

    /// <summary>つなぎ目のクロスフェード（ミリ秒、0～50）</summary>
    public int CrossfadeMs
    {
        get => _info?.CrossfadeMs ?? CompRenderer.DefaultCrossfadeMs;
        set
        {
            if (_info is null)
            {
                return;
            }

            int v = Math.Clamp(value, 0, 50);
            if (_info.CrossfadeMs != v)
            {
                _info.CrossfadeMs = v;
                OnPropertyChanged();
                SaveSelection();
                RestartPreviewIfPlaying();
            }
        }
    }

    /// <summary>試聴中のもの（-1 なし、0 完成版、1～ テイク）</summary>
    public int PreviewTake
    {
        get => _previewTake;
        private set
        {
            if (SetProperty(ref _previewTake, value))
            {
                OnPropertyChanged(nameof(IsPreviewing));
                OnPropertyChanged(nameof(PreviewText));
            }
        }
    }

    /// <summary>試聴中か</summary>
    public bool IsPreviewing => _previewTake >= 0;

    /// <summary>試聴の表示</summary>
    public string PreviewText => _previewTake switch
    {
        < 0 => "",
        0 => "完成版を試聴中",
        _ => string.Create(CultureInfo.InvariantCulture, $"テイク {_previewTake} を試聴中"),
    };

    /// <summary>試聴の位置（0～1）</summary>
    public double PlayheadRatio
    {
        get => _playheadRatio;
        private set => SetProperty(ref _playheadRatio, value);
    }

    /// <summary>完成版を試聴／停止</summary>
    public RelayCommand PlayCompCommand { get; }

    /// <summary>テイクを試聴／停止（引数はレーン）</summary>
    public RelayCommand PlayTakeCommand { get; }

    /// <summary>そのテイクを全体に使う（引数はレーン）</summary>
    public RelayCommand UseWholeTakeCommand { get; }

    /// <summary>区間にテイクを使う（引数は CompRangeRequest）</summary>
    public RelayCommand AssignCommand { get; }

    /// <summary>完成版を WAV に書き出して録音一覧へ</summary>
    public RelayCommand ExportCommand { get; }

    // ───────────── 入力・時間の更新 ─────────────

    /// <summary>入力のサンプル（入力スレッドから）</summary>
    public void OnInput(ReadOnlySpan<float> samples) => _recorder.Write(samples);

    /// <summary>
    /// 定期的に呼ぶ（画面のタイマー、UI スレッド）。録音中の表示と試聴の位置を更新し、テイクの上限で止める。
    /// </summary>
    public void Tick()
    {
        // ループ録音の設定は録音中だけある
        if (_recordingSettings is LoopSettings settings)
        {
            if (_recorder.IsFull && !_isStopping)
            {
                RunSafe(async () =>
                {
                    await StopLoopRecordingAsync();
                    _context.Status.ReportWarning($"テイクが上限（{TakeRecorder.MaxTakes}）に達したので、ループ録音を止めました。");
                });
                return;
            }

            if (CheckSpace(TimeSpan.FromSeconds(_recorder.InputFrames / (double)_recordingRate)))
            {
                return;
            }

            LoopPosition p = LoopPosition.From(
                _recorder.InputFrames,
                settings.CountInFrames(_recordingRate),
                settings.LoopFrames(_recordingRate),
                settings.BeatFrames(_recordingRate),
                settings.BeatsPerBar);
            StatusText = p.IsCountIn
                ? $"カウントイン {p.Bar}-{p.Beat}"
                : $"テイク {p.Take} 録音中（{p.Bar}小節 {p.Beat}拍）";
        }

        if (_preview is not null)
        {
            PlayheadRatio = _preview.LoopRatio;
        }
    }

    /// <summary>
    /// ループ録音中の空き容量を確かめる。少なくなったら知らせ、ほとんど無くなったら止めて保存する（止めたら true）。
    /// </summary>
    private bool CheckSpace(TimeSpan elapsed)
    {
        if (_spaceMonitor is not { } monitor)
        {
            return false;
        }

        switch (monitor.Check(elapsed))
        {
            case RecordingSpaceSignal.Low:
                _context.Status.ReportWarning(monitor.LowMessage("ループ録音"));
                return false;
            case RecordingSpaceSignal.Critical:
                RunSafe(async () =>
                {
                    await StopLoopRecordingAsync();
                    _context.Dialogs.ShowError("テイク録音", RecordingSpaceMonitor.CriticalMessage("ループ録音"));
                });
                return true;
            default:
                return false;
        }
    }

    // ───────────── 録音画面から ─────────────

    /// <summary>テイクフォルダの一覧を取り直す。</summary>
    public void RefreshFolders()
    {
        Folders.Clear();
        try
        {
            foreach (TakeFolderEntry e in _store.List(TakeFolderStore.RootOf(_host.RecordingFolder)))
            {
                Folders.Add(e);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("テイクフォルダの一覧を取得できませんでした", ex);
        }

        SelectedFolder = Folders.FirstOrDefault(f => f.Path == _currentFolder);
    }

    /// <summary>設定を保存する。</summary>
    public void SaveState() => _context.Settings.Save(SettingsSection, _settings);

    /// <summary>ループ録音を止めて、テイクフォルダを保存して開く。</summary>
    public async Task StopLoopRecordingAsync()
    {
        if (!_isLoopRecording || _isStopping)
        {
            return;
        }

        _isStopping = true;
        try
        {
            StopLoopSound();
            // ループ録音中なので、録音の結果は必ずある
            TakeRecordingResult result = (await _recorder.StopAsync())!;
            _spaceMonitor = null;
            LoopSettings settings = _recordingSettings!;
            int rate = _recordingRate;
            _recordingSettings = null;
            IsLoopRecording = false;
            StatusText = IdleStatus;
            _host.StopInputIfIdle();
            if (result.Failure is Exception failure)
            {
                _context.Logger.Error("テイクの書き込みに失敗しました", failure);
                _context.Dialogs.ShowError("テイク録音", $"テイクの保存中にエラーが起きました。保存できたテイクだけ残します。\n{failure.Message}");
            }

            if (result.Takes.Count == 0)
            {
                _context.Status.ReportWarning("テイクがありませんでした（録音が短すぎます）。");
                return;
            }

            RecordingFormat format = _host.Format;
            var info = new TakeFolder
            {
                SampleRate = rate,
                Channels = format.Channels,
                BitDepth = format.BitDepth,
                LoopFrames = settings.LoopFrames(rate),
                Bpm = settings.Bpm,
                BeatsPerBar = settings.BeatsPerBar,
                Bars = settings.Bars,
                Takes = result.Takes.ToList(),
            };

            // 最初は最後のテイクを全体に使う（いちばん新しい演奏）
            info.Comp = new CompSelection(info.LoopFrames, info.Takes[^1].Index).Segments.ToList();
            _store.Save(result.Folder, info);
            Open(result.Folder);
            RefreshFolders();
            _context.Status.Report($"テイクを{result.Takes.Count}本保存しました: {Path.GetFileName(result.Folder)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Error("テイクフォルダを保存できませんでした", ex);
            _context.Dialogs.ShowError("テイク録音", $"テイクフォルダを保存できませんでした。\n{ex.Message}");
        }
        finally
        {
            _isStopping = false;
        }
    }

    /// <summary>テイクフォルダを開く（テイクを読み込んで波形と選択を表示する）。</summary>
    public bool Open(string folder)
    {
        StopPreview();
        TakeFolder info;
        var data = new Dictionary<int, float[]>();
        try
        {
            info = _store.Load(folder);
            foreach (TakeInfo t in info.Takes)
            {
                using IAudioFile file = _platform.FileOpener.Open(Path.Combine(folder, t.FileName));
                LoadedAudio audio = AudioLoader.ReadAll(file.Samples, info.LoopFrames);
                data[t.Index] = audio.Channels == info.Channels ? audio.Samples : Remap(audio, info.Channels);
            }
        }
        catch (TakeFolderException ex)
        {
            _context.Dialogs.ShowError("テイクフォルダ", ex.Message);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or ArgumentException)
        {
            _context.Logger.Warn("テイクを読み込めませんでした", ex);
            _context.Dialogs.ShowError("テイクフォルダ", $"テイクを読み込めませんでした。\n{ex.Message}");
            return false;
        }

        _info = info;
        _currentFolder = folder;
        _takeData.Clear();
        foreach ((int take, float[] samples) in data)
        {
            _takeData[take] = samples;
        }

        int fallback = info.Takes[^1].Index;
        _selection = CompSelection.FromSegments(info.LoopFrames, info.Comp.Where(s => _takeData.ContainsKey(s.Take)), fallback);
        Lanes.Clear();
        foreach (TakeInfo t in info.Takes.OrderBy(t => t.Index))
        {
            Lanes.Add(new TakeLaneViewModel(t.Index, t.Frames, WaveformPeaks.Compute(_takeData[t.Index], info.Channels, info.LoopFrames, PeakBins)));
        }

        OnPropertyChanged(nameof(CurrentFolderName));
        OnPropertyChanged(nameof(CurrentFolderPath));
        OnPropertyChanged(nameof(HasFolder));
        OnPropertyChanged(nameof(LengthFrames));
        OnPropertyChanged(nameof(BeatFrames));
        OnPropertyChanged(nameof(FolderBeatsPerBar));
        OnPropertyChanged(nameof(CrossfadeMs));
        UpdateComp();
        RaiseAllCanExecuteChanged();
        return true;
    }

    /// <summary>区間 [開始, 終了)（0～1）にテイクを使う。拍にそろえる設定なら拍の境目にそろえる。</summary>
    public void Assign(CompRangeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_selection is null || !_takeData.ContainsKey(request.Take))
        {
            return;
        }

        long length = _selection.Length;
        long snap = _settings.SnapToBeat ? BeatFrames : 0;
        double a = Math.Min(request.StartRatio, request.EndRatio);
        double b = Math.Max(request.StartRatio, request.EndRatio);
        long start = CompGrid.RatioToFrame(a, length, snap);
        long end = CompGrid.RatioToFrame(b, length, snap);
        if (start == end && snap > 1)
        {
            // 1拍より短いドラッグ（クリック）は、その拍全体にする
            start = Math.Min((long)(Math.Clamp(a, 0, 1) * length) / snap * snap, Math.Max(0, length - 1) / snap * snap);
            end = Math.Min(start + snap, length);
        }

        if (_selection.Assign(start, end, request.Take))
        {
            SaveSelection();
            UpdateComp();
            RestartPreviewIfPlaying();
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
        StopLoopSound();
        StopPreview();
        _recorder.Dispose();
    }

    // ───────────── 内部 ─────────────

    private bool CanStart() => !_isLoopRecording && _host.CanStartLoopRecording;

    private void Start()
    {
        LoopSettings settings = _settings.Normalized();
        if (!settings.IsLoopLengthAllowed)
        {
            _context.Dialogs.ShowError("テイク録音", $"ループ1周が長すぎます（{LoopSettings.MaxLoopSeconds:0}秒まで）。テンポを上げるか、小節数を減らしてください。");
            return;
        }

        if (!_host.EnsureInput())
        {
            return;
        }

        StopPreview();
        RecordingFormat format = _host.Format;
        int rate = _context.AudioInput.CurrentFormat?.SampleRate ?? format.SampleRate;
        int inputChannels = _context.AudioInput.CurrentFormat?.Channels ?? format.Channels;
        RecordingFormat fileFormat = format with { SampleRate = rate };

        // テイクの上限まで録ったときの量を目安に、足りないおそれがあれば始める前に尋ねる（Issue #183）
        double seconds = (settings.CountInFrames(rate) + (settings.LoopFrames(rate) * TakeRecorder.MaxTakes)) / (double)rate;
        if (!FreeSpaceCheck.ConfirmEnough(_context.FreeSpace, _context.Dialogs, "テイク録音", $"ループ録音（テイク {TakeRecorder.MaxTakes} 本）",
                TakeFolderStore.RootOf(_host.RecordingFolder), FreeSpaceCheck.PcmBytes(seconds, rate, fileFormat.Channels, Math.Max(1, fileFormat.BitDepth / 8))))
        {
            _host.StopInputIfIdle();
            return;
        }

        LoopingBufferProvider? backing = null;
        if (settings.BackingFile is string backingPath)
        {
            backing = LoadBacking(backingPath, settings);
            if (backing is null)
            {
                return;
            }
        }

        string folder;
        try
        {
            folder = _store.CreateNew(TakeFolderStore.RootOf(_host.RecordingFolder), _platform.Clock());
            _recorder.Start(folder, settings, fileFormat, inputChannels, AutoLatencyMs);
            _spaceMonitor = new RecordingSpaceMonitor(_context.FreeSpace, folder, fileFormat.BytesPerSecond);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _context.Logger.Error("ループ録音を開始できませんでした", ex);
            _context.Dialogs.ShowError("テイク録音", $"ループ録音を開始できませんでした。\n{ex.Message}");
            _host.StopInputIfIdle();
            return;
        }

        // クリックと伴奏は録音の開始と同時に鳴らし始める（聞こえる音とのずれは遅れ補正でそろえる）
        long? clickLimit = settings.ClickEnabled ? null : settings.CountInFrames(rate);
        if (clickLimit is not 0)
        {
            _clickHandle = TryAddSource(new ClickSampleProvider(rate, settings.BeatFrames(rate), settings.BeatsPerBar, clickLimit), "テイク録音のクリック");
        }

        if (backing is not null)
        {
            _backingHandle = TryAddSource(backing, "テイク録音の伴奏");
        }

        _recordingSettings = settings;
        _recordingRate = rate;
        IsLoopRecording = true;
        StatusText = settings.CountInBars > 0 ? "カウントイン 1-1" : "テイク 1 録音中（1小節 1拍）";
        _context.Status.Report($"ループ録音を開始しました: {Path.GetFileName(folder)}（遅れ補正 {settings.TotalLatencyMs(AutoLatencyMs):0}ms）");
    }

    private LoopingBufferProvider? LoadBacking(string path, LoopSettings settings)
    {
        try
        {
            using IAudioFile file = _platform.FileOpener.Open(path);
            int rate = file.Samples.WaveFormat.SampleRate;
            LoadedAudio audio = AudioLoader.ReadAll(file.Samples, settings.LoopFrames(rate));
            return new LoopingBufferProvider(audio.Samples, rate, audio.Channels, settings.CountInFrames(rate), settings.LoopFrames(rate));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            _context.Logger.Warn("伴奏ファイルを読み込めませんでした", ex);
            _context.Dialogs.ShowError("テイク録音", $"伴奏ファイルを読み込めませんでした。伴奏を選び直すか「なし」にしてください。\n{ex.Message}");
            return null;
        }
    }

    private IDisposable? TryAddSource(ISampleProvider source, string name)
    {
        try
        {
            return _context.AudioOutput.AddSource(source, name);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            _context.Logger.Warn($"{name}を鳴らせませんでした", ex);
            return null;
        }
    }

    private void StopLoopSound()
    {
        _clickHandle?.Dispose();
        _backingHandle?.Dispose();
        _clickHandle = null;
        _backingHandle = null;
    }

    private void ChooseBacking()
    {
        IReadOnlyList<string> files = _context.Dialogs.OpenFiles("伴奏のファイルを開く", _platform.FileOpener.DialogFilter, false);
        if (files.Count == 0)
        {
            return;
        }

        _settings.BackingFile = files[0];
        OnPropertyChanged(nameof(BackingName));
        ClearBackingCommand.RaiseCanExecuteChanged();
    }

    private void ClearBacking()
    {
        _settings.BackingFile = null;
        OnPropertyChanged(nameof(BackingName));
        ClearBackingCommand.RaiseCanExecuteChanged();
    }

    private void OpenSelectedFolder() => Open(_selectedFolder!.Path);

    private void UseWholeTake(int take)
    {
        if (_selection!.Assign(0, _selection.Length, take))
        {
            SaveSelection();
            UpdateComp();
            RestartPreviewIfPlaying();
        }
    }

    private void UpdateComp()
    {
        Segments = _selection!.Segments.ToList();
        IReadOnlyList<int> used = _selection.UsedTakes();
        foreach (TakeLaneViewModel lane in Lanes)
        {
            lane.IsUsed = used.Contains(lane.Take);
        }

        CompPeaks = WaveformPeaks.Compute(RenderComp(), _info!.Channels, _info.LoopFrames, PeakBins);
    }

    private float[] RenderComp() =>
        CompRenderer.Render(_takeData, _info!.Channels, _selection!, CompRenderer.MsToFrames(_info.CrossfadeMs, _info.SampleRate));

    private void SaveSelection()
    {
        _info!.Comp = _selection!.Segments.ToList();
        try
        {
            _store.Save(_currentFolder!, _info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("テイクの選択を保存できませんでした", ex);
            _context.Status.ReportError("テイクの選択を保存できませんでした。");
        }
    }

    private void TogglePreview(int take)
    {
        if (_previewTake == take)
        {
            StopPreview();
            return;
        }

        if (OutputDeviceCheck.EnsureReady(_context))
        {
            StartPreview(take);
        }
    }

    private void StartPreview(int take)
    {
        StopPreview();
        float[] samples = take == 0 ? RenderComp() : _takeData[take];
        var provider = new LoopingBufferProvider(samples, _info!.SampleRate, _info.Channels, 0, _info.LoopFrames);
        _previewHandle = TryAddSource(provider, "テイクの試聴");
        if (_previewHandle is null)
        {
            _context.Status.ReportError("試聴できませんでした。");
            return;
        }

        _preview = provider;
        PreviewTake = take;
    }

    private void RestartPreviewIfPlaying()
    {
        if (_previewTake >= 0)
        {
            StartPreview(_previewTake);
        }
    }

    private void StopPreview()
    {
        _previewHandle?.Dispose();
        _previewHandle = null;
        _preview = null;
        PreviewTake = -1;
        PlayheadRatio = 0;
    }

    private void Export()
    {
        string folder = _host.RecordingFolder;
        try
        {
            _platform.FileSystem.CreateDirectory(folder);
            string baseName = "コンプ_" + CurrentFolderName;
            string path = Path.Combine(folder, baseName + ".wav");
            for (int n = 2; _platform.FileSystem.FileExists(path); n++)
            {
                path = Path.Combine(folder, $"{baseName}_{n}.wav");
            }

            float[] samples = RenderComp();
            using (Stream stream = _platform.FileSystem.Create(path))
            {
                using var writer = new WaveFileWriter(stream, new WaveFormat(_info!.SampleRate, _info.BitDepth is 16 or 24 ? _info.BitDepth : 16, _info.Channels));
                writer.WriteSamples(samples, 0, samples.Length);
            }

            _host.OnCompExported(path);
            _context.Status.Report($"完成版を書き出しました: {Path.GetFileName(path)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Error("完成版を書き出せませんでした", ex);
            _context.Dialogs.ShowError("テイク録音", $"完成版を書き出せませんでした。\n{ex.Message}");
        }
    }

    private void SetSetting(int value, int current, Action<int> set, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (value == current)
        {
            return;
        }

        set(value);
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(LoopInfoText));
    }

    private static float[] Remap(LoadedAudio audio, int channels)
    {
        var result = new float[audio.Frames * channels];
        ChannelMapper.Map(audio.Samples, audio.Channels, result, channels);
        return result;
    }

    private async void RunSafe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _context.Logger.Error("テイク録音で想定外のエラーが起きました", ex);
            _context.Dialogs.ShowError("エラー", $"想定外のエラーが起きました。\n{ex.Message}");
        }
    }

    /// <summary>ボタンの押せる・押せないを更新する（録音画面の状態が変わったときにも呼ぶ）。</summary>
    public void RaiseAllCanExecuteChanged()
    {
        StartCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        ChooseBackingCommand.RaiseCanExecuteChanged();
        ClearBackingCommand.RaiseCanExecuteChanged();
        PlayCompCommand.RaiseCanExecuteChanged();
        PlayTakeCommand.RaiseCanExecuteChanged();
        UseWholeTakeCommand.RaiseCanExecuteChanged();
        AssignCommand.RaiseCanExecuteChanged();
        ExportCommand.RaiseCanExecuteChanged();
        OpenFolderCommand.RaiseCanExecuteChanged();
    }
}
