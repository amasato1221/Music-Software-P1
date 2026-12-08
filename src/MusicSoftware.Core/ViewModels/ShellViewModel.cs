using MusicSoftware.Core.Changelog;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Update;

namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// メイン画面（シェル）の状態と操作。タブによるモード切替、キー入力の振り分け、
/// ステータスバー、自動更新の表示、終了処理を受け持つ。
/// </summary>
public sealed class ShellViewModel : ObservableObject, IStatusReporter, IModeNavigator
{
    /// <summary>ステータスメッセージを表示しておく時間</summary>
    public static readonly TimeSpan StatusDuration = TimeSpan.FromSeconds(5);

    private readonly ISettingsStore _settings;
    private readonly UpdateCoordinator _updater;
    private readonly IUiDispatcher _dispatcher;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _time;
    private AppSettings _appSettings = new();
    private int _selectedIndex = -1;
    private string _statusMessage = string.Empty;
    private DateTimeOffset _statusExpiry;
    private string _outputDeviceName = string.Empty;
    private string _updateStatus = string.Empty;
    private bool _canApplyUpdate;
    private bool _hasReleaseNotes;
    private ShortcutBindings _shortcuts;
    private volatile ShortcutRouter _router;
    private UndoHistory? _observedHistory;

    /// <summary>作成する。</summary>
    public ShellViewModel(
        IEnumerable<IModeModule> modes,
        ISettingsStore settings,
        UpdateCoordinator updater,
        IUiDispatcher dispatcher,
        IAppLogger logger,
        string appVersion,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(modes);
        Modes = modes.OrderBy(m => m.Order).ToList();
        if (Modes.Count == 0)
        {
            throw new ArgumentException("モードが1つもありません。", nameof(modes));
        }

        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _updater = updater ?? throw new ArgumentNullException(nameof(updater));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _time = time ?? TimeProvider.System;
        AppVersion = appVersion;

        // キー割り当て。読み込むまでは初期値で動かす
        ShortcutCatalog = ShortcutCatalog.Create(Modes.Select(m => (m.Id, m.DisplayName)).ToList());
        _shortcuts = new ShortcutBindings(ShortcutCatalog);
        _router = new ShortcutRouter(_shortcuts);
        MidiShortcuts = new MidiShortcutFilter(() => CurrentModeId, () => _router, id => _dispatcher.Post(() => ExecuteShortcut(id)));

        _updater.StateChanged += (_, _) => _dispatcher.Post(RefreshUpdateStatus);

        // 全画面表示に対応したモードの切り替えを受け取る（表示中のモードのものだけ画面に反映する）
        foreach (IFullScreenMode fullScreen in Modes.OfType<IFullScreenMode>())
        {
            fullScreen.FullScreenChanged += OnModeFullScreenChanged;
        }

        ApplyUpdateCommand = new RelayCommand(() => _updater.ApplyNow(), () => CanApplyUpdate);
        CheckUpdateCommand = new RelayCommand(() => _ = CheckForUpdateAsync(manual: true));
        ShowReleaseNotesCommand = new RelayCommand(() => ReleaseNotesRequested?.Invoke(this, EventArgs.Empty), () => HasReleaseNotes);
        OpenSettingsCommand = new RelayCommand(() => SettingsRequested?.Invoke(this, EventArgs.Empty));
        OpenAboutCommand = new RelayCommand(() => AboutRequested?.Invoke(this, EventArgs.Empty));
        ShowChangelogCommand = new RelayCommand(() => ChangelogRequested?.Invoke(this, EventArgs.Empty));
        ExitCommand = new RelayCommand(() => ExitRequested?.Invoke(this, EventArgs.Empty));
        SwitchModeCommand = new RelayCommand(p => SwitchTo(p as string ?? string.Empty), _ => true);
        OpenKeyAssignCommand = new RelayCommand(() => KeyAssignRequested?.Invoke(this, EventArgs.Empty));
        UndoCommand = new RelayCommand(() => Undo(), () => CurrentHistory?.CanUndo == true);
        RedoCommand = new RelayCommand(() => Redo(), () => CurrentHistory?.CanRedo == true);
    }

