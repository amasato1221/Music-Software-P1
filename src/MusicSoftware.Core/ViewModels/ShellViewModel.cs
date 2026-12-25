using MusicSoftware.Core.Changelog;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Layout;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Update;

namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// メイン画面（シェル）の状態と操作。タブによるモード切替、キー入力の振り分け、
/// ステータスバー、自動更新の表示、終了処理を受け持つ。
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IStatusReporter, IModeNavigator
{
    private readonly ISettingsStore _settings;
    private readonly UpdateCoordinator _updater;
    private readonly IUiDispatcher _dispatcher;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _time;
    private AppSettings _appSettings = new();
    private IReadOnlyList<WhatsNewTourItem> _pendingWhatsNewTour = Array.Empty<WhatsNewTourItem>();
    private int _selectedIndex = -1;
    private string _outputDeviceName = string.Empty;
    private readonly MidiActivityLamp _midiLamp = new();
    private IReadOnlyList<string> _midiDevices = Array.Empty<string>();
    private string _updateStatus = string.Empty;
    private bool _canApplyUpdate;
    private bool _hasReleaseNotes;
    private ShortcutBindings _shortcuts;
    private volatile ShortcutRouter _router;
    private UndoHistory? _observedHistory;
    private readonly HashSet<string> _visiblePanels = new(StringComparer.Ordinal);
    private string _soundingText = string.Empty;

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

        // パネルにするモード（素材ブラウザなど）と中央のモード画面を分ける。モード画面は1つ以上必要
        DockPlan = DockLayoutPlan.Create(Modes);
        if (DockPlan.DocumentIds.Count == 0)
        {
            throw new ArgumentException("中央に表示するモード画面が1つもありません。", nameof(modes));
        }

        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _updater = updater ?? throw new ArgumentNullException(nameof(updater));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _time = time ?? TimeProvider.System;
        AppVersion = appVersion;

        // キー割り当て。読み込むまでは初期値で動かす
        ShortcutCatalog = ShortcutCatalog.Create(Modes.Select(m => (m.Id, m.DisplayName)).ToList(), OsInfo.Current);
        _shortcuts = new ShortcutBindings(ShortcutCatalog);
        _router = new ShortcutRouter(_shortcuts);
        MidiShortcuts = new MidiShortcutFilter(() => CurrentModeId, () => _router, id => _dispatcher.Post(() => ExecuteShortcut(id)));

        _updater.StateChanged += (_, _) => _dispatcher.Post(RefreshUpdateStatus);

        // 全画面表示に対応したモードの切り替えを受け取る（表示中のモードのものだけ画面に反映する）
        foreach (IFullScreenMode fullScreen in Modes.OfType<IFullScreenMode>())
        {
            fullScreen.FullScreenChanged += OnModeFullScreenChanged;
        }

        // 音を出すモードの再生状態の変化を受け取り、ステータスバーの「再生中: ○○」を作り直す（音声のスレッドから来てもよいよう画面スレッドへ回す）
        foreach (ISoundSourceMode source in Modes.OfType<ISoundSourceMode>())
        {
            source.SoundingChanged += (_, _) => _dispatcher.Post(RefreshSounding);
        }

        ApplyUpdateCommand = new RelayCommand(RequestUpdateRestart, () => CanApplyUpdate);
        CheckUpdateCommand = new RelayCommand(() => _ = CheckForUpdateAsync(manual: true));
        ShowReleaseNotesCommand = new RelayCommand(() => ReleaseNotesRequested?.Invoke(this, EventArgs.Empty), () => HasReleaseNotes);
        OpenSettingsCommand = new RelayCommand(() => SettingsRequested?.Invoke(this, EventArgs.Empty));
        OpenAboutCommand = new RelayCommand(() => AboutRequested?.Invoke(this, EventArgs.Empty));
        ShowChangelogCommand = new RelayCommand(() => ChangelogRequested?.Invoke(this, EventArgs.Empty));
        ShowUserGuideCommand = new RelayCommand(() => UserGuideRequested?.Invoke(this, EventArgs.Empty));
        OpenManualCommand = new RelayCommand(() => ManualRequested?.Invoke(this, EventArgs.Empty));
        ShowWelcomeCommand = new RelayCommand(() => WelcomeRequested?.Invoke(this, EventArgs.Empty));
        ShowTourCommand = new RelayCommand(() => TourRequested?.Invoke(this, EventArgs.Empty));
        ShowWhatsNewTourCommand = new RelayCommand(
            () => WhatsNewTourRequested?.Invoke(this, EventArgs.Empty),
            () => WhatsNewTour.Latest(WhatsNewTourItems, AppVersion).Count > 0);
        ExitCommand = new RelayCommand(() => ExitRequested?.Invoke(this, EventArgs.Empty));
        SwitchModeCommand = new RelayCommand(p => SwitchTo(p as string ?? string.Empty), _ => true);
        OpenKeyAssignCommand = new RelayCommand(() => KeyAssignRequested?.Invoke(this, EventArgs.Empty));
        UndoCommand = new RelayCommand(() => Undo(), () => CurrentHistory?.CanUndo == true);
        RedoCommand = new RelayCommand(() => Redo(), () => CurrentHistory?.CanRedo == true);
        ResetLayoutCommand = new RelayCommand(() => ResetLayoutRequested?.Invoke(this, EventArgs.Empty));
        StopAllSoundCommand = new RelayCommand(() => StopAllSound());
        ShowSoundingModeCommand = new RelayCommand(() => ShowSoundingMode(), () => HasSoundingMode);
        RefreshSounding();
        InitializeFileCommands();
        InitializeShortcutHelpCommands();
        InitializeStatusCommands();
        InitializeTasks();
    }

    /// <summary>パネル（素材ブラウザなど）を表示して前に出す要求。引数はモードID。</summary>
    public event EventHandler<string>? PanelRequested;

    /// <summary>画面の配置を初期配置に戻す要求</summary>
    public event EventHandler? ResetLayoutRequested;

    /// <summary>モード画面とパネルの初期配置</summary>
    public DockLayoutPlan DockPlan { get; }

    /// <summary>画面の配置を初期配置に戻す（表示メニュー用）</summary>
    public RelayCommand ResetLayoutCommand { get; }

    /// <summary>
    /// 前回保存した画面の配置（ドッキング部品が書き出したもの）。保存がない・形式の版が違うときは null（初期配置にする）。
    /// </summary>
    public string? SavedDockLayout =>
        DockLayoutPlan.ShouldRestore(_appSettings.DockLayout, _appSettings.DockLayoutVersion) ? _appSettings.DockLayout : null;

    /// <summary>パネルとして表示するモードか</summary>
    public bool IsPanel(string? modeId) => DockPlan.IsPanel(modeId);

    /// <summary>パネルが表示中か</summary>
    public bool IsPanelVisible(string modeId) => _visiblePanels.Contains(modeId);

    /// <summary>
    /// パネルの表示・非表示が変わったときに画面から呼ぶ。表示したらモードに OnActivated、隠したら OnDeactivated を呼ぶ。
    /// パネルは今のモード（<see cref="SelectedIndex"/>）を変えない。
    /// </summary>
    /// <returns>状態が変わったら true。パネルでない・同じ状態なら false。</returns>
    public bool SetPanelVisible(string modeId, bool visible)
    {
        if (!DockPlan.IsPanel(modeId))
        {
            return false;
        }

        bool changed = visible ? _visiblePanels.Add(modeId) : _visiblePanels.Remove(modeId);
        if (!changed)
        {
            return false;
        }

        IModeModule panel = Modes.First(m => m.Id == modeId);
        if (visible)
        {
            panel.OnActivated();
        }
        else
        {
            panel.OnDeactivated();
        }

        return true;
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

    /// <summary>使い方の手引きを開く要求</summary>
    public event EventHandler? UserGuideRequested;

    /// <summary>説明書（PDF）を開く要求（開き方は画面側。Core の UserManual.Open を使う）</summary>
    public event EventHandler? ManualRequested;

    /// <summary>ようこそ画面を開く要求</summary>
    public event EventHandler? WelcomeRequested;

    /// <summary>機能ツアーを始める要求</summary>
    public event EventHandler? TourRequested;

    /// <summary>この版の新機能ツアーを始める要求（案内する場所は <see cref="LatestWhatsNewTourSteps"/>）</summary>
    public event EventHandler? WhatsNewTourRequested;

    /// <summary>モードの一覧（タブの並び順）</summary>
    public IReadOnlyList<IModeModule> Modes { get; }

    /// <summary>アプリのバージョン</summary>
    public string AppVersion { get; }

    /// <summary>ウィンドウのタイトル（開発者版の版数なら「開発者版」と付ける）</summary>
    public string WindowTitle => UpdateChannelPolicy.IsPreviewVersion(AppVersion)
        ? $"Music Software P1  v{AppVersion}（開発者版）"
        : $"Music Software P1  v{AppVersion}";

    /// <summary>アプリ全体の設定（読み込み後）</summary>
    public AppSettings AppSettings => _appSettings;

    /// <summary>再起動して更新（普通に閉じて保存したあと、更新を適用して起動し直す）</summary>
    public RelayCommand ApplyUpdateCommand { get; }

    /// <summary>「再起動して更新」が押され、終了後に更新して起動し直す予定か（閉じるのをやめたら false に戻る）</summary>
    public bool RestartAfterExit { get; private set; }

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

    /// <summary>使い方の手引きを表示（「ヘルプ → 使い方」）</summary>
    public RelayCommand ShowUserGuideCommand { get; }

    /// <summary>説明書（PDF）を開く（「ヘルプ → 説明書（PDF）」）</summary>
    public RelayCommand OpenManualCommand { get; }

    /// <summary>ようこそ画面を表示（「ヘルプ → ようこそ画面」）</summary>
    public RelayCommand ShowWelcomeCommand { get; }

    /// <summary>機能ツアーを始める（「ヘルプ → 機能ツアー」）</summary>
    public RelayCommand ShowTourCommand { get; }

    /// <summary>この版の新機能ツアーを始める（「ヘルプ → この版の新機能ツアー」。案内がない版では押せない）</summary>
    public RelayCommand ShowWhatsNewTourCommand { get; }

    /// <summary>新機能ツアーの定義（既定は <see cref="WhatsNewTour.Items"/>。テストで差し替える）</summary>
    public IReadOnlyList<WhatsNewTourItem> WhatsNewTourItems { get; set; } = WhatsNewTour.Items;

    /// <summary>「ヘルプ → この版の新機能ツアー」で案内する場所（最初の「新しい機能・変更点」を含む。なければ空）</summary>
    public IReadOnlyList<TourStep> LatestWhatsNewTourSteps => WhatsNewTour.BuildSteps(WhatsNewTour.Latest(WhatsNewTourItems, AppVersion));

    /// <summary>使い方の手引きのページ（docs/使い方/ の順）。<see cref="LoadUserGuide"/> で読み込む。</summary>
    public IReadOnlyList<UserGuidePage> UserGuide { get; private set; } = Array.Empty<UserGuidePage>();

    /// <summary>使い方の手引きで最初に見せるページ（表示中のモードのページ。なければ先頭、ページがなければ -1）</summary>
    public int UserGuideStartIndex => UserGuideParser.IndexFor(UserGuide, CurrentModeId);

    /// <summary>起動時にようこそ画面を出すか（<see cref="Initialize"/> のあとに使う。初めての起動で、まだ出していないときだけ）</summary>
    public bool NeedsWelcome => WelcomeGuide.ShouldShowOnStartup(_appSettings.WelcomeShown, usedBefore: _appSettings.LastModeId is not null);

    /// <summary>キー割り当て画面を開く</summary>
    public RelayCommand OpenKeyAssignCommand { get; }

    /// <summary>割り当てられるコマンドの一覧</summary>
    public ShortcutCatalog ShortcutCatalog { get; }

    /// <summary>
    /// 画面のツールチップ等にキーを出すための表記元（Issue #182）。割り当てを読んだとき・変えたときに知らせる。
    /// 既定はアプリ全体の <see cref="ShortcutHints.Default"/>（試験では別のものに差し替える）。
    /// </summary>
    public ShortcutHints ShortcutHints { get; init; } = ShortcutHints.Default;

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

    /// <summary>
    /// 選択中のモード画面。切り替えると前のモードに OnDeactivated、新しいモードに OnActivated を呼ぶ。
    /// パネルのモードを指定したときは選択を変えず、そのパネルの表示を求める（<see cref="PanelRequested"/>）。
    /// </summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int index = Math.Clamp(value, 0, Modes.Count - 1);
            if (DockPlan.IsPanel(Modes[index].Id))
            {
                PanelRequested?.Invoke(this, Modes[index].Id);
                return;
            }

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
            RefreshFileCommands();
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

    /// <summary>出力デバイス名（ステータスバー表示用）</summary>
    public string OutputDeviceName
    {
        get => _outputDeviceName;
        set => SetProperty(ref _outputDeviceName, value);
    }

    /// <summary>使っている MIDI 機器（ステータスバー表示用）</summary>
    public IReadOnlyList<string> MidiDevices => _midiDevices;

    /// <summary>ステータスバーの MIDI 表示（「MIDI: 未接続」「MIDI: 機器名」など）</summary>
    public string MidiStatusText => MidiDeviceMenu.StatusText(_midiDevices);

    /// <summary>ステータスバーの MIDI ボタンのヒント</summary>
    public string MidiToolTip => MidiDeviceMenu.ToolTip(_midiDevices);

    /// <summary>MIDI の信号が来たとき（UI スレッドで、間引いて起こす）。画面は印を光らせる。</summary>
    public event EventHandler? MidiActivity;

    /// <summary>すべての音を止める（Ctrl+.、ステータスバー・メニュー用）</summary>
    public RelayCommand StopAllSoundCommand { get; }

    /// <summary>音を出しているモードへ移る（ステータスバーの「再生中: ○○」を押したとき）</summary>
    public RelayCommand ShowSoundingModeCommand { get; }

    /// <summary>音を出しているモード（タブの並び順）。<see cref="ISoundSourceMode.IsSounding"/> が true のもの。</summary>
    public IReadOnlyList<IModeModule> SoundingModes =>
        Modes.Where(m => m is ISoundSourceMode { IsSounding: true }).ToList();

    /// <summary>ステータスバーに出す「再生中: プレイヤー、シーケンサー」。鳴っていなければ空文字。</summary>
    public string SoundingText
    {
        get => _soundingText;
        private set
        {
            if (SetProperty(ref _soundingText, value))
            {
                OnPropertyChanged(nameof(HasSoundingMode));
                ShowSoundingModeCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>ステータスバーの ■ のツールチップ（今のキー割り当てを添える。キーがなければ名前だけ）</summary>
    public string StopAllSoundToolTip
    {
        get
        {
            string key = KeyTextOf(StopAllSoundId);
            return key.Length == 0 ? "すべての音を止める" : $"すべての音を止める（{key}）";
        }
    }

    /// <summary>音を出しているモードがあるか（ステータスバーの表示切り替え用）</summary>
    public bool HasSoundingMode => _soundingText.Length > 0;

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
        LoadRecentFiles(_appSettings);
        var bindings = new ShortcutBindings(ShortcutCatalog);
        int invalid = bindings.Load(_appSettings.KeyBindings, _appSettings.MidiBindings);
        if (invalid > 0)
        {
            _logger.Warn($"キー割り当ての保存値を {invalid} 件読めなかったため、初期値を使います");
        }

        SetShortcuts(bindings);

        // 前回のモード画面を選ぶ（パネルは選ばない）。見つからなければ先頭のモード画面
        int index = IndexOfDocument(DockPlan.DocumentIds[0]);
        if (DockPlan.IsDocument(_appSettings.LastModeId))
        {
            index = IndexOfDocument(_appSettings.LastModeId!);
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

    /// <summary>
    /// キー入力を振り分ける（詳細設計書 2.9）。キー割り当てに従い、表示中のモードのコマンドなら「元のキー」に
    /// 読み替えてモードへ渡す。アプリ全体のコマンドは、まずモードへ渡し、処理されなければシェルで実行する。
    /// 付け替えて使われなくなった初期値のキーはどこへも渡さない。
    /// </summary>
    /// <returns>処理した場合 true</returns>
    public bool HandleKey(KeyInput key) => HandleKey(key, null);

    /// <summary>
    /// キー入力を振り分ける。<paramref name="focusedPanelId"/> にパネルのモードIDを渡すと（パネルの中に文字入力以外のフォーカスがあるとき）、
    /// モードのキーは今のモード画面ではなくそのパネルへ渡す（パネルでのスペースキーで裏のモード画面が再生を始めないように）。
    /// アプリ全体のコマンドと元に戻す・やり直しは、パネルにフォーカスがあっても今までどおり動く。
    /// </summary>
    /// <returns>処理した場合 true</returns>
    public bool HandleKey(KeyInput key, string? focusedPanelId)
    {
        ArgumentNullException.ThrowIfNull(key);
        IModeModule target = DockPlan.IsPanel(focusedPanelId) ? Modes.First(m => m.Id == focusedPanelId) : SelectedMode;
        KeyRoute route = _router.Resolve(key, target.Id);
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

                return target.HandleKey(key);
            case KeyRouteKind.AppCommand when route.CommandId == StopAllSoundId:
                // すべての音を止めるは、鍵盤に使うモードでも必ず効くよう、モードより先に処理する（詳細設計書 2.21）。
                // 離したときはモードへそのまま渡す
                if (key.IsDown)
                {
                    StopAllSound();
                    return true;
                }

                return target.HandleKey(key);
            case KeyRouteKind.AppCommand when FileCommandOf(route.CommandId!) is { } fileCommand:
                // ファイルの操作も、パッドや鍵盤に使う文字キー（S・O など）より先に処理する。表示中のモードが
                // 対応していないとき・離したときはモードへそのまま渡す。押しっぱなしの繰り返しでは画面を何度も開かない
                if (key.IsDown && CanExecuteFile(fileCommand))
                {
                    if (!key.IsRepeat)
                    {
                        ExecuteFile(fileCommand);
                    }

                    return true;
                }

                return target.HandleKey(key);
            case KeyRouteKind.AppCommand:
                // これまでどおり先にモードへ渡し、処理されなければ押したときだけ動かす（押しっぱなしの繰り返しでも動く）
                return target.HandleKey(key) || (key.IsDown && ExecuteAppCommand(route.CommandId!));
            case KeyRouteKind.Blocked:
                return false;
            default:
                return target.HandleKey(route.Key!);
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
        ShortcutHints.Update(bindings);
        OnPropertyChanged(nameof(StopAllSoundToolTip));
        ShortcutsChanged?.Invoke(this, EventArgs.Empty);
    }

    private int IndexOfDocument(string modeId) => Modes.ToList().FindIndex(m => m.Id == modeId);

    /// <summary>
    /// 次（step=+1）・前（step=-1）のモード画面の番号。パネルは飛ばし、端では反対の端へ回る。
    /// モード画面は必ず1つ以上ある（コンストラクタで確かめる）ので、いつか必ず止まる。
    /// </summary>
    private int StepDocument(int from, int step)
    {
        int index = from;
        do
        {
            index = (index + step + Modes.Count) % Modes.Count;
        }
        while (DockPlan.IsPanel(Modes[index].Id));

        return index;
    }

    /// <summary>「すべての音を止める」のコマンドID</summary>
    internal const string StopAllSoundId = "App.StopAllSound";

    /// <summary>
    /// すべてのモードの音を止める（<see cref="ISoundSourceMode.StopSound"/>）。録音は止めない。
    /// 1つのモードで失敗しても、ほかのモードは止める。
    /// </summary>
    /// <returns>常に true（キーを処理したことを表す）</returns>
    public bool StopAllSound()
    {
        foreach (ISoundSourceMode source in Modes.OfType<ISoundSourceMode>())
        {
            try
            {
                source.StopSound();
            }
            catch (Exception ex)
            {
                _logger.Error($"モード「{((IModeModule)source).DisplayName}」の音を止められませんでした", ex);
            }
        }

        RefreshSounding();
        Report("すべての音を止めました");
        return true;
    }

    /// <summary>
    /// 音を出しているモードへ移る。今のモードより後ろ（端では先頭へ回る）で最初に鳴っているモードを選ぶので、
    /// 押すたびに鳴っているモードを順に回れる。今のモードしか鳴っていない・どれも鳴っていなければ何もしない。
    /// </summary>
    /// <returns>移ったなら true</returns>
    public bool ShowSoundingMode()
    {
        // タブを選ぶ前（-1）は先頭から探す。今のモードは最後に回ってくるので飛ばす
        for (int step = 1; step <= Modes.Count; step++)
        {
            int index = (_selectedIndex + step) % Modes.Count;
            if (index != _selectedIndex && Modes[index] is ISoundSourceMode { IsSounding: true })
            {
                SwitchTo(Modes[index].Id);
                return true;
            }
        }

        return false;
    }

    /// <summary>ステータスバーの「再生中: ○○」を作り直す（画面スレッドで呼ぶ）。</summary>
    internal void RefreshSounding()
    {
        IReadOnlyList<IModeModule> sounding = SoundingModes;
        SoundingText = sounding.Count == 0 ? string.Empty : "再生中: " + string.Join("、", sounding.Select(m => m.DisplayName));
    }

    private static bool IsEditCommand(string commandId) => commandId is "Edit.Undo" or "Edit.Redo";

    /// <summary>アプリ全体のコマンドを実行する。知らないIDなら false。</summary>
    internal bool ExecuteAppCommand(string commandId)
    {
        const string modePrefix = "App.Mode.";
        switch (commandId)
        {
            case "App.NextMode":
                SelectedIndex = StepDocument(SelectedIndex, +1);
                return true;
            case "App.PreviousMode":
                SelectedIndex = StepDocument(SelectedIndex, -1);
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
            case KeyListId:
                KeyListRequested?.Invoke(this, EventArgs.Empty);
                return true;
            case FeatureSearch.CommandId:
                FeatureSearchRequested?.Invoke(this, EventArgs.Empty);
                return true;
            case StopAllSoundId:
                return StopAllSound();
            default:
                if (FileCommandOf(commandId) is { } fileCommand)
                {
                    return ExecuteFile(fileCommand);
                }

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
    /// 更新して最初の起動なら、前に見た版より新しく今の版までの変更点を返す（新しい順。出さないときは空）。
    /// 開発者版では、開発中の版の項目も「開発中」として含める（<see cref="WhatsNewPolicy"/>）。
    /// 今の版を「見た版」として記録し、次からは出さない。
    /// </summary>
    public IReadOnlyList<ChangelogEntry> TakeWhatsNew()
    {
        bool usedBefore = _appSettings.LastModeId is not null;
        IReadOnlyList<ChangelogEntry> entries = WhatsNewPolicy.SelectEntries(
            Changelog,
            _appSettings.LastSeenVersion,
            usedBefore,
            AppVersion);

        // 新機能ツアーで案内する項目も、見た版を書き換える前に選んでおく（TakeWhatsNewTour で受け取る）
        _pendingWhatsNewTour = WhatsNewTour.Select(WhatsNewTourItems, _appSettings.LastSeenVersion, usedBefore, AppVersion, _appSettings.SeenWhatsNewTourIds);

        if (_appSettings.LastSeenVersion != AppVersion)
        {
            if (_appSettings.LastSeenVersion is null && !usedBefore)
            {
                // 初めての起動：初回の機能ツアーで全体を見るので、今の版までの案内は見たことにする
                MarkWhatsNewTourSeen(WhatsNewTour.KnownAtFirstLaunch(WhatsNewTourItems, AppVersion));
            }

            _appSettings.LastSeenVersion = AppVersion;
            _settings.Save(ModeIds.App, _appSettings);
            _settings.Flush();
        }

        return entries;
    }

    /// <summary>
    /// <see cref="TakeWhatsNew"/> のあと（変更点の画面を閉じたあと）に呼ぶ。更新して最初の起動なら、新機能ツアーで案内する場所を返す
    /// （最初の「新しい機能・変更点」を含む。出さないときは空）。返した項目は見たと記録し、次からは出さない。
    /// </summary>
    public IReadOnlyList<TourStep> TakeWhatsNewTour()
    {
        IReadOnlyList<WhatsNewTourItem> selected = _pendingWhatsNewTour;
        _pendingWhatsNewTour = Array.Empty<WhatsNewTourItem>();
        if (selected.Count == 0)
        {
            return Array.Empty<TourStep>();
        }

        MarkWhatsNewTourSeen(selected.Select(item => item.Id));
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();
        return WhatsNewTour.BuildSteps(selected);
    }

    // 見た新機能ツアーの項目を設定に足す（保存は呼び出し側）
    private void MarkWhatsNewTourSeen(IEnumerable<string> ids)
    {
        List<string> seen = _appSettings.SeenWhatsNewTourIds ??= new List<string>();
        foreach (string id in ids)
        {
            if (!seen.Contains(id))
            {
                seen.Add(id);
            }
        }
    }

    /// <summary>使い方の手引き（docs/使い方/*.md の中身、ファイル名の順）を読み込む。null や読めないものは飛ばす。</summary>
    public void LoadUserGuide(IEnumerable<string?> markdowns)
    {
        UserGuide = UserGuideParser.Parse(markdowns);
        OnPropertyChanged(nameof(UserGuide));
    }

    /// <summary>ようこそ画面を出したことを記録する（次の起動からは出さない）。すでに記録済みなら何もしない。</summary>
    public void MarkWelcomeShown()
    {
        if (_appSettings.WelcomeShown)
        {
            return;
        }

        _appSettings.WelcomeShown = true;
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();
    }

    /// <summary>
    /// ようこそ画面で選んだことを行う：そのモードを開き、次にすることをステータスバーに出す。
    /// 「サンプル曲を開く」はシーケンサー（<see cref="ISampleSongHost"/>）にサンプル曲を開かせる。「機能ツアーを見る」は <see cref="TourRequested"/> を出す。
    /// </summary>
    /// <returns>行えたら true。サンプル曲を開けるモードがない・取り消した・開けなかったら false</returns>
    /// <exception cref="ArgumentOutOfRangeException">選択肢にない値</exception>
    public bool ApplyWelcomeChoice(WelcomeChoice choice)
    {
        WelcomeItem item = WelcomeGuide.Find(choice) ?? throw new ArgumentOutOfRangeException(nameof(choice), choice, "ようこそ画面の選択肢にない値です。");
        if (choice == WelcomeChoice.Tour)
        {
            TourRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (choice == WelcomeChoice.OpenSample)
        {
            ISampleSongHost? host = Modes.OfType<ISampleSongHost>().FirstOrDefault();
            if (host is null)
            {
                Report(WelcomeGuide.SampleUnavailableMessage);
                return false;
            }

            SwitchTo(item.ModeId!);
            if (!host.OpenSampleSong())
            {
                return false;
            }
        }
        else
        {
            SwitchTo(item.ModeId!);
        }

        Report(item.Hint!);
        return true;
    }

    /// <summary>機能ツアーの場所を見せる前に呼ぶ。モードの指定があればそのモード（パネルなら表示）へ切り替える。</summary>
    public void ApplyTourStep(TourStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (step.ModeId is not null)
        {
            SwitchTo(step.ModeId);
        }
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

    /// <summary>
    /// 使う MIDI 機器だけを変えて保存する（ステータスバーからの切り替え用）。今と同じなら何もしない。
    /// </summary>
    /// <param name="deviceName">デバイス名（null はすべての機器）</param>
    /// <returns>変更した（MIDI 入力を開き直す必要がある）場合 true</returns>
    public bool ChangeMidiInputDevice(string? deviceName)
    {
        if (deviceName == _appSettings.MidiInputDevice)
        {
            return false;
        }

        _appSettings.MidiInputDevice = deviceName;
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();
        Report(deviceName is null ? "つないだ MIDI 機器をすべて使います" : $"MIDI 機器を切り替えました: {deviceName}");
        return true;
    }

    /// <summary>
    /// 使っている MIDI 機器の表示を更新する（UI スレッドで呼ぶ）。つないだ・外れた機器があればステータスバーで知らせる。
    /// </summary>
    /// <param name="openDevices">いま開いている機器</param>
    /// <param name="added">新しく開いた機器</param>
    /// <param name="removed">外れた機器</param>
    public void UpdateMidiDevices(IReadOnlyList<string> openDevices, IReadOnlyList<string> added, IReadOnlyList<string> removed)
    {
        ArgumentNullException.ThrowIfNull(openDevices);
        _midiDevices = openDevices.ToList();
        OnPropertyChanged(nameof(MidiDevices));
        OnPropertyChanged(nameof(MidiStatusText));
        OnPropertyChanged(nameof(MidiToolTip));
        if (MidiDeviceMenu.ChangeMessage(added, removed) is { } message)
        {
            Report(message);
        }
    }

    /// <summary>MIDI の信号が来たことを記録する（MIDI のスレッドから呼ぶ）。間引いて UI スレッドで <see cref="MidiActivity"/> を起こす。</summary>
    public void PulseMidiActivity()
    {
        if (_midiLamp.Pulse(_time.GetUtcNow().ToUnixTimeMilliseconds()))
        {
            _dispatcher.Post(() => MidiActivity?.Invoke(this, EventArgs.Empty));
        }
    }

    /// <summary>すべてのモードに終了してよいかを確認する。</summary>
    public Task<bool> CanCloseAsync() => CanCloseAsync(null);

    /// <summary>
    /// すべてのモードに終了してよいかを確認する。<paramref name="dialogs"/> を渡すと、保存していない変更
    /// （<see cref="IUnsavedChangesMode"/>）を先にまとめて1回だけ確認し、そのモードの CanCloseAsync は呼ばない。
    /// </summary>
    /// <param name="dialogs">まとめて確認するときのダイアログ。null なら各モードが順に確認する</param>
    public async Task<bool> CanCloseAsync(IDialogService? dialogs)
    {
        bool canClose = false;
        try
        {
            canClose = await CanCloseCoreAsync(dialogs).ConfigureAwait(true);
            return canClose;
        }
        finally
        {
            // 閉じるのをやめたとき（キャンセル・例外）は「再起動して更新」も取りやめる。次に × で閉じたときに再起動しないように
            if (!canClose)
            {
                RestartAfterExit = false;
            }
        }
    }

    private async Task<bool> CanCloseCoreAsync(IDialogService? dialogs)
    {
        if (dialogs is not null && !await UnsavedChangesPrompt.ConfirmAsync(Modes, dialogs, SwitchTo).ConfigureAwait(true))
        {
            return false;
        }

        foreach (IModeModule mode in Modes)
        {
            if (dialogs is not null && mode is IUnsavedChangesMode)
            {
                continue;
            }

            if (!await mode.CanCloseAsync().ConfigureAwait(true))
            {
                SwitchTo(mode.Id);
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 「再起動して更新」。すぐには再起動せず、× で閉じるときと同じ流れ（保存の確認 → 各モードの設定・プレイリストの保存）で
    /// 画面を閉じ、<see cref="Shutdown"/> で更新の適用と再起動を予約する。以前は終了処理を通らずに再起動していたため、
    /// プレイリストなどが保存されず消えていた。画面を閉じる依頼（<see cref="ExitRequested"/>）は、更新内容の小窓から
    /// 押されたときに小窓が閉じきってから届くよう、画面スレッドへ回して出す。
    /// </summary>
    private void RequestUpdateRestart()
    {
        // 押せるのは更新の準備ができているときだけ（ApplyUpdateCommand の CanExecute が CanApplyUpdate）
        RestartAfterExit = true;
        _dispatcher.Post(() => ExitRequested?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>
    /// 各モードの設定とアプリ全体の設定を、今の状態で settings.json へ書き出す（設定のまとめを書き出す前に呼ぶ。Issue #183）。
    /// 終了処理（<see cref="Shutdown"/>）と違い、ウィンドウの位置・画面の配置は書き換えず、モードも閉じない。
    /// </summary>
    public void SaveSettingsNow()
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

        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();
    }

    /// <summary>
    /// 終了処理。各モードの設定とウィンドウ位置を保存し、更新があれば終了後の適用を予約する。
    /// </summary>
    /// <param name="window">ウィンドウの位置（null なら前回の値のまま）</param>
    /// <param name="dockLayout">画面の配置（null なら前回の値のまま）</param>
    public void Shutdown(WindowPlacement? window, string? dockLayout = null)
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
        if (dockLayout is not null)
        {
            _appSettings.DockLayout = dockLayout;
            _appSettings.DockLayoutVersion = DockLayoutPlan.CurrentVersion;
        }
        _settings.Save(ModeIds.App, _appSettings);
        _settings.Flush();

        _updater.OnAppExit(RestartAfterExit);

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
