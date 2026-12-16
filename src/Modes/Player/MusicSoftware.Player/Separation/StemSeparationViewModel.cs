using System.Collections.ObjectModel;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Player.Features;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Playback;

namespace MusicSoftware.Player.Separation;

/// <summary>
/// 「パート分離」画面の ViewModel。曲をボーカル・ドラム・ベース・その他（6パートならギター・ピアノも）に分けて保存し、パートごとにミュート・ソロ・音量を変えて再生する。
/// UI スレッドからだけ呼ぶこと（裏のスレッドの進み具合は UI スレッドへ移してから反映する）。
/// </summary>
public sealed class StemSeparationViewModel : ObservableObject, IDisposable
{
    /// <summary>設定の区画</summary>
    public const string SettingsSection = "player.stems";

    /// <summary>利用上の注意（初回の同意のあとは画面に出さず、「ヘルプ → 利用上の注意」で読める）</summary>
    public const string NoticeText =
        "AI で音を分けるため、ほかのパートの音が少し残ることがあります。分離した音も元の曲の著作権の対象です。個人で楽しむ範囲で使ってください。";

    private const string DialogTitle = "パート分離";

    /// <summary>速度の刻み（プレイヤーと同じ 0.05 倍）</summary>
    private const double SpeedStep = 0.05;

    /// <summary>残り時間を出し始める進み具合（はじめは見積もりがぶれるため）</summary>
    private const double MinProgressForEstimate = 0.05;

    private readonly ModeContext _context;
    private readonly StemSeparationDependencies _deps;
    private readonly (Transcription.StemTrackConverterRegistry Registry, Transcription.TranscriptionServices Services)? _trackConversion;
    private readonly Action<IReadOnlyList<string>> _addToPlaylist;
    private readonly Action _pauseMainPlayer;
    private readonly StemSeparationSettings _settings;
    private readonly StemSeparationService _service;
    private readonly StemResultCatalog _catalog;
    private readonly Dictionary<StemLayout, StemModelDownloader> _downloaders;
    private readonly StemMixPlayer _player;
    private readonly ABRepeat _abRepeat = new();
    private CancellationTokenSource? _cancel;
    private IBackgroundTask? _task;
    private string? _sourcePath;
    private IReadOnlyList<string> _queued = Array.Empty<string>();
    private string _saveFolder;
    private StemVocalMode _vocalMode;
    private StemLayout _layout;
    private AiDevice _device;
    private AiThreadMode _threads;
    private bool _isWindowOpen;
    private bool _isBusy;
    private double _progressPercent;
    private bool _isIndeterminate;
    private string _statusText = string.Empty;
    private string? _resultFolder;
    private StemResultItem? _selectedResult;
    private bool _disposed;

    /// <summary>作成する。前回の保存先を読み込む。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="deps">部品</param>
    /// <param name="addToPlaylist">書き出したファイルをプレイリストへ追加する処理</param>
    /// <param name="pauseMainPlayer">パートの再生を始めるときにプレイヤーの再生を止める処理</param>
    /// <param name="trackConversion">分離したパートをトラックに変える部品（null ならトラックへの変換は使えない）</param>
    public StemSeparationViewModel(
        ModeContext context,
        StemSeparationDependencies deps,
        Action<IReadOnlyList<string>> addToPlaylist,
        Action pauseMainPlayer,
        (Transcription.StemTrackConverterRegistry Registry, Transcription.TranscriptionServices Services)? trackConversion = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
        _addToPlaylist = addToPlaylist ?? throw new ArgumentNullException(nameof(addToPlaylist));
        _pauseMainPlayer = pauseMainPlayer ?? throw new ArgumentNullException(nameof(pauseMainPlayer));
        _trackConversion = trackConversion;
        _service = new StemSeparationService(deps);
        _catalog = new StemResultCatalog(deps);
        _downloaders = StemLayouts.All.ToDictionary(l => l, l => new StemModelDownloader(deps, StemLayouts.Spec(l)));
        _player = new StemMixPlayer(context.AudioOutput, deps.OpenDecoder);
        _player.PlaybackEnded += OnPlaybackEnded;

        _settings = context.Settings.Load<StemSeparationSettings>(SettingsSection);
        _saveFolder = string.IsNullOrWhiteSpace(_settings.SaveFolder) ? deps.DefaultSaveFolder : _settings.SaveFolder;
        _vocalMode = Enum.IsDefined(_settings.VocalMode) ? _settings.VocalMode : StemVocalMode.Auto;
        _layout = Enum.IsDefined(_settings.Layout) ? _settings.Layout : StemLayout.Four;
        OnnxComputeOptions compute = _settings.ToComputeOptions();
        _device = compute.Device;
        _threads = compute.Threads;

        ChooseFileCommand = new RelayCommand(ChooseFile, () => !_isBusy);
        SeparateCommand = new RelayCommand(() => _ = SeparateAsync(), () => CanSeparate);
        CancelCommand = new RelayCommand(Cancel, () => _isBusy);
        DownloadModelCommand = new RelayCommand(() => _ = DownloadModelAsync(), () => !_isBusy && !IsModelInstalled);
        ChangeFolderCommand = new RelayCommand(ChangeFolder, () => !_isBusy);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        OpenResultCommand = new RelayCommand(OpenResult, () => !_isBusy);
        PlayPauseCommand = new RelayCommand(PlayPause, () => HasStems);
        StopCommand = new RelayCommand(Stop, () => HasStems);
        ExportMixCommand = new RelayCommand(() => _ = ExportMixAsync(), () => HasStems && !_isBusy);
        OpenSelectedResultCommand = new RelayCommand(OpenSelectedResult, () => !_isBusy && _selectedResult is not null);
        ResetPitchCommand = new RelayCommand(() => PitchSemitones = 0);
        ResetSpeedCommand = new RelayCommand(() => Speed = 1.0);
        ABRepeatCommand = new RelayCommand(PressABRepeat, () => HasStems);
        RefreshResults();
    }

    // ───────────── 表示する値 ─────────────