    /// <summary>キー割り当て画面を開く要求</summary>
    public event EventHandler? KeyAssignRequested;

    /// <summary>キー割り当てが変わった（メニューの表示を作り直すため）</summary>
    public event EventHandler? ShortcutsChanged;

    /// <summary>設定画面を開く要求</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>バージョン情報を開く要求</summary>
    public event EventHandler? AboutRequested;

    /// <summary>更新内容を開く要求</summary>
    public event EventHandler? ReleaseNotesRequested;

    /// <summary>終了の要求</summary>
    public event EventHandler? ExitRequested;

    /// <summary>更新履歴を開く要求</summary>
    public event EventHandler? ChangelogRequested;

    /// <summary>モードの一覧（タブの並び順）</summary>
    public IReadOnlyList<IModeModule> Modes { get; }

    /// <summary>アプリのバージョン</summary>
    public string AppVersion { get; }

    /// <summary>ウィンドウのタイトル</summary>
    public string WindowTitle => $"Music Software P1  v{AppVersion}";

    /// <summary>アプリ全体の設定（読み込み後）</summary>
    public AppSettings AppSettings => _appSettings;

    /// <summary>今すぐ再起動して更新</summary>
    public RelayCommand ApplyUpdateCommand { get; }

    /// <summary>手動で更新を確認</summary>
    public RelayCommand CheckUpdateCommand { get; }

    /// <summary>更新内容を表示</summary>
    public RelayCommand ShowReleaseNotesCommand { get; }

    /// <summary>設定画面を開く</summary>
    public RelayCommand OpenSettingsCommand { get; }

    /// <summary>バージョン情報を開く</summary>
    public RelayCommand OpenAboutCommand { get; }

    /// <summary>終了</summary>
    public RelayCommand ExitCommand { get; }

    /// <summary>更新履歴を表示</summary>
    public RelayCommand ShowChangelogCommand { get; }

    /// <summary>更新履歴（新しい版が先頭）。<see cref="LoadChangelog"/> で読み込む。</summary>
    public IReadOnlyList<ChangelogEntry> Changelog { get; private set; } = Array.Empty<ChangelogEntry>();

    /// <summary>キー割り当て画面を開く</summary>
    public RelayCommand OpenKeyAssignCommand { get; }

    /// <summary>割り当てられるコマンドの一覧</summary>
    public ShortcutCatalog ShortcutCatalog { get; }

    /// <summary>今のキー・MIDI の割り当て（変えるときは複製して <see cref="ApplyShortcuts"/> で戻す）</summary>
    public ShortcutBindings Shortcuts => _shortcuts;

    /// <summary>MIDI コマンドの判定（MIDI 入力の受け口から呼ぶ）</summary>
    public MidiShortcutFilter MidiShortcuts { get; }

    /// <summary>モードIDを引数にしてタブを切り替える（メニュー用）</summary>
    public RelayCommand SwitchModeCommand { get; }

    /// <summary>元に戻す（Ctrl+Z）。表示中のモードの履歴に対して行う。</summary>
    public RelayCommand UndoCommand { get; }

    /// <summary>やり直し（Ctrl+Y / Ctrl+Shift+Z）</summary>
    public RelayCommand RedoCommand { get; }

    /// <summary>表示中のモードの履歴（元に戻す・やり直しに対応していないモードなら null）</summary>
    public UndoHistory? CurrentHistory => _selectedIndex >= 0 && SelectedMode is IUndoableMode undoable ? undoable.History : null;

    /// <summary>「編集」メニューに出す元に戻すの文言</summary>
    public string UndoText => CurrentHistory?.UndoName is { } name ? $"元に戻す：{name}" : "元に戻す";

    /// <summary>「編集」メニューに出すやり直しの文言</summary>
    public string RedoText => CurrentHistory?.RedoName is { } name ? $"やり直し：{name}" : "やり直し";

