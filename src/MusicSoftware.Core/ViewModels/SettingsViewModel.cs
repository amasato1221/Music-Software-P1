using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Recovery;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;

namespace MusicSoftware.Core.ViewModels;

/// <summary>選択肢に表示するデバイス。Id が null のものは「既定／自動」。</summary>
/// <param name="Id">デバイスID（またはデバイス名）</param>
/// <param name="Name">表示名</param>
public sealed record DeviceChoice(string? Id, string Name)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>設定画面の状態。</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _original;
    private DeviceChoice _selectedOutput;
    private DeviceChoice _selectedMidi;
    private int _bufferMs;
    private AudioOutputModeChoice _outputMode;
    private string? _selectedAsioDriver;
    private bool _autoUpdate;
    private UpdateChannelChoice _updateChannel;
    private bool _sendCrashReports;
    private bool _notifyWhenTaskFinished;
    private PhoneImportDestinationChoice _phoneImportDestination;
    private bool _phoneImportAlwaysOn;
    private bool _outputLimiter;
    private AutoSaveIntervalChoice _autoSaveInterval;
    private UiScaleChoice _uiScale;

    /// <summary>作成する。</summary>
    /// <param name="current">現在の設定</param>
    /// <param name="outputDevices">出力デバイスの一覧（既定のデバイスは含めない）</param>
    /// <param name="midiDevices">MIDI 入力デバイス名の一覧</param>
    /// <param name="asioDrivers">ASIO ドライバー名の一覧（なければ ASIO を選べない）</param>
    public SettingsViewModel(
        AppSettings current,
        IEnumerable<DeviceChoice> outputDevices,
        IEnumerable<string> midiDevices,
        IEnumerable<string>? asioDrivers = null)
    {
        _original = current ?? throw new ArgumentNullException(nameof(current));
        ArgumentNullException.ThrowIfNull(outputDevices);
        ArgumentNullException.ThrowIfNull(midiDevices);

        OutputDevices = new[] { new DeviceChoice(null, "既定のデバイス") }.Concat(outputDevices).ToList();
        // 保存した MIDI 機器が抜かれていても選択肢に残す（保存し直しても「すべて」に変わらないように）
        MidiDevices = MidiDeviceMenu.SettingsChoices(midiDevices, current.MidiInputDevice);

        // 保存されていた出力デバイスが見つからない場合は「既定」を選ぶ
        _selectedOutput = OutputDevices.FirstOrDefault(d => d.Id == current.OutputDeviceId) ?? OutputDevices[0];
        // MIDI は保存した機器が必ず選択肢にある（抜かれていれば「（つながっていません）」で足してある）
        _selectedMidi = MidiDevices.First(d => d.Id == current.MidiInputDevice);
        _bufferMs = AppSettings.BufferChoices.Contains(current.BufferMs) ? current.BufferMs : 50;
        // ASIO ドライバーがなくなっていたら ASIO を選べないので標準に戻す。ドライバーは保存したものか最初のもの
        AsioDrivers = (asioDrivers ?? Array.Empty<string>()).Distinct().ToList();
        OutputModes = AudioOutputModeChoice.Available(AsioDrivers.Count > 0);
        _outputMode = OutputModes.FirstOrDefault(c => c.Value == current.OutputMode) ?? OutputModes[0];
        _selectedAsioDriver = AsioDrivers.FirstOrDefault(d => d == current.AsioDriverName) ?? AsioDrivers.FirstOrDefault();
        ShowAsioControlPanelCommand = new RelayCommand(
            () => AsioControlPanel!(SelectedAsioDriver!),
            () => AsioControlPanel is not null && SelectedAsioDriver is not null);
        OpenDataStorageCommand = new RelayCommand(() => OpenDataStorage!(), () => OpenDataStorage is not null);
        _autoUpdate = current.AutoUpdate;
        _updateChannel = UpdateChannelChoice.Find(current.UpdateChannel);
        _sendCrashReports = current.SendCrashReports == true;
        _notifyWhenTaskFinished = current.NotifyWhenTaskFinished;
        _phoneImportDestination = PhoneImportDestinationChoice.Find(current.PhoneImportDestination);
        _phoneImportAlwaysOn = current.PhoneImportAlwaysOn;
        _outputLimiter = current.OutputLimiter;
        _autoSaveInterval = AutoSaveIntervalChoice.Find(current.AutoSaveMinutes);
        _uiScale = UiScaleChoice.Find(current.UiScalePercent);
    }

    /// <summary>出力デバイスの選択肢</summary>
    public IReadOnlyList<DeviceChoice> OutputDevices { get; }

    /// <summary>MIDI 入力デバイスの選択肢</summary>
    public IReadOnlyList<DeviceChoice> MidiDevices { get; }

    /// <summary>バッファの選択肢</summary>
    public IReadOnlyList<int> BufferChoices => AppSettings.BufferChoices;

    /// <summary>選択中の出力デバイス</summary>
    public DeviceChoice SelectedOutput
    {
        get => _selectedOutput;
        set => SetProperty(ref _selectedOutput, value ?? OutputDevices[0]);
    }

    /// <summary>選択中の MIDI 入力デバイス</summary>
    public DeviceChoice SelectedMidi
    {
        get => _selectedMidi;
        set => SetProperty(ref _selectedMidi, value ?? MidiDevices[0]);
    }

    /// <summary>バッファ（ミリ秒）</summary>
    public int BufferMs
    {
        get => _bufferMs;
        set => SetProperty(ref _bufferMs, value);
    }

    /// <summary>出力の方式の選択肢（ASIO ドライバーがなければ ASIO は出さない）</summary>
    public IReadOnlyList<AudioOutputModeChoice> OutputModes { get; }

    /// <summary>出力の方式</summary>
    public AudioOutputModeChoice OutputMode
    {
        get => _outputMode;
        set
        {
            if (SetProperty(ref _outputMode, value ?? OutputModes[0]))
            {
                OnPropertyChanged(nameof(IsAsioSelected));
            }
        }
    }

    /// <summary>ASIO を選んでいるか（ドライバーの欄を出す）</summary>
    public bool IsAsioSelected => OutputMode.Value == AudioOutputMode.Asio;

    /// <summary>ASIO ドライバー名の一覧</summary>
    public IReadOnlyList<string> AsioDrivers { get; }

    /// <summary>選んでいる ASIO ドライバー（ドライバーがなければ null）</summary>
    public string? SelectedAsioDriver
    {
        get => _selectedAsioDriver;
        set
        {
            if (SetProperty(ref _selectedAsioDriver, value ?? AsioDrivers.FirstOrDefault()))
            {
                ShowAsioControlPanelCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>ASIO ドライバーの設定画面（メーカーのもの）を開く処理。開けない OS では null</summary>
    public Action<string>? AsioControlPanel { get; init; }

    /// <summary>選んでいる ASIO ドライバーの設定画面を開く</summary>
    public RelayCommand ShowAsioControlPanelCommand { get; }

    /// <summary>「データと容量」の画面を開く処理（Issue #183。画面側が渡す。null なら押せない）</summary>
    public Action? OpenDataStorage { get; init; }

    /// <summary>「データと容量」の画面を開く</summary>
    public RelayCommand OpenDataStorageCommand { get; }

    /// <summary>この OS で出力の方式（排他モード・ASIO）を選べるか（false なら方式の欄を出さない）</summary>
    public bool IsOutputModeSupported { get; init; }

    /// <summary>今の音の遅れ（設定画面を開いた時点の値。分からなければ null）</summary>
    public string? LatencyText { get; init; }

    /// <summary>今の遅れを表示するか</summary>
    public bool HasLatencyText => !string.IsNullOrEmpty(LatencyText);

    /// <summary>音割れを防ぐか（出口のリミッター、Issue #246）。変えるとすぐ反映し、出力デバイスは開き直さない。</summary>
    public bool OutputLimiter
    {
        get => _outputLimiter;
        set => SetProperty(ref _outputLimiter, value);
    }

    /// <summary>起動時に自動で更新を確認するか</summary>
    public bool AutoUpdate
    {
        get => _autoUpdate;
        set => SetProperty(ref _autoUpdate, value);
    }

    /// <summary>更新の系統の選択肢</summary>
    public IReadOnlyList<UpdateChannelChoice> UpdateChannels => UpdateChannelChoice.All;

    /// <summary>更新を受け取る系統</summary>
    public UpdateChannelChoice UpdateChannel
    {
        get => _updateChannel;
        set => SetProperty(ref _updateChannel, value ?? UpdateChannelChoice.All[0]);
    }

    /// <summary>更新の系統が変わったか（変わった場合は更新を確認し直す）</summary>
    public bool UpdateChannelChanged => UpdateChannel.Value != _original.UpdateChannel;

    /// <summary>不具合の情報を作成者へ送るか（まだ聞いていない場合は OFF で表示）</summary>
    public bool SendCrashReports
    {
        get => _sendCrashReports;
        set => SetProperty(ref _sendCrashReports, value);
    }

    /// <summary>時間のかかる処理が終わったとき、アプリが手前になければタスクバー（Mac は Dock）で知らせるか</summary>
    public bool NotifyWhenTaskFinished
    {
        get => _notifyWhenTaskFinished;
        set => SetProperty(ref _notifyWhenTaskFinished, value);
    }

    /// <summary>スマホからの取り込み先の選択肢</summary>
    public IReadOnlyList<PhoneImportDestinationChoice> PhoneImportDestinations => PhoneImportDestinationChoice.All;

    /// <summary>スマホからの取り込み先</summary>
    public PhoneImportDestinationChoice PhoneImportDestination
    {
        get => _phoneImportDestination;
        set => SetProperty(ref _phoneImportDestination, value ?? PhoneImportDestinationChoice.All[0]);
    }

    /// <summary>アプリの起動中は常にスマホから受け付けるか</summary>
    public bool PhoneImportAlwaysOn
    {
        get => _phoneImportAlwaysOn;
        set => SetProperty(ref _phoneImportAlwaysOn, value);
    }

    /// <summary>自動保存の間隔の選択肢</summary>
    public IReadOnlyList<AutoSaveIntervalChoice> AutoSaveIntervals => AutoSaveIntervalChoice.All;

    /// <summary>保存していない作業を自動保存する間隔</summary>
    public AutoSaveIntervalChoice AutoSaveInterval
    {
        get => _autoSaveInterval;
        set => SetProperty(ref _autoSaveInterval, value ?? AutoSaveIntervalChoice.Find(AutoSaveIntervalChoice.DefaultMinutes));
    }

    /// <summary>表示の大きさの選択肢</summary>
    public IReadOnlyList<UiScaleChoice> UiScales => UiScaleChoice.All;

    /// <summary>表示の大きさ</summary>
    public UiScaleChoice UiScale
    {
        get => _uiScale;
        set => SetProperty(ref _uiScale, value ?? UiScaleChoice.Find(Settings.UiScale.DefaultPercent));
    }

    /// <summary>表示の大きさが変わったか（変わった場合はメイン画面の倍率をかけ直す）</summary>
    public bool UiScaleChanged => UiScale.Percent != Settings.UiScale.Normalize(_original.UiScalePercent);

    /// <summary>音声出力の設定が変わったか（変わった場合は出力デバイスを開き直す）</summary>
    public bool AudioChanged =>
        SelectedOutput.Id != _original.OutputDeviceId
        || BufferMs != _original.BufferMs
        || OutputMode.Value != _original.OutputMode
        || (IsAsioSelected && SelectedAsioDriver != _original.AsioDriverName);

    /// <summary>MIDI 入力の設定が変わったか</summary>
    public bool MidiChanged => SelectedMidi.Id != _original.MidiInputDevice;

    /// <summary>画面の内容を反映した新しい設定を作る（ウィンドウ位置・画面の配置などは元の値を引き継ぐ）。</summary>
    public AppSettings ToSettings() => new()
    {
        LastModeId = _original.LastModeId,
        Window = _original.Window,
        DockLayout = _original.DockLayout,
        DockLayoutVersion = _original.DockLayoutVersion,
        OutputDeviceId = SelectedOutput.Id,
        BufferMs = BufferMs,
        OutputMode = OutputMode.Value,
        AsioDriverName = SelectedAsioDriver ?? _original.AsioDriverName,
        OutputLimiter = OutputLimiter,
        MidiInputDevice = SelectedMidi.Id,
        AutoUpdate = AutoUpdate,
        UpdateChannel = UpdateChannel.Value,
        LastSeenVersion = _original.LastSeenVersion,
        SeenWhatsNewTourIds = _original.SeenWhatsNewTourIds,
        WelcomeShown = _original.WelcomeShown,
        SendCrashReports = SendCrashReports,
        NotifyWhenTaskFinished = NotifyWhenTaskFinished,
        KeyBindings = _original.KeyBindings,
        MidiBindings = _original.MidiBindings,
        PhoneImportDestination = PhoneImportDestination.Value,
        PhoneImportAlwaysOn = PhoneImportAlwaysOn,
        PhoneImportKey = _original.PhoneImportKey,
        AutoSaveMinutes = AutoSaveInterval.Minutes,
        UiScalePercent = UiScale.Percent,
    };
}