    /// <summary>
    /// 設定に保存した計算のしかたを読む（採譜のモデルを開くたびに呼び、パート分離の窓で選んだものを使う）。
    /// </summary>
    public static OnnxComputeOptions LoadComputeOptions(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Settings.Load<StemSeparationSettings>(SettingsSection).ToComputeOptions();
    }

    /// <summary>分離する曲</summary>
    public string? SourcePath
    {
        get => _sourcePath;
        private set
        {
            if (SetProperty(ref _sourcePath, value))
            {
                OnPropertyChanged(nameof(SourceName));
                OnPropertyChanged(nameof(SourceCount));
                RaiseCommands();
            }
        }
    }

    /// <summary>分離する曲の名前（未選択なら案内）</summary>
    public string SourceName => _sourcePath is null
        ? "（曲を選んでください）"
        : _queued.Count == 0 ? Path.GetFileName(_sourcePath) : $"{Path.GetFileName(_sourcePath)} ほか {_queued.Count} 曲";

    /// <summary>SourcePath のあとに続けて分離する曲（複数の曲を選んだとき。1曲だけなら空）</summary>
    public IReadOnlyList<string> QueuedPaths => _queued;

    /// <summary>分離する曲の数（未選択なら 0）</summary>
    public int SourceCount => _sourcePath is null ? 0 : 1 + _queued.Count;

    /// <summary>保存先</summary>
    public string SaveFolder
    {
        get => _saveFolder;
        private set => SetProperty(ref _saveFolder, value);
    }

    /// <summary>ボーカルの扱いの選択肢（自動判定・あり・なし）</summary>
    public IReadOnlyList<VocalModeOption> VocalModeOptions { get; } = StemVocalModes.All.Select(m => new VocalModeOption(m)).ToList();

    /// <summary>
    /// 選んでいるボーカルの扱い。変えると設定に保存する（処理中は変えられない）。
    /// </summary>
    public VocalModeOption SelectedVocalMode
    {
        get => VocalModeOptions.First(o => o.Mode == _vocalMode);
        set
        {
            if (value is null || _isBusy || value.Mode == _vocalMode)
            {
                return;
            }

            _vocalMode = value.Mode;
            OnPropertyChanged();
            SaveState();
        }
    }

    /// <summary>分ける細かさの選択肢（4パート・6パート）</summary>
    public IReadOnlyList<StemLayoutOption> LayoutOptions { get; } = StemLayouts.All.Select(l => new StemLayoutOption(l)).ToList();

    /// <summary>
    /// 選んでいる分ける細かさ。変えると設定に保存し、モデルの状態の表示も変える（処理中は変えられない）。
    /// </summary>
    public StemLayoutOption SelectedLayout
    {
        get => LayoutOptions.First(o => o.Layout == _layout);
        set
        {
            if (value is null || _isBusy || value.Layout == _layout)
            {
                return;
            }

            _layout = value.Layout;
            OnPropertyChanged();
            NotifyModelState();
            SaveState();
        }
    }

    /// <summary>AI の計算に使う装置の選択肢（自動・CPU だけ）</summary>
    public IReadOnlyList<AiDeviceOption> DeviceOptions { get; } = OnnxCompute.Devices.Select(d => new AiDeviceOption(d)).ToList();

    /// <summary>
    /// 選んでいる装置。変えると設定に保存する（処理中は変えられない）。採譜（トラックに変換）にも使う。
    /// </summary>
    public AiDeviceOption SelectedDevice
    {
        get => DeviceOptions.First(o => o.Device == _device);
        set
        {
            if (value is null || _isBusy || value.Device == _device)
            {
                return;
            }

            _device = value.Device;
            OnPropertyChanged();
            SaveState();
        }
    }

    /// <summary>CPU のスレッド数の選択肢（速さ優先・ほかの作業優先）</summary>
    public IReadOnlyList<AiThreadModeOption> ThreadModeOptions { get; } = OnnxCompute.ThreadModes.Select(m => new AiThreadModeOption(m)).ToList();

    /// <summary>
    /// 選んでいるスレッド数の決め方。変えると設定に保存する（処理中は変えられない。次の分離から使う）。
    /// </summary>
    public AiThreadModeOption SelectedThreadMode
    {
        get => ThreadModeOptions.First(o => o.Mode == _threads);
        set
        {
            if (value is null || _isBusy || value.Mode == _threads)
            {
                return;
            }

            _threads = value.Mode;
            OnPropertyChanged();
            SaveState();
        }
    }

    /// <summary>今の計算のしかた</summary>
    public OnnxComputeOptions ComputeOptions => new(_device, _threads);

    /// <summary>
    /// パート分離の窓が開いているか（窓が開いた・閉じたときに画面側が設定する）。
    /// 閉じている間に分離が終わったら、知らせて窓を開くか尋ねる。
    /// </summary>
    public bool IsWindowOpen
    {
        get => _isWindowOpen;
        set => SetProperty(ref _isWindowOpen, value);
    }

    /// <summary>窓を閉じている間に分離が終わり、「開く」を選んだとき（画面側が窓を開く）</summary>
    public event EventHandler? ShowWindowRequested;

    /// <summary>選んでいる細かさのモデル</summary>
    private StemModelSpec ModelSpec => StemLayouts.Spec(_layout);

    /// <summary>選んでいる細かさのモデルを取得済みか</summary>
    public bool IsModelInstalled => _downloaders[_layout].IsInstalled;

    /// <summary>モデルの状態の説明</summary>
    public string ModelStatusText => IsModelInstalled
        ? $"AI モデル：{ModelSpec.DisplayName}（取得済み）"
        : $"AI モデル：{ModelSpec.DisplayName}（未取得。初めて分離するときに取得します）";