    /// <summary>選択中のタブ。切り替えると前のモードに OnDeactivated、新しいモードに OnActivated を呼ぶ。</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int index = Math.Clamp(value, 0, Modes.Count - 1);
            if (index == _selectedIndex)
            {
                return;
            }

            IModeModule? previous = _selectedIndex >= 0 ? Modes[_selectedIndex] : null;

            // 全画面のまま別のモードへ移らないように、前のモードの全画面を先に終える
            if (previous is IFullScreenMode { IsFullScreen: true } fullScreen)
            {
                fullScreen.ExitFullScreen();
            }

            _selectedIndex = index;
            previous?.OnDeactivated();
            Modes[index].OnActivated();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedMode));
            OnPropertyChanged(nameof(CurrentModeId));
            OnPropertyChanged(nameof(IsFullScreen));
            ObserveHistory();
        }
    }

    /// <summary>表示中のモードが全画面表示を求めているか（ウィンドウはこれに合わせてメニュー・タブ・ステータスバーを隠す）</summary>
    public bool IsFullScreen => _selectedIndex >= 0 && SelectedMode is IFullScreenMode { IsFullScreen: true };

    /// <summary>
    /// 表示中のモードの全画面表示を終える（終了の前に呼び、ウィンドウの位置を元の状態で保存するため）。
    /// </summary>
    /// <returns>全画面を終えたら true、全画面でなければ false</returns>
    public bool ExitFullScreen()
    {
        if (!IsFullScreen)
        {
            return false;
        }

        ((IFullScreenMode)SelectedMode).ExitFullScreen();
        return true;
    }

    /// <summary>選択中のモード</summary>
    public IModeModule SelectedMode => Modes[Math.Max(_selectedIndex, 0)];

    /// <inheritdoc />
    public string CurrentModeId => SelectedMode.Id;

    /// <summary>ステータスバーのメッセージ</summary>
    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    /// <summary>出力デバイス名（ステータスバー表示用）</summary>
    public string OutputDeviceName
    {
        get => _outputDeviceName;
        set => SetProperty(ref _outputDeviceName, value);
    }

    /// <summary>自動更新の状態表示</summary>
    public string UpdateStatus
    {
        get => _updateStatus;
        private set => SetProperty(ref _updateStatus, value);
    }

    /// <summary>「再起動して更新」を押せるか</summary>
    public bool CanApplyUpdate
    {
        get => _canApplyUpdate;
        private set
        {
            if (SetProperty(ref _canApplyUpdate, value))
            {
                ApplyUpdateCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>表示できる更新内容があるか</summary>
    public bool HasReleaseNotes
    {
        get => _hasReleaseNotes;
        private set
        {
            if (SetProperty(ref _hasReleaseNotes, value))
            {
                ShowReleaseNotesCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>新しい版のバージョン番号</summary>
    public string? AvailableVersion => _updater.Available?.Version;

    /// <summary>新しい版の更新内容</summary>
    public string? ReleaseNotes => ChangelogParser.FormatForDisplay(_updater.Available?.ReleaseNotesMarkdown);

    /// <summary>
    /// 起動時に呼ぶ。設定を読み、前回のタブを選ぶ。
    /// </summary>
    public void Initialize()
    {
        _appSettings = _settings.Load<AppSettings>(ModeIds.App);
        var bindings = new ShortcutBindings(ShortcutCatalog);
        int invalid = bindings.Load(_appSettings.KeyBindings, _appSettings.MidiBindings);
        if (invalid > 0)
        {
            _logger.Warn($"キー割り当ての保存値を {invalid} 件読めなかったため、初期値を使います");
        }

        SetShortcuts(bindings);
        int index = 0;
        for (int i = 0; i < Modes.Count; i++)
        {
            if (Modes[i].Id == _appSettings.LastModeId)
            {
                index = i;
                break;
            }
        }

        SelectedIndex = index;
    }

    /// <summary>更新を確認する（起動時は manual=false、メニューからは true）。</summary>
    public Task<UpdateState> CheckForUpdateAsync(bool manual, CancellationToken cancellationToken = default) =>
        _updater.CheckAndDownloadAsync(manual, _appSettings.AutoUpdate, cancellationToken);

    /// <inheritdoc />
    public void SwitchTo(string modeId)
    {
        for (int i = 0; i < Modes.Count; i++)
        {
            if (Modes[i].Id == modeId)
            {
                SelectedIndex = i;
                return;
            }
        }
    }

    /// <inheritdoc />
    public void Report(string message)
    {
        StatusMessage = message ?? string.Empty;
        _statusExpiry = _time.GetUtcNow() + StatusDuration;
    }

    /// <summary>一定間隔（画面のタイマー）で呼び、表示時間を過ぎたメッセージを消す。</summary>
    public void ClearExpiredStatus()
    {
        if (StatusMessage.Length > 0 && _time.GetUtcNow() >= _statusExpiry)
        {
            StatusMessage = string.Empty;
        }
    }

    /// <summary>
    /// キー入力を振り分ける（詳細設計書 2.9）。キー割り当てに従い、表示中のモードのコマンドなら「元のキー」に
    /// 読み替えてモードへ渡す。アプリ全体のコマンドは、まずモードへ渡し、処理されなければシェルで実行する。
    /// 付け替えて使われなくなった初期値のキーはどこへも渡さない。
    /// </summary>
    /// <returns>処理した場合 true</returns>
    public bool HandleKey(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        KeyRoute route = _router.Resolve(key, CurrentModeId);
        switch (route.Kind)
        {
            case KeyRouteKind.AppCommand when IsEditCommand(route.CommandId!):
                // 元に戻す・やり直しは、PC キーボードを鍵盤に使うモードでも効くよう、モードより先に処理する（詳細設計書 2.8.3）。
                // 戻すものがなくてもキーはモードへ渡さない。対応していないモードと離したときはモードへそのまま渡す
                if (key.IsDown && CurrentHistory is not null)
                {
                    ExecuteAppCommand(route.CommandId!);
                    return true;
                }

                return SelectedMode.HandleKey(key);
            case KeyRouteKind.AppCommand:
                // これまでどおり先にモードへ渡し、処理されなければ押したときだけ動かす（押しっぱなしの繰り返しでも動く）
                return SelectedMode.HandleKey(key) || (key.IsDown && ExecuteAppCommand(route.CommandId!));
            case KeyRouteKind.Blocked:
                return false;
            default:
                return SelectedMode.HandleKey(route.Key!);
        }
    }

    /// <summary>
    /// コマンドを実行する（MIDI コマンド用。画面スレッドで呼ぶ）。モードのコマンドは「元のキー」を押して離したことにして
    /// 表示中のモードへ渡す。表示中でないモードのコマンドは何もしない。
    /// </summary>
    /// <returns>実行した場合 true</returns>
    public bool ExecuteShortcut(string commandId)
    {
        ShortcutCommand? command = ShortcutCatalog.Find(commandId);
        if (command is null)
        {
            return false;
        }

        if (command.Scope == ModeIds.App)
        {
            return ExecuteAppCommand(command.Id);
        }

        // 「元のキー」のないモードのコマンドは振り分けで除いているので、ここへは来ない
        if (command.Scope != CurrentModeId)
        {
            return false;
        }

        KeyChord original = command.DefaultKeys[0];
        bool handled = SelectedMode.HandleKey(original.ToInput(isDown: true, isRepeat: false));
        SelectedMode.HandleKey(original.ToInput(isDown: false, isRepeat: false));
        return handled;
    }

    /// <summary>キー割り当て画面で OK が押されたときに呼ぶ。保存して、すぐに使えるようにする。</summary>
    public void ApplyShortcuts(ShortcutBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        SetShortcuts(bindings);
        _appSettings.KeyBindings = bindings.ExportKeys();
        _appSettings.MidiBindings = bindings.ExportMidi();
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();
        Report("キー割り当てを保存しました");
    }

    /// <summary>メニューに出すキーの表記（先頭のキー。なしは空文字）。</summary>
    public string KeyTextOf(string commandId)
    {
        IReadOnlyList<KeyChord> keys = _shortcuts.KeysOf(commandId);
        return keys.Count == 0 ? string.Empty : keys[0].DisplayText;
    }

    private void SetShortcuts(ShortcutBindings bindings)
    {
        _shortcuts = bindings;
        _router = new ShortcutRouter(bindings);
        ShortcutsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool IsEditCommand(string commandId) => commandId is "Edit.Undo" or "Edit.Redo";

    /// <summary>アプリ全体のコマンドを実行する。知らないIDなら false。</summary>
    internal bool ExecuteAppCommand(string commandId)
    {
        const string modePrefix = "App.Mode.";
        switch (commandId)
        {
            case "App.NextMode":
                SelectedIndex = (SelectedIndex + 1) % Modes.Count;
                return true;
            case "App.PreviousMode":
                SelectedIndex = (SelectedIndex - 1 + Modes.Count) % Modes.Count;
                return true;
            case "App.Settings":
                SettingsRequested?.Invoke(this, EventArgs.Empty);
                return true;
            case "Edit.Undo":
                return Undo();
            case "Edit.Redo":
                return Redo();
            case "App.KeyAssign":
                KeyAssignRequested?.Invoke(this, EventArgs.Empty);
                return true;
            default:
                if (commandId.StartsWith(modePrefix, StringComparison.Ordinal))
                {
                    SwitchTo(commandId[modePrefix.Length..]);
                    return true;
                }

                return false;
        }
    }

    /// <summary>表示中のモードで元に戻す。戻したらステータスバーに操作名を出す。</summary>
    /// <returns>戻したなら true</returns>
    public bool Undo()
    {
        UndoHistory? history = CurrentHistory;
        string? name = history?.UndoName;
        if (history is null || !history.Undo())
        {
            return false;
        }

        Report($"元に戻しました：{name}");
        return true;
    }

    /// <summary>表示中のモードでやり直す。やり直したらステータスバーに操作名を出す。</summary>
    /// <returns>やり直したなら true</returns>
    public bool Redo()
    {
        UndoHistory? history = CurrentHistory;
        string? name = history?.RedoName;
        if (history is null || !history.Redo())
        {
            return false;
        }

        Report($"やり直しました：{name}");
        return true;
    }

    /// <summary>
    /// 履歴一覧で選んだ所まで戻す。<paramref name="steps"/> 個の操作を元に戻す（1 なら直前の操作だけ）。
    /// </summary>
    /// <returns>実際に戻した数</returns>
    public int UndoSteps(int steps)
    {
        UndoHistory? history = CurrentHistory;
        if (history is null || steps < 1)
        {
            return 0;
        }

        int done = history.Undo(steps);
        if (done > 0)
        {
            Report($"{done} 個の操作を元に戻しました");
        }

        return done;
    }

    /// <summary>更新履歴（CHANGELOG.md の内容）を読み込む。null や空なら空の一覧。</summary>
    public void LoadChangelog(string? markdown)
    {
        Changelog = ChangelogParser.Parse(markdown);
        OnPropertyChanged(nameof(Changelog));
    }

    /// <summary>
    /// <see cref="Initialize"/> と <see cref="LoadChangelog"/> のあとに呼ぶ。
    /// 更新して最初の起動なら、今の版の変更点を返す（それ以外は null）。
    /// 今の版を「見た版」として記録し、次からは出さない。
    /// </summary>
    public ChangelogEntry? TakeWhatsNew()
    {
        ChangelogEntry? entry = ChangelogParser.Find(Changelog, AppVersion);
        bool show = WhatsNewPolicy.ShouldShow(
            _appSettings.LastSeenVersion,
            usedBefore: _appSettings.LastModeId is not null,
            AppVersion,
            hasEntry: entry is not null);

        if (_appSettings.LastSeenVersion != AppVersion)
        {
            _appSettings.LastSeenVersion = AppVersion;
            _settings.Save(ModeIds.App, _appSettings);
            _settings.Flush();
        }

        return show ? entry : null;
    }

    /// <summary>不具合の情報を送ることへの同意をまだ聞いていないか</summary>
    public bool NeedsCrashReportConsent => CrashReportPolicy.NeedsConsent(_appSettings.SendCrashReports);

    /// <summary>初回の同意の答えを保存する。</summary>
    public void SetCrashReportConsent(bool consented)
    {
        _appSettings.SendCrashReports = consented;
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();
        OnPropertyChanged(nameof(NeedsCrashReportConsent));
    }

    /// <summary>設定画面で OK が押されたときに呼ぶ。</summary>
    public void ApplySettings(AppSettings updated)
    {
        ArgumentNullException.ThrowIfNull(updated);
        _appSettings = updated;
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();
        Report("設定を保存しました");
    }

    /// <summary>
    /// 出力デバイスだけを変えて保存する（ステータスバーからの切り替え用）。
    /// 今と同じデバイスなら何もしない。
    /// </summary>
    /// <param name="deviceId">新しい出力デバイスID（null は既定のデバイス）</param>
    /// <returns>変更した（出力を開き直す必要がある）場合 true</returns>
    public bool ChangeOutputDevice(string? deviceId)
    {
        if (deviceId == _appSettings.OutputDeviceId)
        {
            return false;
        }

        _appSettings.OutputDeviceId = deviceId;
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();
        Report("出力デバイスを切り替えました");
        return true;
    }

    /// <summary>すべてのモードに終了してよいかを確認する。</summary>
    public async Task<bool> CanCloseAsync()
    {
        foreach (IModeModule mode in Modes)
        {
            if (!await mode.CanCloseAsync().ConfigureAwait(true))
            {
                SwitchTo(mode.Id);
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 終了処理。各モードの設定とウィンドウ位置を保存し、更新があれば終了後の適用を予約する。
    /// </summary>
    public void Shutdown(WindowPlacement? window)
    {
        foreach (IModeModule mode in Modes)
        {
            try
            {
                mode.SaveState();
            }
            catch (Exception ex)
            {
                _logger.Error($"モード「{mode.DisplayName}」の設定を保存できませんでした", ex);
            }
        }

        _appSettings.LastModeId = CurrentModeId;
        _appSettings.Window = window ?? _appSettings.Window;
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();

        _updater.OnAppExit();

        foreach (IModeModule mode in Modes)
        {
            try
            {
                mode.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error($"モード「{mode.DisplayName}」の終了処理でエラーが発生しました", ex);
            }
        }
    }

    /// <summary>自動更新の表示を更新する（UIスレッドで呼ぶ）。</summary>
    internal void RefreshUpdateStatus()
    {
        UpdateStatus = _updater.StatusText;
        CanApplyUpdate = _updater.State == UpdateState.ReadyToApply;
        HasReleaseNotes = CanApplyUpdate && !string.IsNullOrWhiteSpace(ReleaseNotes);
        OnPropertyChanged(nameof(AvailableVersion));
        OnPropertyChanged(nameof(ReleaseNotes));
    }

    // 表示中のモードの全画面の切り替えだけを伝える（裏のモードの変化では画面を変えない）
    private void OnModeFullScreenChanged(object? sender, EventArgs e)
    {
        if (_selectedIndex >= 0 && ReferenceEquals(sender, SelectedMode))
        {
            OnPropertyChanged(nameof(IsFullScreen));
        }
    }

    /// <summary>表示中のモードの履歴の変化を、メニューの文言と押せるかに反映する。</summary>
    private void ObserveHistory()
    {
        UndoHistory? history = CurrentHistory;
        if (!ReferenceEquals(history, _observedHistory))
        {
            if (_observedHistory is not null)
            {
                _observedHistory.Changed -= OnHistoryChanged;
            }

            _observedHistory = history;
            if (history is not null)
            {
                history.Changed += OnHistoryChanged;
            }
        }

        OnHistoryChanged(this, EventArgs.Empty);
    }

    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CurrentHistory));
        OnPropertyChanged(nameof(UndoText));
        OnPropertyChanged(nameof(RedoText));
        UndoCommand.RaiseCanExecuteChanged();
        RedoCommand.RaiseCanExecuteChanged();
    }
}