    /// <summary>処理中か（モデルの取得・分離・書き出し）</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            // Begin（false→true）と End（true→false）からだけ呼ぶので、値は必ず変わる
            _isBusy = value;
            OnPropertyChanged();
            RaiseCommands();
        }
    }

    /// <summary>ボーカルの扱いを変えられるか（処理中でない）</summary>
    public bool CanChangeVocalMode => !_isBusy;

    /// <summary>分ける細かさを変えられるか（処理中でない）</summary>
    public bool CanChangeLayout => !_isBusy;

    /// <summary>計算のしかた（装置・スレッド数）を変えられるか（処理中でない）</summary>
    public bool CanChangeCompute => !_isBusy;

    /// <summary>分離を始められるか（処理中でなく、曲を選んでいる）</summary>
    public bool CanSeparate => !_isBusy && _sourcePath is not null;

    /// <summary>進み具合（0～100）</summary>
    public double ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    /// <summary>進み具合が分からないか</summary>
    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        private set => SetProperty(ref _isIndeterminate, value);
    }

    /// <summary>状態の説明</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>今読み込んでいる分離結果のフォルダ</summary>
    public string? ResultFolder
    {
        get => _resultFolder;
        private set => SetProperty(ref _resultFolder, value);
    }

    /// <summary>分離したパート</summary>
    public ObservableCollection<StemChannelViewModel> Stems { get; } = new();

    /// <summary>保存先の中にある分離済みの曲（新しい順）</summary>
    public ObservableCollection<StemResultItem> Results { get; } = new();

    /// <summary>分離済みの曲があるか</summary>
    public bool HasResults => Results.Count > 0;

    /// <summary>一覧で選んでいる分離済みの曲</summary>
    public StemResultItem? SelectedResult
    {
        get => _selectedResult;
        set
        {
            if (SetProperty(ref _selectedResult, value))
            {
                OpenSelectedResultCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>分離済みの曲の一覧が変わった（プレイリストの「分離済み」の印を付け直す）</summary>
    public event EventHandler? ResultsChanged;

    /// <summary>パートを読み込んでいるか</summary>
    public bool HasStems => Stems.Count > 0;

    /// <summary>パートを再生中か</summary>
    public bool IsPlaying => _player.IsPlaying;

    /// <summary>再生位置（秒）。設定するとその位置へ移る。</summary>
    public double PositionSeconds
    {
        get => _player.Position.TotalSeconds;
        set
        {
            _player.Position = TimeSpan.FromSeconds(Math.Max(0, value));
            OnPropertyChanged();
            OnPropertyChanged(nameof(PositionText));
        }
    }

    /// <summary>長さ（秒）</summary>
    public double DurationSeconds => _player.Duration.TotalSeconds;

    /// <summary>「位置 / 長さ」の表示</summary>
    public string PositionText => $"{TimeFormat.Format(_player.Position)} / {TimeFormat.Format(_player.Duration)}";

    /// <summary>キー（半音、-12～+12）。テンポは変わらない。パートを読み込み直しても引き継ぐ（設定には保存しない）。</summary>
    public int PitchSemitones
    {
        get => _player.Semitones;
        set
        {
            int clamped = Math.Clamp(value, SpeedPitchSampleProvider.MinSemitones, SpeedPitchSampleProvider.MaxSemitones);
            if (clamped != _player.Semitones)
            {
                _player.Semitones = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PitchText));
            }
        }
    }

    /// <summary>キーの表示（"+3"、"0"、"-2" など。プレイヤーと同じ）</summary>
    public string PitchText => PitchSemitones > 0 ? $"+{PitchSemitones}" : $"{PitchSemitones}";

    /// <summary>再生速度（0.50～2.00倍、0.05刻みに丸める）。キーは変わらない。パートを読み込み直しても引き継ぐ。</summary>
    public double Speed
    {
        get => _player.Speed;
        set
        {
            double rounded = Math.Round(Math.Clamp(value, SpeedPitchSampleProvider.MinSpeed, SpeedPitchSampleProvider.MaxSpeed) / SpeedStep) * SpeedStep;
            rounded = Math.Round(rounded, 2);
            if (rounded != _player.Speed)
            {
                _player.Speed = rounded;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SpeedText));
            }
        }
    }

    /// <summary>速度の表示（"0.75倍" など）</summary>
    public string SpeedText => $"{Speed:0.00}倍";

    /// <summary>A-B リピートの状態</summary>
    public ABRepeatState ABRepeatState => _abRepeat.State;

    /// <summary>A-B リピートの表示（プレイヤーと同じ）</summary>
    public string ABRepeatText => _abRepeat.State switch
    {
        ABRepeatState.PointASet => $"A={TimeFormat.Format(_abRepeat.PointA)}（B を待っています）",
        ABRepeatState.Active => $"A={TimeFormat.Format(_abRepeat.PointA)} ～ B={TimeFormat.Format(_abRepeat.PointB)}",
        _ => "A-B リピート：なし",
    };

    // ───────────── 操作 ─────────────

    /// <summary>キーを元に戻す</summary>
    public RelayCommand ResetPitchCommand { get; }

    /// <summary>速度を元に戻す</summary>
    public RelayCommand ResetSpeedCommand { get; }

    /// <summary>A-B リピート（1回目：A 地点、2回目：B 地点、3回目：解除）</summary>
    public RelayCommand ABRepeatCommand { get; }

    /// <summary>曲を選ぶ</summary>
    public RelayCommand ChooseFileCommand { get; }

    /// <summary>分離する</summary>
    public RelayCommand SeparateCommand { get; }

    /// <summary>中止する</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>モデルを取得する</summary>
    public RelayCommand DownloadModelCommand { get; }

    /// <summary>保存先を変える</summary>
    public RelayCommand ChangeFolderCommand { get; }

    /// <summary>保存先（分離結果があればそのフォルダ）を開く</summary>
    public RelayCommand OpenFolderCommand { get; }

    /// <summary>前に分離したフォルダを開いて読み込む</summary>
    public RelayCommand OpenResultCommand { get; }

    /// <summary>パートの再生・一時停止</summary>
    public RelayCommand PlayPauseCommand { get; }

    /// <summary>パートの停止</summary>
    public RelayCommand StopCommand { get; }

    /// <summary>今の聞こえ方（ミュート・ソロ・音量）で1つの WAV に書き出す</summary>
    public RelayCommand ExportMixCommand { get; }

    /// <summary>一覧で選んだ分離済みの曲を開く</summary>
    public RelayCommand OpenSelectedResultCommand { get; }

    /// <summary>
    /// 保存先の中から分離済みの曲を探し直す（窓を開いたとき・分離したとき・保存先を変えたときに呼ぶ）。
    /// 選んでいた曲が一覧に残っていれば選んだままにする。
    /// </summary>
    public void RefreshResults()
    {
        string? selected = _selectedResult?.Folder;
        Results.Clear();
        foreach (StemResultEntry entry in _catalog.List(_saveFolder))
        {
            Results.Add(new StemResultItem(entry, _deps.Time.LocalTimeZone));
        }

        SelectedResult = Results.FirstOrDefault(r => r.Folder == selected);
        OnPropertyChanged(nameof(HasResults));
        ResultsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>この曲を分離済みか（保存先の中に、記録のある結果がある。プレイリストの印に使う）</summary>
    public bool IsSeparated(string? path) =>
        !string.IsNullOrWhiteSpace(path) && _catalog.IsSeparated(Results.Select(r => r.Entry), path);

    /// <summary>分離する曲を決める（処理中や空のときは何もしない）。プレイヤーの選択中の曲を渡す。</summary>
    public void SetSource(string? path)
    {
        if (_isBusy || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        SetSourcesCore(path, Array.Empty<string>());
    }

    /// <summary>
    /// 分離する曲を複数決める（選んだ順に1曲ずつ分離する）。空・空白の項目は除く。処理中や1曲も無いときは何もしない。
    /// </summary>
    public void SetSources(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var songs = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (_isBusy || songs.Count == 0)
        {
            return;
        }

        SetSourcesCore(songs[0], songs.Skip(1).ToList());
    }

    private void SetSourcesCore(string first, IReadOnlyList<string> rest)
    {
        bool queueChanged = !_queued.SequenceEqual(rest, StringComparer.Ordinal);
        _queued = rest;
        SourcePath = first;   // 変われば名前の表示も知らせる
        if (queueChanged)
        {
            // 1曲目が同じでも、続く曲が変われば表示が変わる
            OnPropertyChanged(nameof(SourceName));
            OnPropertyChanged(nameof(QueuedPaths));
            OnPropertyChanged(nameof(SourceCount));
        }
    }
    /// <summary>
    /// 分離する前に空き容量を確かめる（Issue #183）。パートの数＋1（ボーカルをまとめるときなどの分）の
    /// float・ステレオの WAV を見積もる。曲の長さが分からなければ確かめない。足りないおそれがあれば尋ね、「いいえ」なら false。
    /// </summary>
    internal bool ConfirmSeparationSpace(string source, StemLayout layout) => ConfirmSeparationSpace([source], layout);

    /// <summary>
    /// まとめて分離するときは、選んだ曲の長さを足して1回だけ確かめる。長さが分からない曲は見積もりに入れない（1曲も分からなければ確かめない）。
    /// </summary>
    internal bool ConfirmSeparationSpace(IReadOnlyList<string> sources, StemLayout layout)
    {
        double seconds = 0;
        int known = 0;
        foreach (string source in sources)
        {
            try
            {
                using IAudioDecoder decoder = _deps.OpenDecoder(source);
                seconds += decoder.TotalTime.TotalSeconds;
                known++;
            }
            catch (Exception ex)
            {
                // 長さは見積もりに使うだけなので、どんな理由で開けなくても確かめずに進む（開けない曲は分離のところで知らせる）
                _context.Logger.Warn("空き容量の見積もりのために曲を開けませんでした", ex);
            }
        }

        if (known == 0)
        {
            return true;
        }

        int files = StemLayouts.Spec(layout).StemCount + 1;
        long required = FreeSpaceCheck.PcmBytes(seconds * files, StemModelInfo.SampleRate, 2, 4);
        return FreeSpaceCheck.ConfirmEnough(_context.FreeSpace, _context.Dialogs, DialogTitle, "パート分離", _saveFolder, required);
    }

    /// <summary>
    /// 分離する。モデルが無ければ先に取得する（確認あり）。終わったらパートを読み込む。
    /// 複数の曲を選んでいれば順に分離し（同じ曲を同じ細かさで分離済みの曲は尋ねずに飛ばす。1曲が失敗しても次へ進む）、最後に分離した曲を読み込む。
    /// </summary>
    public async Task SeparateAsync()
    {
        if (!CanSeparate || !EnsureRuntime())
        {
            return;
        }

        var songs = new List<string> { _sourcePath! };
        songs.AddRange(_queued);
        bool batch = songs.Count > 1;
        var skipped = new List<string>();
        if (!batch)
        {
            if (_catalog.FindSame(Results.Select(r => r.Entry), songs[0], _layout) is { } same && !ConfirmSeparateAgain(same))
            {
                return;
            }
        }
        else
        {
            // まとめて分離するときは PC から離れていることが多いので、確認を出さずに分離済みの曲を飛ばす
            skipped = songs.Where(p => _catalog.FindSame(Results.Select(r => r.Entry), p, _layout) is not null).ToList();
            songs = songs.Except(skipped).ToList();
            if (songs.Count == 0)
            {
                StatusText = $"選んだ {skipped.Count} 曲はすべて{StemLayouts.DisplayName(_layout)}で分離済みです。「分離済みの曲」から開けます。";
                return;
            }
        }

        if (!IsModelInstalled && !await DownloadModelAsync().ConfigureAwait(true))
        {
            return;
        }

        StemVocalMode vocalMode = _vocalMode;
        StemLayout layout = _layout;
        if (!ConfirmSeparationSpace(songs, layout))
        {
            return;
        }

        UnloadStems();
        CancellationToken token = Begin("分離の準備をしています…（AI モデルの読み込みに少し時間がかかります）", "パート分離");
        DateTimeOffset batchStarted = _deps.Time.GetUtcNow();
        var failed = new List<string>();
        StemSeparationResult? last = null;
        string notes = string.Empty;
        int done = 0;
        for (int i = 0; i < songs.Count; i++)
        {
            string source = songs[i];
            int index = i;   // 進み具合の知らせは後から届くので、その時点の i ではなくこの曲の番号を使う
            string label = batch ? $"{i + 1}/{songs.Count} 曲目「{Path.GetFileName(source)}」" : string.Empty;
            OnnxComputeOptions compute = ComputeOptions;   // GPU で失敗して CPU だけに変えたら、次の曲から CPU だけ
            string folder = _service.MakeOutputFolder(_saveFolder, source);
            DateTimeOffset started = _deps.Time.GetUtcNow();
            StemSeparationResult? result = null;
            try
            {
                await _deps.RunInBackground(() => result = _service.Separate(
                    source,
                    folder,
                    p => _context.Dispatcher.Post(() => ReportSeparation(p, started, label, (index + p) / songs.Count)),
                    token,
                    vocalMode,
                    layout,
                    compute)).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                End(batch && done > 0 ? $"分離を中止しました（{done} 曲は分離できています）。" : "分離を中止しました。");
                FinishBatch(last, notify: false);
                return;
            }
            catch (StemModelLoadException ex)
            {
                // 壊れたモデルは消して、次に分離するときに取得し直す（ほかの曲も同じモデルなので、まとめて分離するときも止める）
                _context.Logger.Error("パート分離のモデルを開けませんでした", ex);
                _deps.DeleteFile(_deps.ModelPathFor(StemLayouts.Spec(layout)));
                NotifyModelState();
                End("AI モデルを開けませんでした。");
                _context.Dialogs.ShowError(DialogTitle, ex.Message + "\nもう一度「分離する」を押すと、モデルを取得し直します。");
                FinishBatch(last, notify: false);
                return;
            }
            catch (Exception ex)
            {
                _context.Logger.Error("パート分離に失敗しました", ex);
                if (!batch)
                {
                    End("分離できませんでした。");
                    _context.Dialogs.ShowError(DialogTitle, "分離できませんでした。", ex);
                    return;
                }

                failed.Add($"{Path.GetFileName(source)}：{FailureExplainer.Explain(ex).CauseText}");
                continue;
            }

            if (result!.FallbackReason is { } reason)
            {
                // GPU で失敗した PC では次も失敗するので、次からは CPU だけで計算する（GPU を試して失敗する時間をなくす。「計算」でいつでも自動に戻せる）
                _context.Logger.Warn("パート分離の GPU を使えなかったため CPU で計算しました: " + reason.Message, reason);
                _device = AiDevice.CpuOnly;
                OnPropertyChanged(nameof(SelectedDevice));
                SaveState();
                notes = OnnxCompute.DescribeFallback(reason) + "、CPU で計算しました。次からは「CPU だけ」で計算します（「計算」で自動に戻せます）。";
            }

            done++;
            WriteRecord(result.Folder, source, layout, vocalMode);
            last = result;
            if (!batch)
            {
                TimeSpan elapsed = _deps.Time.GetUtcNow() - started;
                string device = OnnxCompute.DisplayName(result.Accelerator);
                End($"分離しました（{TimeFormat.Format(elapsed)} かかりました、計算：{device}）。" + notes + MergedNote(vocalMode, result.VocalsMerged, layout), completed: true);
                _context.Status.Report($"パート分離が終わりました（{TimeFormat.Format(elapsed)}）");
            }
        }

        if (batch)
        {
            TimeSpan elapsed = _deps.Time.GetUtcNow() - batchStarted;
            string summary = $"{done} 曲を分離しました（{TimeFormat.Format(elapsed)} かかりました）。"
                + (skipped.Count > 0 ? $"分離済みの {skipped.Count} 曲は飛ばしました。" : string.Empty)
                + (failed.Count > 0 ? $"{failed.Count} 曲は分離できませんでした。" : string.Empty)
                + notes;
            End(summary, completed: failed.Count == 0);   // 分離できなかった曲があればタスクバーでは「終わった」と知らせない
            _context.Status.Report($"パート分離が終わりました（{done} 曲、{TimeFormat.Format(elapsed)}）");
            if (failed.Count > 0)
            {
                _context.Dialogs.ShowError(DialogTitle, "分離できなかった曲があります。\n" + string.Join("\n", failed));
            }
        }

        FinishBatch(last, notify: true);
    }

    /// <summary>
    /// 分離のあと片付け。最後に分離できた曲を読み込み（無ければ何もしない）、窓を閉じていれば知らせる。
    /// </summary>
    private void FinishBatch(StemSeparationResult? last, bool notify)
    {
        if (last is null)
        {
            return;
        }

        LoadStems(last.Folder, last.Files);
        if (notify)
        {
            NotifyFinishedWhileClosed();
        }
    }

    /// <summary>
    /// 同じ曲を同じ細かさで分離済みのとき、開くか・もう一度分離するかを尋ねる。もう一度分離するなら true。
    /// 「開く」を選んだら前の結果を読み込む。
    /// </summary>
    private bool ConfirmSeparateAgain(StemResultEntry same)
    {
        string when = StemResultItem.FormatDate(same.SeparatedAtUtc, _deps.Time.LocalTimeZone);
        if (_context.Dialogs.Confirm(
            DialogTitle,
            $"「{same.SongName}」は {when} に{StemLayouts.DisplayName(_layout)}で分離済みです。\n分離した結果を開きますか？\n\n（「いいえ」を選ぶと、もう一度分離するか尋ねます）"))
        {
            LoadStems(same.Folder, same.Files);
            return false;
        }

        return _context.Dialogs.Confirm(DialogTitle, "もう一度分離しますか？\n数分かかります。前の結果は消さずに残します。");
    }

    /// <summary>分離の記録を書き、一覧を探し直す。記録を書けなくても分離の結果は使える（記録に残す）。</summary>
    private void WriteRecord(string folder, string source, StemLayout layout, StemVocalMode vocalMode)
    {
        try
        {
            _catalog.Write(folder, source, layout, vocalMode, _deps.Time.GetUtcNow().UtcDateTime);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("パート分離の記録を書けませんでした: " + ex.Message, ex);
        }

        RefreshResults();
    }

    /// <summary>
    /// 窓を閉じている間に分離が終わったら知らせ、「はい」なら窓を開いてもらう。
    /// </summary>
    private void NotifyFinishedWhileClosed()
    {
        if (!_isWindowOpen
            && _context.Dialogs.Confirm(DialogTitle, $"「{ResultSongName()}」のパート分離が終わりました。\nパート分離の窓を開いて聞きますか？"))
        {
            ShowWindowRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>モデルを取得する（確認あり）。取得できたら true。</summary>
    public async Task<bool> DownloadModelAsync()
    {
        StemModelDownloader downloader = _downloaders[_layout];
        if (_isBusy || !EnsureRuntime() || !_context.Dialogs.Confirm(DialogTitle, downloader.Spec.DownloadConfirmMessage))
        {
            return false;
        }

        CancellationToken token = Begin("AI モデルを取得しています…", "AI モデルの取得");
        try
        {
            await downloader.DownloadAsync(
                downloader.Spec.DownloadUrl,
                (received, total) => _context.Dispatcher.Post(() => ReportDownload(received, total)),
                token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            End("モデルの取得を中止しました。");
            return false;
        }
        catch (Exception ex)
        {
            _context.Logger.Error("パート分離のモデルを取得できませんでした", ex);
            End("モデルを取得できませんでした。");
            _context.Dialogs.ShowError(DialogTitle, "AI モデルを取得できませんでした。インターネットの接続を確かめて、もう一度試してください。", ex);
            return false;
        }

        NotifyModelState();
        End("AI モデルを取得しました。", completed: true);
        return true;
    }

    /// <summary>分離したパートをトラックに変換できるか（部品があり、パートを読み込んでいて、処理中でない）</summary>
    public bool CanConvertToTracks => _trackConversion is not null && HasStems && !_isBusy;

    /// <summary>
    /// 分離したパートをトラックに変える画面の状態を作る。変換できないときは null。
    /// </summary>
    public Transcription.StemToTracksViewModel? CreateTrackConversion()
    {
        if (!CanConvertToTracks)
        {
            return null;
        }

        (Transcription.StemTrackConverterRegistry registry, Transcription.TranscriptionServices services) = _trackConversion!.Value;
        return new Transcription.StemToTracksViewModel(_context, new Transcription.StemTrackConversionOptions
        {
            Stems = Stems.Select(s => (s.Kind, s.Path)).ToList(),
            SongName = ResultSongName(),
            Registry = registry,
            Services = services,
            Settings = _settings,
            SaveSettings = SaveState,
            CheckRuntime = _deps.CheckRuntime,
            RunInBackground = _deps.RunInBackground,
            OpenWrite = _deps.OpenWrite,
        });
    }

    /// <summary>分離したパートから音を切り出せるか（パートを読み込んでいて、処理中でない）</summary>
    public bool CanSliceSamples => HasStems && !_isBusy;

    /// <summary>
    /// 分離したパートから1音ずつ切り出してサンプラーへ送る画面の状態を作る。切り出せないときは null。
    /// 切り出した WAV は分離の結果のフォルダの「サンプル」に保存する。
    /// </summary>
    public Slicing.SampleSlicerViewModel? CreateSampleSlicer()
    {
        if (!CanSliceSamples)
        {
            return null;
        }

        // パートを読み込んでいるときは結果のフォルダも決まっている
        string folder = _resultFolder!;
        return new Slicing.SampleSlicerViewModel(_context, new Slicing.SampleSlicerOptions
        {
            Stems = Stems.Select(s => (s.Kind, s.Path)).ToList(),
            SongName = ResultSongName(),
            OutputFolder = Path.Combine(folder, "サンプル"),
            RunInBackground = _deps.RunInBackground,
            OpenWrite = _deps.OpenWrite,
            FileExists = _deps.FileExists,
            CreateDirectory = _deps.CreateDirectory,
        });
    }

    /// <summary>今の聞こえ方で1つの WAV に書き出し、プレイリストに追加する。</summary>
    public async Task ExportMixAsync()
    {
        if (!HasStems || _isBusy)
        {
            return;
        }

        bool anySolo = Stems.Any(s => s.IsSolo);
        var files = Stems.Select(s => s.Path).ToList();
        var gains = Stems.Select(s => s.EffectiveGain(anySolo)).ToList();
        if (gains.All(g => g <= 0f))
        {
            _context.Dialogs.ShowError(DialogTitle, "鳴っているパートがありません。ミュート・ソロ・音量を確かめてください。");
            return;
        }

        string? path = _context.Dialogs.SaveFile("混ぜて書き出す", "WAV ファイル|*.wav", MixFileName(anySolo));
        if (path is null)
        {
            return;
        }

        CancellationToken token = Begin("書き出しています…", "パートの書き出し");
        try
        {
            await _deps.RunInBackground(() => _service.ExportMix(files, gains, path, token)).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            End("書き出しを中止しました。");
            return;
        }
        catch (Exception ex)
        {
            _context.Logger.Error("パートの書き出しに失敗しました", ex);
            End("書き出せませんでした。");
            _context.Dialogs.ShowError(DialogTitle, "書き出せませんでした。", ex);
            return;
        }

        End($"書き出しました：{Path.GetFileName(path)}（プレイリストに追加しました）", completed: true);
        _addToPlaylist([path]);
    }

    /// <summary>書き出すファイル名の候補（例「曲名_ドラム+ベース+その他.wav」、全部鳴っていれば「曲名_全パート.wav」）。</summary>
    internal string MixFileName(bool anySolo)
    {
        var audible = Stems.Where(s => s.EffectiveGain(anySolo) > 0f).Select(s => s.Name).ToList();
        string parts = audible.Count == Stems.Count ? "全パート" : string.Join("+", audible);
        string song = ResultSongName();
        return $"{song}_{parts}.wav";
    }

    /// <summary>
    /// ボーカルを「その他」にまとめたときの説明（自動判定で見つからなかった・なしを選んだ）。まとめていなければ空。
    /// </summary>
    internal static string MergedNote(StemVocalMode mode, bool merged, StemLayout layout = StemLayout.Four) => (merged, mode, layout) switch
    {
        (false, _, _) => string.Empty,
        (true, StemVocalMode.Auto, _) => "ボーカルは見つからなかったので、その他にまとめました。",
        (true, _, StemLayout.Six) => "ボーカルなしの曲として、ドラム・ベース・その他・ギター・ピアノの5つに分けました。",
        _ => "ボーカルなしの曲として、ドラム・ベース・その他の3つに分けました。",
    };

    /// <summary>位置の表示を更新する（画面の定期処理から呼ぶ）。</summary>
    public void Tick()
    {
        if (HasStems)
        {
            // A-B リピート中に B を過ぎたら A へ戻す（プレイヤーと同じく画面の定期処理で確かめる）
            if (_abRepeat.CheckJump(_player.Position) is TimeSpan pointA)
            {
                _player.Position = pointA;
            }

            OnPropertyChanged(nameof(PositionSeconds));
            OnPropertyChanged(nameof(PositionText));
        }
    }

    /// <summary>設定を保存する。</summary>
    public void SaveState()
    {
        _settings.SaveFolder = _saveFolder;
        _settings.VocalMode = _vocalMode;
        _settings.Layout = _layout;
        _settings.Device = _device;
        _settings.Threads = _threads;
        _context.Settings.Save(SettingsSection, _settings);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
        _player.PlaybackEnded -= OnPlaybackEnded;
        _player.Dispose();
        _service.Dispose();
    }

    // ───────────── 内部 ─────────────

    private void ChooseFile()
    {
        // 複数選ぶと順番に分離する（PC を使わない間にまとめて処理できる）
        SetSources(_context.Dialogs.OpenFiles("分離する曲を選ぶ（複数選ぶと順番に分離します）", SupportedFormats.AudioFilter, multiselect: true));
    }

    private void Cancel() => _cancel?.Cancel();

    /// <summary>分離した結果のフォルダ名（＝曲名）。結果がなければ「曲」。</summary>
    private string ResultSongName() => _resultFolder is null ? "曲" : Path.GetFileName(_resultFolder.TrimEnd('\\', '/'));

    /// <summary>
    /// AI を動かせるか確かめる（古い Visual C++ ランタイムのまま AI を読み込むとアプリごと落ちるため）。動かせなければ知らせて false。
    /// </summary>
    private bool EnsureRuntime()
    {
        string? problem = _deps.CheckRuntime();
        if (problem is null)
        {
            return true;
        }

        _context.Logger.Warn("パート分離の AI を動かせません: " + problem);
        StatusText = "Visual C++ ランタイムの更新が必要です。";
        _context.Dialogs.ShowError(DialogTitle, problem);
        return false;
    }

    private void ChangeFolder()
    {
        string? folder = _context.Dialogs.PickFolder("パート分離の保存先を選ぶ");
        if (folder is not null)
        {
            SaveFolder = folder;
            SaveState();
            RefreshResults();
        }
    }

    private void OpenFolder()
    {
        string target = _resultFolder ?? _saveFolder;
        if (!_deps.DirectoryExists(target))
        {
            _deps.CreateDirectory(target);
        }

        _deps.OpenInExplorer(target);
    }

    private void OpenResult()
    {
        string? folder = _context.Dialogs.PickFolder("分離したフォルダを選ぶ（drums.wav などがあるフォルダ）");
        if (folder is null)
        {
            return;
        }

        IReadOnlyList<(StemKind Kind, string Path)> files = _service.FindStemFiles(folder);
        if (files.Count == 0)
        {
            _context.Dialogs.ShowError(DialogTitle, "このフォルダには分離したファイル（drums.wav・bass.wav・other.wav・vocals.wav・guitar.wav・piano.wav）がありません。");
            return;
        }

        LoadStems(folder, files);
    }

    private void OpenSelectedResult()
    {
        StemResultItem item = _selectedResult!;   // 選んでいるときだけ実行できる
        IReadOnlyList<(StemKind Kind, string Path)> files = _catalog.FindStemFiles(item.Folder);
        if (files.Count == 0)
        {
            _context.Dialogs.ShowError(DialogTitle, $"「{item.SongName}」の分離したファイルが見つかりません。消すか移した可能性があります。");
            RefreshResults();
            return;
        }

        LoadStems(item.Folder, files);
    }

    private void LoadStems(string folder, IReadOnlyList<(StemKind Kind, string Path)> files)
    {
        UnloadStems();
        try
        {
            _player.Load(files.Select(f => f.Path).ToList());
        }
        catch (Exception ex)
        {
            _context.Logger.Error("分離したファイルを読み込めませんでした", ex);
            _context.Dialogs.ShowError(DialogTitle, "分離したファイルを読み込めませんでした。", ex);
            return;
        }

        foreach (var (kind, path) in files)
        {
            Stems.Add(new StemChannelViewModel(kind, path, ApplyGains));
        }

        ResultFolder = folder;
        ApplyGains();
        NotifyStems();
    }

    private void UnloadStems()
    {
        _abRepeat.Clear();   // A・B は曲ごと（速度・キーは引き継ぐ）
        NotifyABRepeat();
        _player.Unload();
        Stems.Clear();
        ResultFolder = null;
        NotifyStems();
    }

    /// <summary>A-B リピートのボタン（パートを読み込んでいるときだけ押せる）。B が A より前なら知らせて変えない。</summary>
    private void PressABRepeat()
    {
        if (!_abRepeat.Press(_player.Position))
        {
            StatusText = "B は A より後ろの位置で設定してください。";
        }

        NotifyABRepeat();
    }

    private void NotifyABRepeat()
    {
        OnPropertyChanged(nameof(ABRepeatState));
        OnPropertyChanged(nameof(ABRepeatText));
    }

    /// <summary>ミュート・ソロ・音量を再生に反映する。</summary>
    private void ApplyGains()
    {
        bool anySolo = Stems.Any(s => s.IsSolo);
        for (int i = 0; i < Stems.Count; i++)
        {
            _player.SetGain(i, Stems[i].EffectiveGain(anySolo));
        }
    }

    private void PlayPause()
    {
        if (_player.IsPlaying)
        {
            _player.Pause();
        }
        else if (OutputDeviceCheck.EnsureReady(_context))
        {
            _pauseMainPlayer();
            _player.Play();
        }

        OnPropertyChanged(nameof(IsPlaying));
    }

    private void Stop()
    {
        _player.Stop();
        OnPropertyChanged(nameof(IsPlaying));
        Tick();
    }

    private void OnPlaybackEnded(object? sender, EventArgs e) =>
        _context.Dispatcher.Post(() => OnPropertyChanged(nameof(IsPlaying)));

    // taskName はステータスバー・タスクバーに出す処理の名前（Issue #181）
    private CancellationToken Begin(string status, string taskName)
    {
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        _task = _context.Tasks.Start(taskName);
        ProgressPercent = 0;
        IsIndeterminate = true;
        StatusText = status;
        IsBusy = true;
        return _cancel.Token;
    }

    // completed：最後まで終わったか（タスクバーで知らせる。中止・失敗は false）
    private void End(string status, bool completed = false)
    {
        if (completed)
        {
            _task!.Complete();
        }

        _task!.Dispose();
        _task = null;
        IsIndeterminate = false;
        StatusText = status;
        IsBusy = false;
    }

    private void ReportSeparation(double progress, DateTimeOffset started, string label, double overall)
    {
        if (!_isBusy)
        {
            return;
        }

        IsIndeterminate = false;
        ProgressPercent = progress * 100;
        string text = label.Length == 0 ? $"分離しています… {progress * 100:0}%" : $"分離しています… {label} {progress * 100:0}%";
        if (progress >= MinProgressForEstimate)
        {
            TimeSpan elapsed = _deps.Time.GetUtcNow() - started;
            TimeSpan remaining = TimeSpan.FromSeconds(elapsed.TotalSeconds * (1 - progress) / progress);
            text += $"（残り 約 {TimeFormat.Format(remaining)}）";
        }

        StatusText = text;
        _task!.Report(overall);   // まとめて分離するときは全体の進み具合。窓を閉じていても、ステータスバー・タスクバーで進み具合が分かる（お知らせの履歴には残さない）
    }

    private void ReportDownload(long received, long? total)
    {
        if (!_isBusy)
        {
            return;
        }

        const double MegaByte = 1024 * 1024;
        if (total is > 0)
        {
            IsIndeterminate = false;
            ProgressPercent = Math.Min(100, received * 100.0 / total.Value);
            _task!.Report(received / (double)total.Value);
            StatusText = $"AI モデルを取得しています… {received / MegaByte:0} / {total.Value / MegaByte:0} MB";
        }
        else
        {
            StatusText = $"AI モデルを取得しています… {received / MegaByte:0} MB";
        }
    }

    private void NotifyModelState()
    {
        OnPropertyChanged(nameof(IsModelInstalled));
        OnPropertyChanged(nameof(ModelStatusText));
        DownloadModelCommand.RaiseCanExecuteChanged();
    }

    private void NotifyStems()
    {
        OnPropertyChanged(nameof(HasStems));
        OnPropertyChanged(nameof(CanConvertToTracks));
        OnPropertyChanged(nameof(CanSliceSamples));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(DurationSeconds));
        OnPropertyChanged(nameof(PositionSeconds));
        OnPropertyChanged(nameof(PositionText));
        PlayPauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        ExportMixCommand.RaiseCanExecuteChanged();
        ABRepeatCommand.RaiseCanExecuteChanged();
    }

    private void RaiseCommands()
    {
        OnPropertyChanged(nameof(CanSeparate));
        OnPropertyChanged(nameof(CanChangeVocalMode));
        OnPropertyChanged(nameof(CanChangeLayout));
        OnPropertyChanged(nameof(CanChangeCompute));
        OnPropertyChanged(nameof(CanConvertToTracks));
        OnPropertyChanged(nameof(CanSliceSamples));
        ChooseFileCommand.RaiseCanExecuteChanged();
        SeparateCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        DownloadModelCommand.RaiseCanExecuteChanged();
        ChangeFolderCommand.RaiseCanExecuteChanged();
        OpenResultCommand.RaiseCanExecuteChanged();
        ExportMixCommand.RaiseCanExecuteChanged();
        OpenSelectedResultCommand.RaiseCanExecuteChanged();
    }
}

/// <summary>分離済みの曲の一覧の1行。</summary>
public sealed class StemResultItem
{
    /// <summary>作成する。</summary>
    /// <param name="entry">分離済みの結果</param>
    /// <param name="timeZone">日付を表示する時間帯</param>
    public StemResultItem(StemResultEntry entry, TimeZoneInfo timeZone)
    {
        Entry = entry ?? throw new ArgumentNullException(nameof(entry));
        ArgumentNullException.ThrowIfNull(timeZone);
        DateText = FormatDate(entry.SeparatedAtUtc, timeZone);
    }

    /// <summary>分離済みの結果</summary>
    public StemResultEntry Entry { get; }

    /// <summary>結果のフォルダ</summary>
    public string Folder => Entry.Folder;

    /// <summary>曲名</summary>
    public string SongName => Entry.SongName;

    /// <summary>分離した日付の表示（例「2026/12/15 12:30」。分からなければ「日付不明」）</summary>
    public string DateText { get; }

    /// <summary>パートの数の表示（例「4パート」）</summary>
    public string StemCountText => $"{Entry.StemCount}パート";

    /// <summary>一覧に出す1行（読み上げにも使う）</summary>
    public string DisplayText => $"{SongName}（{DateText}・{StemCountText}）";

    /// <summary>日付を表示用にする（最小値は「日付不明」）。</summary>
    public static string FormatDate(DateTime utc, TimeZoneInfo timeZone) =>
        utc == DateTime.MinValue
            ? "日付不明"
            : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone).ToString("yyyy/MM/dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override string ToString() => DisplayText;
}

/// <summary>ボーカルの扱いの選択肢1つ（画面の一覧に出す）。</summary>
/// <param name="Mode">ボーカルの扱い</param>
public sealed record VocalModeOption(StemVocalMode Mode)
{
    /// <summary>画面に出す名前</summary>
    public string Name => StemVocalModes.DisplayName(Mode);

    /// <inheritdoc />
    public override string ToString() => Name;
}
