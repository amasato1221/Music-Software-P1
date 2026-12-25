using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Core.Events;
using MusicSoftware.App.Avalonia.Docking;
using MusicSoftware.Audio.Mixing;
using MusicSoftware.Core.Changelog;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Files;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Player;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Modes;
using MusicSoftware.Shared.Avalonia.Services;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.App.Avalonia.Views;

/// <summary>
/// メイン画面（シェル、Avalonia 版）。モード画面とパネルの配置（ドッキング）、メニュー、ステータスバーを持つ。
/// WPF 版の MainWindow と同じ動きにする。違い：配置は別の名前で保存する（<see cref="DockLayoutState.SettingsId"/>）、
/// Mac では ⌘ を Ctrl として扱う、全画面の間も切り離したウィンドウはそのまま。
/// </summary>
public sealed class MainWindow : Window
{
    /// <summary>「操作の履歴」に並べる最大件数</summary>
    internal const int HistoryMenuMax = 30;

    /// <summary>不具合の情報を送るかの問い（初回だけ）</summary>
    internal const string CrashConsentMessage =
        "アプリで不具合やクラッシュが起きたとき、その情報を作成者に自動で送ってもよいですか？\n\n"
        + "送るもの：エラーの内容、アプリと OS の版、直前のログ（50行まで）\n"
        + "YouTube の取り込みに失敗したときは、そのリンクと取り込みの記録も送ります\n"
        + "送らないもの：ユーザー名、PC 名、IP アドレス、ファイルの名前と場所（拡張子だけ残します）\n\n"
        + "あとから「ツール > 設定」でいつでも変えられます。";

    private static MainWindow? s_current;

    private readonly ShellViewModel _shell;
    private readonly FocusInputTracker _focusInput = new();
    private readonly AppServices _services;
    private readonly ISettingsStore _settings;
    private readonly OsKind _os;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _midiLampTimer = new() { Interval = TimeSpan.FromMilliseconds(MidiActivityLamp.LitMilliseconds) };
    private static readonly IBrush MidiLampOn = new SolidColorBrush(Color.FromRgb(0x18, 0xC4, 0xDA));
    private static readonly IBrush MidiLampOff = new SolidColorBrush(Color.FromRgb(0x4A, 0x4E, 0x56));
    private readonly WindowCloseGuard _closeGuard = new();
    private readonly KeyRepeatTracker _keyRepeat = new();
    private readonly Dictionary<string, DockItem> _dockItems = new(StringComparer.Ordinal);
    private readonly DockLayoutBuilder _dockBuilder;
    private readonly Dock.Model.Mvvm.Factory _factory = new() { HideToolsOnClose = true, HideDocumentsOnClose = false };
    private bool _syncingDock;
    private IRootDock _root;

    // 全画面表示の前のウィンドウの状態と、全画面用の置き場所へ移した中身
    private bool _isFullScreen;
    private TaskCompletionSource? _tourDone;
    private WindowState _savedState;
    private IModeDockable? _fullScreenDockable;

    // 最大化・全画面の間も「元に戻したときの位置」を保存するため、通常の状態のときの位置と大きさを覚えておく
    private Rect _normalBounds;

    static MainWindow()
    {
        // 切り離したウィンドウでもキー操作（再生・ショートカット）が効くよう、メイン画面と同じ振り分けへ渡す
        KeyDownEvent.AddClassHandler<HostWindow>((_, e) => OnFloatingKey(e, isDown: true), RoutingStrategies.Tunnel);
        KeyUpEvent.AddClassHandler<HostWindow>((_, e) => OnFloatingKey(e, isDown: false), RoutingStrategies.Tunnel);
    }

    /// <summary>作成する。</summary>
    /// <param name="shell">シェル</param>
    /// <param name="factories">全モード</param>
    /// <param name="services">デバイス類</param>
    /// <param name="settings">設定の保存先（画面の配置を保存する）</param>
    internal MainWindow(ShellViewModel shell, IReadOnlyList<IModeViewFactory> factories, AppServices services, ISettingsStore settings)
        : this(shell, factories, services, settings, OsInfo.Current)
    {
    }

    /// <summary>OS を指定して作成する（テスト用）。</summary>
    internal MainWindow(ShellViewModel shell, IReadOnlyList<IModeViewFactory> factories, AppServices services, ISettingsStore settings, OsKind os)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        ArgumentNullException.ThrowIfNull(factories);
        _os = os;
        s_current = this;

        Title = shell.WindowTitle;
        Width = 1200;
        Height = 800;
        MinWidth = 800;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = LoadIcon(IconUri);

        BuildDockItems(factories);
        _dockBuilder = new DockLayoutBuilder(shell.DockPlan, _dockItems, services.Logger, _factory);
        DockHost = new DockControl { Factory = _factory, InitializeFactory = true, InitializeLayout = false };
        DockHost.DataTemplates.Add(DockableViewHost.ViewTemplate);
        _root = _dockBuilder.Restore(LoadDockLayout(), null, out _);
        DockHost.Layout = _root;

        MainMenu = BuildMenu();

        // Mac はウィンドウ内のメニューを隠し、画面上部のメニューバーに出す（中身は UpdateMenuGestures で作る）
        MainMenu.IsVisible = _os != OsKind.MacOS;
        StatusBar = BuildStatusBar();
        FullScreenHost = new ContentControl { IsVisible = false, Focusable = false };
        var body = new Grid();
        body.Children.Add(DockHost);
        body.Children.Add(FullScreenHost);
        var root = new DockPanel();
        DockPanel.SetDock(MainMenu, global::Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(StatusBar, global::Avalonia.Controls.Dock.Bottom);
        root.Children.Add(MainMenu);
        root.Children.Add(StatusBar);
        root.Children.Add(body);
        CoachMark.SetId(MainMenu, TourTargets.Menu);
        CoachMark.SetId(DockHost, TourTargets.Modes);
        CoachMark.SetId(StatusBar, TourTargets.StatusBar);

        // 機能ツアーのコーチマークは画面全体（メニューも含む）に重ねる
        TourOverlay = new CoachMarkOverlay();
        var layers = new Grid();
        layers.Children.Add(root);
        layers.Children.Add(TourOverlay);
        // 表示の大きさ（設定）は一番外側にかける（RenderScaling ではなく LayoutTransformControl。Issue #125）
        ScaleHost = new LayoutTransformControl { Child = layers };
        Content = ScaleHost;
        ApplyUiScale(shell.AppSettings.UiScalePercent);

        _factory.ActiveDockableChanged += OnActiveDockableChanged;
        _factory.DockableHidden += (_, e) => SyncPanelVisible(e.Dockable);
        _factory.DockableRestored += (_, e) => SyncPanelVisible(e.Dockable);
        _factory.DockableClosed += (_, e) => SyncPanelVisible(e.Dockable);
        AfterLayoutChanged();
        RestorePlacement(shell.AppSettings.Window);

        shell.PanelRequested += (_, id) => ShowPanel(id);
        shell.ResetLayoutRequested += (_, _) => ResetLayout();
        shell.SettingsRequested += (_, _) => _ = OpenSettingsAsync();
        shell.KeyAssignRequested += (_, _) => _ = OpenKeyAssignAsync();
        shell.ShortcutsChanged += (_, _) => UpdateMenuGestures();
        shell.AboutRequested += (_, _) => _ = new AboutWindow(shell).ShowDialog<bool>(this);
        shell.ReleaseNotesRequested += (_, _) => _ = new ReleaseNotesWindow(shell).ShowDialog<bool>(this);
        shell.ChangelogRequested += (_, _) => _ = new ChangelogWindow("更新履歴", shell.Changelog).ShowDialog<bool>(this);
        shell.UserGuideRequested += (_, _) => _ = new UserGuideWindow(shell.UserGuide, shell.UserGuideStartIndex).ShowDialog<bool>(this);
        shell.ManualRequested += (_, _) => OpenManual();
        shell.WelcomeRequested += (_, _) => _ = new WelcomeWindow(shell).ShowDialog<bool>(this);
        shell.TourRequested += (_, _) => _ = RunTourAsync();
        shell.StatusHistoryRequested += (_, _) => _ = new StatusHistoryWindow(shell.StatusHistory).ShowDialog<bool>(this);
        shell.KeyListRequested += (_, _) => _ = new KeyListWindow(shell, _os).ShowDialog<bool>(this);
        shell.FeatureSearchRequested += (_, _) => _ = new FeatureSearchWindow(shell, _os).ShowDialog<bool>(this);
        shell.FeatureLocateRequested += (_, step) => _ = RunTourAsync(new[] { step });
        shell.WhatsNewTourRequested += (_, _) => _ = RunTourAsync(shell.LatestWhatsNewTourSteps);
        shell.ExitRequested += (_, _) => Close();
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.IsFullScreen))
            {
                ApplyFullScreen(_shell.IsFullScreen);
            }
            else if (e.PropertyName == nameof(ShellViewModel.SelectedIndex))
            {
                ActivateDocument(_shell.CurrentModeId);
            }
            else if (e.PropertyName == nameof(ShellViewModel.TaskProgress))
            {
                _services.AppIcon.Show(_shell.TaskProgress);
            }

            RefreshStatus();
        };

        // 時間のかかる処理が終わったら、アプリが手前になければ Dock のアイコンを跳ねさせる（設定でオフにできる、Issue #181）
        shell.AttentionRequested += (_, _) =>
        {
            if (!IsActive)
            {
                _services.AppIcon.RequestAttention();
            }
        };
        UpdateMenuGestures();
        RefreshStatus();

        // ステータスメッセージを一定時間で消すためのタイマー
        _statusTimer.Tick += (_, _) => OnStatusTick();
        _statusTimer.Start();

        // MIDI の信号が来たら丸を光らせ、しばらく来なければ消す（詳細設計書 2.27）
        _midiLampTimer.Tick += (_, _) => TurnOffMidiLamp();
        shell.MidiActivity += (_, _) => LightMidiLamp();

        AddHandler(KeyDownEvent, (_, e) => e.Handled = RouteKey(e, isDown: true), RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, _) => _focusInput.OnPointerPressed(), RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyUpEvent, (_, e) => e.Handled = RouteKey(e, isDown: false), RoutingStrategies.Tunnel);
        Deactivated += (_, _) => _keyRepeat.Reset();
        PositionChanged += (_, _) => RememberNormalBounds();
        Resized += (_, _) => RememberNormalBounds();
    }

    /// <summary>ドッキング部品</summary>
    internal DockControl DockHost { get; }

    /// <summary>全画面表示の間だけ表示中のモード画面を置く場所</summary>
    internal ContentControl FullScreenHost { get; }

    /// <summary>表示の大きさをかける入れ物（メイン画面の一番外側）</summary>
    internal LayoutTransformControl ScaleHost { get; }

    /// <summary>
    /// 表示の大きさ（百分率）をメイン画面全体にかける。選択肢にない値は 100%（Issue #125）。
    /// メニューの開いた中身や切り離したウィンドウは別の表示なので対象外。
    /// </summary>
    /// <param name="percent">表示の大きさ（90/100/125/150）</param>
    internal void ApplyUiScale(int percent) => UiScaleTransform.Apply(ScaleHost, UiScale.ToFactor(percent));

    /// <summary>メニュー</summary>
    internal Menu MainMenu { get; }

    /// <summary>ステータスバー</summary>
    internal Border StatusBar { get; }

    /// <summary>ステータスメッセージ</summary>
    internal TextBlock StatusText { get; private set; } = null!;

    /// <summary>時間のかかる処理の進み具合（棒と文、処理がなければ隠す。Issue #181）</summary>
    internal StackPanel TaskProgressPanel { get; private set; } = null!;

    /// <summary>進み具合の棒</summary>
    internal ProgressBar TaskProgressBar { get; private set; } = null!;

    /// <summary>進み具合の文（「書き出し 45%」）</summary>
    internal TextBlock TaskProgressText { get; private set; } = null!;

    /// <summary>お知らせの種類の記号（注意 ⚠・失敗 ✖。情報は空）</summary>
    internal TextBlock StatusIconText { get; private set; } = null!;

    /// <summary>お知らせの文のボタン（押すとお知らせの履歴を開く）</summary>
    internal Button StatusMessageButton { get; private set; } = null!;

    /// <summary>お知らせを閉じる ×（注意・失敗のときだけ出す）</summary>
    internal Button DismissStatusButton { get; private set; } = null!;

    /// <summary>お知らせの「次の行動」のボタン</summary>
    internal Button StatusActionButton { get; private set; } = null!;

    /// <summary>まだ見ていない注意・失敗の件数（「⚠ 2」。押すと履歴を開く）</summary>
    internal Button UnreadAlertButton { get; private set; } = null!;

    /// <summary>更新の状態</summary>
    internal TextBlock UpdateStatusText { get; private set; } = null!;

    /// <summary>「更新内容」ボタン</summary>
    internal Button ReleaseNotesButton { get; private set; } = null!;

    /// <summary>「再起動して更新」ボタン</summary>
    internal Button ApplyUpdateButton { get; private set; } = null!;

    /// <summary>出力デバイスのボタン（押すと一覧を出す）</summary>
    internal Button OutputDeviceButton { get; private set; } = null!;

    /// <summary>ステータスバーの音声処理の負荷</summary>
    internal TextBlock AudioLoadText { get; private set; } = null!;

    /// <summary>ステータスバーの「バッファを大きく…」（音切れが起きたときだけ）</summary>
    internal Button BufferAdviceButton { get; private set; } = null!;

    /// <summary>ステータスバーの「再生中: ○○」（押すとそのモードへ移る。詳細設計書 2.21）</summary>
    internal Button SoundingModeButton { get; private set; } = null!;

    /// <summary>ステータスバーの「すべての音を止める」（■）</summary>
    internal Button StopAllSoundButton { get; private set; } = null!;

    /// <summary>「再生中」と ■ をまとめた部分（鳴っているモードがあるときだけ出す）</summary>
    internal StackPanel SoundingPanel { get; private set; } = null!;

    /// <summary>MIDI 機器のボタン（押すと一覧を出す。詳細設計書 2.27）</summary>
    internal Button MidiDeviceButton { get; private set; } = null!;

    /// <summary>MIDI 機器のボタンの文字</summary>
    internal TextBlock MidiDeviceText { get; private set; } = null!;

    /// <summary>MIDI の信号が来たら光る丸</summary>
    internal Ellipse MidiLamp { get; private set; } = null!;

    /// <summary>MIDI 機器の一覧（開いている間）</summary>
    internal ContextMenu? MidiDeviceMenu { get; private set; }

    /// <summary>出力デバイスの一覧（開いている間）</summary>
    internal ContextMenu? OutputDeviceMenu { get; private set; }

    /// <summary>編集メニュー</summary>
    internal MenuItem EditMenu { get; private set; } = null!;

    /// <summary>元に戻す</summary>
    internal MenuItem UndoMenuItem { get; private set; } = null!;

    /// <summary>やり直し</summary>
    internal MenuItem RedoMenuItem { get; private set; } = null!;

    /// <summary>操作の履歴</summary>
    internal MenuItem HistoryMenu { get; private set; } = null!;

    /// <summary>表示メニュー</summary>
    internal MenuItem ViewMenu { get; private set; } = null!;

    /// <summary>設定</summary>
    internal MenuItem SettingsMenuItem { get; private set; } = null!;

    /// <summary>キー割り当て</summary>
    internal MenuItem KeyAssignMenuItem { get; private set; } = null!;

    /// <summary>キーの一覧（ヘルプ、Issue #182）</summary>
    internal MenuItem KeyListMenuItem { get; private set; } = null!;

    /// <summary>機能を探す（ヘルプ、Issue #191）</summary>
    internal MenuItem FeatureSearchMenuItem { get; private set; } = null!;

    /// <summary>意見・要望を送る</summary>
    internal MenuItem FeedbackMenuItem { get; private set; } = null!;

    /// <summary>ファイルメニュー</summary>
    internal MenuItem FileMenu { get; private set; } = null!;

    /// <summary>バージョン情報</summary>
    internal MenuItem AboutMenuItem { get; private set; } = null!;

    /// <summary>Mac の画面上部のメニューバー（ウィンドウのメニュー。Mac 以外は null）</summary>
    internal NativeMenu? MacWindowMenu { get; private set; }

    /// <summary>Mac のアプリ名のメニュー（Mac 以外は null）</summary>
    internal NativeMenu? MacAppMenu { get; private set; }

    /// <summary>今の配置</summary>
    internal IRootDock Layout => _root;

    /// <summary>開いている「スマホから取り込み」画面</summary>
    internal PhoneImportWindow? PhoneImportWindow { get; private set; }

    /// <summary>全画面表示中か</summary>
    internal bool IsInFullScreen => _isFullScreen;

    /// <summary>
    /// 更新して最初の起動なら、前に見た版から今の版までの変更点を見せ、閉じたらその版で追加・変更された場所を新機能ツアーで案内する
    /// （失敗してもログに残すだけ）。
    /// </summary>
    public async Task ShowWhatsNewAsync()
    {
        try
        {
            IReadOnlyList<ChangelogEntry> entries = _shell.TakeWhatsNew();
            if (entries.Count > 0)
            {
                await new ChangelogWindow("新しいバージョンの変更点", entries).ShowDialog<bool>(this);
            }

            IReadOnlyList<TourStep> tour = _shell.TakeWhatsNewTour();
            if (tour.Count > 0)
            {
                await RunTourAsync(tour);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("変更点の表示に失敗しました", ex);
        }
    }

    /// <summary>初めての起動なら機能ツアーのあとに「ようこそ」画面を出す（出したことを記録し、次からは出さない）。</summary>
    public async Task ShowWelcomeOnStartupAsync()
    {
        if (!_shell.NeedsWelcome)
        {
            return;
        }

        // 初めての起動：機能ツアーで一通り案内してから、何から始めるかを選んでもらう
        _shell.MarkWelcomeShown();
        await RunTourAsync();
        await new WelcomeWindow(_shell).ShowDialog<bool>(this);
    }

    /// <summary>機能ツアーのコーチマーク</summary>
    internal CoachMarkOverlay TourOverlay { get; }

    /// <summary>機能ツアーの途中か</summary>
    internal TourSession? Tour { get; private set; }

    /// <summary>
    /// 機能ツアーを始め、終わる（最後まで進む・スキップ）まで待つ。場所ごとにモードを切り替え、画面が描かれてから部品を探して囲む。
    /// すでにツアー中なら、そのツアーが終わるのを待つだけ。
    /// </summary>
    /// <param name="steps">案内する場所（null は機能ツアー全体の <see cref="FeatureTour.Steps"/>。新機能ツアーでは WhatsNewTour.BuildSteps の結果）</param>
    public Task RunTourAsync(IReadOnlyList<TourStep>? steps = null)
    {
        if (_tourDone is not null)
        {
            return _tourDone.Task;
        }

        var session = new TourSession(steps ?? FeatureTour.Steps);
        var done = new TaskCompletionSource();
        _tourDone = done;
        Tour = session;

        void ShowCurrent()
        {
            _shell.ApplyTourStep(session.Current);

            // 切り替えたモードの画面が並べ終わってから部品を探す（初めて開くモードは画面を作るところからなので、配置より後の優先度で）
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (ReferenceEquals(Tour, session))
                    {
                        TourOverlay.Show(session, () => LocateTourTarget(session.Current.TargetId));
                    }
                },
                DispatcherPriority.Background);
        }

        void OnNext(object? sender, EventArgs e)
        {
            if (session.MoveNext())
            {
                ShowCurrent();
            }
            else
            {
                Finish();
            }
        }

        void OnBack(object? sender, EventArgs e)
        {
            if (session.MoveBack())
            {
                ShowCurrent();
            }
        }

        void OnSkip(object? sender, EventArgs e)
        {
            session.Skip();
            Finish();
        }

        void Finish()
        {
            TourOverlay.NextRequested -= OnNext;
            TourOverlay.BackRequested -= OnBack;
            TourOverlay.SkipRequested -= OnSkip;
            TourOverlay.Hide();
            Tour = null;
            _tourDone = null;
            done.TrySetResult();
        }

        TourOverlay.NextRequested += OnNext;
        TourOverlay.BackRequested += OnBack;
        TourOverlay.SkipRequested += OnSkip;
        ShowCurrent();
        return done.Task;
    }

    /// <summary>目印の付いた部品を、コーチマークの面の上の四角で返す（見えていなければ null）。</summary>
    internal TourRect? LocateTourTarget(string? targetId)
    {
        if (targetId is null || CoachMark.Find(this, targetId) is not { } target)
        {
            return null;
        }

        // 探すのはこのウィンドウの中だけなので、重ねた面（同じウィンドウ）への座標の変換は必ずできる
        Point topLeft = target.TranslatePoint(default, TourOverlay).GetValueOrDefault();

        return new TourRect(topLeft.X, topLeft.Y, target.Bounds.Width, target.Bounds.Height);
    }

    /// <summary>まだ聞いていなければ、不具合の情報を作成者へ送るかを聞く（初回だけ）。</summary>
    public async Task AskCrashReportConsentAsync()
    {
        if (!_shell.NeedsCrashReportConsent)
        {
            return;
        }

        bool answer = await MessageWindow.ShowAsync(this, "不具合の情報の送信", CrashConsentMessage, MessageKind.Question);
        _shell.SetCrashReportConsent(answer);
    }

    /// <inheritdoc />
    protected override async void OnClosing(global::Avalonia.Controls.WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        CloseRequestAction action = _closeGuard.OnCloseRequested();
        if (action == CloseRequestAction.Allow)
        {
            return;
        }

        // 未保存のデータがあるモードに確認してから閉じる（確認中に重ねて押された場合は止めるだけ）
        e.Cancel = true;
        if (action == CloseRequestAction.CancelOnly)
        {
            return;
        }

        bool canClose;
        try
        {
            canClose = await _shell.CanCloseAsync(_services.Dialogs);
        }
        catch (Exception ex)
        {
            // 確認中の状態のままだと二度と閉じられなくなるため、未確認に戻してからログに残す
            _closeGuard.CompleteCheck(false);
            _services.Logger.Error("閉じる前の確認に失敗しました", ex);
            return;
        }

        if (!_closeGuard.CompleteCheck(canClose))
        {
            return;
        }

        _statusTimer.Stop();
        _midiLampTimer.Stop();

        // 全画面のままだと位置が「画面いっぱい」で保存されるため、先に元の状態へ戻す
        _shell.ExitFullScreen();
        SaveDockLayout();
        _shell.Shutdown(CapturePlacement());

        // Closing の処理が終わってから閉じ直す。その間に閉じていれば呼ばない
        Dispatcher.UIThread.Post(() =>
        {
            if (_closeGuard.ShouldInvokeClose)
            {
                Close();
            }
        });
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _closeGuard.MarkClosed();
        _statusTimer.Stop();
        _midiLampTimer.Stop();
        if (ReferenceEquals(s_current, this))
        {
            s_current = null;
        }

        base.OnClosed(e);
    }

    // ---- 配置（ドッキング） ----

    private void BuildDockItems(IReadOnlyList<IModeViewFactory> factories)
    {
        // シェルと同じ並び（Order 順）にする
        foreach (IModeModule module in _shell.Modes)
        {
            IModeViewFactory factory = factories.First(f => ReferenceEquals(f.Module, module));
            Control view;
            try
            {
                view = factory.CreateView();
            }
            catch (Exception ex)
            {
                _services.Logger.Error($"モード「{module.DisplayName}」の画面を作成できませんでした", ex);
                view = new PlaceholderView(new PlaceholderViewModel(module.DisplayName, "画面の読み込みに失敗しました（ログを確認してください）"));
            }

            view.DataContext ??= module.ViewModel;
            _dockItems[module.Id] = new DockItem(module, view);
        }
    }

    private DockLayoutState? LoadDockLayout()
    {
        try
        {
            return DockLayoutState.FromJson(_settings.Load<DockLayoutSettings>(DockLayoutState.SettingsId).Layout);
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("画面の配置を読めませんでした", ex);
            return null;
        }
    }

    // 終了時に配置を保存する（シェルの終了処理がまとめて書き込む）。保存できなくても終了は続ける
    private void SaveDockLayout()
    {
        try
        {
            _settings.Save(DockLayoutState.SettingsId, new DockLayoutSettings { Layout = DockLayoutBuilder.Capture(_root).ToJson() });
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("画面の配置を保存できませんでした", ex);
        }
    }

    /// <summary>「配置を元に戻す」。全画面なら先に終えてから初期配置にする。</summary>
    internal void ResetLayout()
    {
        _shell.ExitFullScreen();
        WithDockSync(() =>
        {
            _root = _dockBuilder.CreateDefault(_root);
            DockHost.Layout = _root;
        });
        AfterLayoutChanged();
        _shell.Report("画面の配置を元に戻しました");
    }

    // 配置を作り直したあと：パネルの表示状態をシェルに伝え、今のモード画面を前に出す
    private void AfterLayoutChanged()
    {
        foreach (ModePanel panel in DockLayoutBuilder.AllDockables(_root).OfType<ModePanel>())
        {
            _shell.SetPanelVisible(panel.Module.Id, IsShown(panel));
        }

        ActivateDocument(_shell.CurrentModeId);
    }

    private void SyncPanelVisible(IDockable? dockable)
    {
        if (dockable is ModePanel panel)
        {
            _shell.SetPanelVisible(panel.Module.Id, IsShown(panel));
        }
    }

    // 配置の中にあり、隠していないか（自動で隠している間も表示中とみなす。WPF 版と同じ）
    private bool IsShown(IModeDockable dockable) =>
        !(_root.HiddenDockables?.Contains((IDockable)dockable) ?? false)
        && DockLayoutBuilder.AllDockables(_root).Contains((IDockable)dockable);

    // 画面でモード画面を選んだら、シェルの「今のモード」を合わせる（パネルを選んでも今のモードは変えない）
    private void OnActiveDockableChanged(object? sender, ActiveDockableChangedEventArgs e)
    {
        if (!_syncingDock && e.Dockable is ModeDocument document)
        {
            _shell.SwitchTo(document.Module.Id);
        }
    }

    // シェルの「今のモード」を画面に合わせる（そのモード画面のタブを選んで前に出す）
    private void ActivateDocument(string modeId)
    {
        if (DockLayoutBuilder.Find(_root, modeId) is not ModeDocument document) // パネルと、配置にないモードは選ばない
        {
            return;
        }

        WithDockSync(() => _factory.SetActiveDockable(document));
    }

    /// <summary>パネルを表示して前に出す（隠していれば戻す）。</summary>
    internal void ShowPanel(string modeId)
    {
        if (DockLayoutBuilder.Find(_root, modeId) is not ModePanel panel)
        {
            return;
        }

        if (!IsShown(panel))
        {
            _factory.RestoreDockable(panel);
        }

        _factory.SetActiveDockable(panel);
        SyncPanelVisible(panel);
    }

    /// <summary>パネルの表示・非表示を切り替える（表示メニュー）。</summary>
    internal void TogglePanel(string modeId)
    {
        if (DockLayoutBuilder.Find(_root, modeId) is ModePanel panel && IsShown(panel))
        {
            _factory.HideDockable(panel);
            SyncPanelVisible(panel);
        }
        else
        {
            ShowPanel(modeId);
        }
    }

    private void WithDockSync(Action action)
    {
        bool previous = _syncingDock;
        _syncingDock = true;
        try
        {
            action();
        }
        finally
        {
            _syncingDock = previous;
        }
    }

    // ---- メニュー ----

    private Menu BuildMenu()
    {
        var menu = new Menu();

        // 新規・開く・保存・名前を付けて保存・書き出しは表示中のモードへ渡す（対応していないモードでは押せない）。
        // 見出し（モードごとの名前）と最近使ったファイルは、開いたときに作り直す
        var file = new MenuItem { Header = "ファイル(_F)" };
        CoachMark.SetId(file, TourTargets.FileMenu);
        FileMenu = file;
        FileMenuItems = new Dictionary<FileCommand, MenuItem>
        {
            [FileCommand.New] = new MenuItem { Command = _shell.FileNewCommand },
            [FileCommand.Open] = new MenuItem { Command = _shell.FileOpenCommand },
            [FileCommand.Save] = new MenuItem { Command = _shell.FileSaveCommand },
            [FileCommand.SaveAs] = new MenuItem { Command = _shell.FileSaveAsCommand },
            [FileCommand.Export] = new MenuItem { Command = _shell.FileExportCommand },
        };
        RecentFilesMenu = new MenuItem { Header = "最近使ったファイル(_R)" };
        file.Items.Add(FileMenuItems[FileCommand.New]);
        file.Items.Add(FileMenuItems[FileCommand.Open]);
        file.Items.Add(RecentFilesMenu);
        file.Items.Add(new Separator());
        file.Items.Add(FileMenuItems[FileCommand.Save]);
        file.Items.Add(FileMenuItems[FileCommand.SaveAs]);
        file.Items.Add(FileMenuItems[FileCommand.Export]);
        file.Items.Add(new Separator());
        file.SubmenuOpened += (_, e) =>
        {
            // 「最近使ったファイル」を開いたときもここへ届く（イベントが親へ伝わる）ので、ファイルメニュー自身のときだけ作り直す
            if (ReferenceEquals(e.Source, file))
            {
                RefreshFileMenu();
            }
        };
        RefreshFileMenu();
        file.Items.Add(new MenuItem
        {
            Header = "終了(_X)",
            Command = _shell.ExitCommand,
            InputGesture = MenuGesture.From(_os == OsKind.MacOS ? new KeyChord("Q", Ctrl: true) : new KeyChord("F4", Alt: true), _os),
        });
        menu.Items.Add(file);

        // 元に戻す・やり直しは表示中のモードの履歴に対して行う（対応していないモードでは押せない）
        EditMenu = new MenuItem { Header = "編集(_E)" };
        UndoMenuItem = new MenuItem { Command = _shell.UndoCommand };
        RedoMenuItem = new MenuItem { Command = _shell.RedoCommand };
        HistoryMenu = new MenuItem { Header = "操作の履歴(_H)", Tag = SubmenuTag.Instance };
        EditMenu.Items.Add(UndoMenuItem);
        EditMenu.Items.Add(RedoMenuItem);
        EditMenu.Items.Add(new Separator());
        EditMenu.Items.Add(HistoryMenu);
        EditMenu.SubmenuOpened += (_, e) =>
        {
            // 「操作の履歴」を開いたときもここへ届く（イベントが親へ伝わる）ので、編集メニュー自身のときだけ作り直す
            if (ReferenceEquals(e.Source, EditMenu))
            {
                RebuildHistoryMenu();
            }
        };
        RebuildHistoryMenu();
        menu.Items.Add(EditMenu);

        ViewMenu = new MenuItem { Header = "表示(_V)" };
        BuildViewMenu();
        ViewMenu.SubmenuOpened += (_, _) => UpdateViewMenuChecks();
        menu.Items.Add(ViewMenu);

        var tools = new MenuItem { Header = "ツール(_T)" };
        CoachMark.SetId(tools, TourTargets.ToolsMenu);
        SettingsMenuItem = new MenuItem { Header = "設定(_S)…", Command = _shell.OpenSettingsCommand };
        KeyAssignMenuItem = new MenuItem { Header = "キー割り当て(_K)…", Command = _shell.OpenKeyAssignCommand };
        var phone = new MenuItem { Header = "スマホから取り込み(_P)…" };
        ToolTip.SetTip(phone, "iPhone などで録音したファイルを、同じ Wi-Fi から受け取ります");
        phone.Click += (_, _) => OpenPhoneImport();
        tools.Items.Add(SettingsMenuItem);
        tools.Items.Add(KeyAssignMenuItem);
        tools.Items.Add(new Separator());
        tools.Items.Add(phone);
        menu.Items.Add(tools);

        var help = new MenuItem { Header = "ヘルプ(_H)" };
        CoachMark.SetId(help, TourTargets.Help);
        var guide = new MenuItem { Header = "使い方(_G)…", Command = _shell.ShowUserGuideCommand };
        ToolTip.SetTip(guide, "モードごとの操作の説明を読みます（今のモードのページから開きます）");
        help.Items.Add(guide);
        ManualMenuItem = new MenuItem { Header = "説明書（PDF）(_M)…", Command = _shell.OpenManualCommand };
        ToolTip.SetTip(ManualMenuItem, "画面の写真付きの説明書（PDF）を開きます（インストール・各モードの使い方・困ったとき）");
        help.Items.Add(ManualMenuItem);
        KeyListMenuItem = new MenuItem { Header = "キーの一覧(_K)…", Command = _shell.ShowKeyListCommand };
        ToolTip.SetTip(KeyListMenuItem, "今のモードとアプリ全体で使えるキー・MIDI コマンドを一覧で読みます");
        help.Items.Add(KeyListMenuItem);
        FeatureSearchMenuItem = new MenuItem { Header = "機能を探す(_S)…", Command = _shell.ShowFeatureSearchCommand };
        ToolTip.SetTip(FeatureSearchMenuItem, "名前の一部を入れて機能を探し、実行するか、ある場所を示します");
        help.Items.Add(FeatureSearchMenuItem);
        var welcome = new MenuItem { Header = "ようこそ画面(_W)…", Command = _shell.ShowWelcomeCommand };
        ToolTip.SetTip(welcome, "初回起動のときの案内を開きます（やりたいことからモードを開く・サンプル曲を開く）");
        help.Items.Add(welcome);
        var tour = new MenuItem { Header = "機能ツアー(_T)", Command = _shell.ShowTourCommand };
        ToolTip.SetTip(tour, "画面を切り替えながら、どこで何ができるかを順に案内します");
        help.Items.Add(tour);
        WhatsNewTourMenuItem = new MenuItem { Header = "この版の新機能ツアー(_V)", Command = _shell.ShowWhatsNewTourCommand };
        ToolTip.SetTip(WhatsNewTourMenuItem, "この版で追加・変更された場所だけを順に囲んで案内します");
        help.Items.Add(WhatsNewTourMenuItem);
        help.Items.Add(new Separator());
        help.Items.Add(new MenuItem { Header = "更新履歴(_H)…", Command = _shell.ShowChangelogCommand });
        help.Items.Add(new MenuItem { Header = "更新を確認(_U)", Command = _shell.CheckUpdateCommand });

        // 意見・要望を送る（Sentry のユーザーフィードバック）。送り先がないときは隠す
        FeedbackMenuItem = new MenuItem { Header = "意見・要望を送る(_F)…", IsVisible = _services.Feedback is not null };
        ToolTip.SetTip(FeedbackMenuItem, "不具合の報告や要望を作成者へ送ります（匿名で送れます）");
        FeedbackMenuItem.Click += (_, _) => _ = OpenFeedbackAsync();
        help.Items.Add(FeedbackMenuItem);
        help.Items.Add(new Separator());
        var statusHistory = new MenuItem { Header = "お知らせの履歴(_I)…", Command = _shell.ShowStatusHistoryCommand };
        ToolTip.SetTip(statusHistory, "ステータスバーに出たお知らせ（直近50件）を時刻つきで読み返します");
        help.Items.Add(statusHistory);
        var notices = new MenuItem { Header = "利用上の注意(_N)…" };
        ToolTip.SetTip(notices, "URLから取り込み（YouTube）とパート分離の注意書きを読みます");
        notices.Click += (_, _) => _ = new UsageNoticesWindow(PlayerUsageNotices.All).ShowDialog<bool>(this);
        help.Items.Add(notices);
        AboutMenuItem = new MenuItem { Header = "バージョン情報(_A)…", Command = _shell.OpenAboutCommand };
        help.Items.Add(AboutMenuItem);
        menu.Items.Add(help);
        return menu;
    }

    /// <summary>ファイルメニューの新規・開く・保存・名前を付けて保存・書き出し</summary>
    internal IReadOnlyDictionary<FileCommand, MenuItem> FileMenuItems { get; private set; } = null!;

    /// <summary>ファイルメニューの「最近使ったファイル」</summary>
    internal MenuItem RecentFilesMenu { get; private set; } = null!;

    /// <summary>ファイルメニューの見出しと押せるかを表示中のモードに合わせ、最近使ったファイルを作り直す。</summary>
    internal void RefreshFileMenu()
    {
        foreach ((FileCommand command, MenuItem item) in FileMenuItems)
        {
            item.Header = _shell.FileCommandText(command);
        }

        _shell.RefreshFileCommands();

        RecentFilesMenu.Items.Clear();
        IReadOnlyList<RecentFile> files = _shell.RecentFiles;
        for (int i = 0; i < files.Count; i++)
        {
            RecentFile recent = files[i];
            var item = new MenuItem { Header = _shell.RecentFileHeader(i) };
            ToolTip.SetTip(item, recent.Path);
            item.Click += (_, _) => _shell.OpenRecentFile(recent);
            RecentFilesMenu.Items.Add(item);
        }

        if (files.Count > 0)
        {
            RecentFilesMenu.Items.Add(new Separator());
        }

        RecentFilesMenu.Items.Add(new MenuItem { Header = "一覧を消去(_C)", Command = _shell.ClearRecentFilesCommand });
        RecentFilesMenu.IsEnabled = files.Count > 0;
    }

    private void BuildViewMenu()
    {
        foreach (IModeModule module in _shell.Modes)
        {
            string id = module.Id;
            var item = new MenuItem { Header = module.DisplayName, Tag = $"App.Mode.{id}" };
            if (_shell.IsPanel(id))
            {
                // パネルはチェックで表示・非表示を切り替える
                item.ToggleType = MenuItemToggleType.CheckBox;
                item.Click += (_, _) => TogglePanel(id);
            }
            else
            {
                item.Command = _shell.SwitchModeCommand;
                item.CommandParameter = id;
            }

            ViewMenu.Items.Add(item);
        }

        ViewMenu.Items.Add(new Separator());
        var reset = new MenuItem { Header = "配置を元に戻す(_R)", Command = _shell.ResetLayoutCommand };
        ToolTip.SetTip(reset, "モード画面とパネルの並び・大きさ・切り離しを最初の状態に戻します");
        ViewMenu.Items.Add(reset);
    }

    /// <summary>表示メニューのパネルのチェックを今の表示状態に合わせる。</summary>
    internal void UpdateViewMenuChecks()
    {
        foreach (MenuItem item in ViewMenu.Items.OfType<MenuItem>().Where(m => m.ToggleType == MenuItemToggleType.CheckBox))
        {
            string id = ((string)item.Tag!)["App.Mode.".Length..];
            item.IsChecked = _shell.IsPanelVisible(id);
        }
    }

    /// <summary>メニューに出すキーを、今のキー割り当てに合わせる。</summary>
    internal void UpdateMenuGestures()
    {
        foreach (MenuItem item in ViewMenu.Items.OfType<MenuItem>().Where(m => m.Tag is string))
        {
            item.InputGesture = GestureOf((string)item.Tag!);
        }

        SettingsMenuItem.InputGesture = GestureOf("App.Settings");
        KeyAssignMenuItem.InputGesture = GestureOf("App.KeyAssign");
        KeyListMenuItem.InputGesture = GestureOf("App.KeyList");
        FeatureSearchMenuItem.InputGesture = GestureOf("App.FindFeature");
        UndoMenuItem.InputGesture = GestureOf("Edit.Undo");
        RedoMenuItem.InputGesture = GestureOf("Edit.Redo");
        foreach ((FileCommand command, MenuItem item) in FileMenuItems)
        {
            item.InputGesture = GestureOf($"File.{command}");
        }
        if (_os == OsKind.MacOS)
        {
            BuildMacMenus();
        }
    }

    /// <summary>
    /// Mac の画面上部のメニューバーを作り直す（キー割り当てが変わったときも作り直してキーを合わせる）。
    /// アプリ名のメニューに「について・設定・キー割り当て・隠す・終了」、その右にファイル（ウィンドウを閉じる）と
    /// ウィンドウ内のメニューの写し（編集・表示・ツール・ヘルプ。アプリ名のメニューへ移した項目は除く）を並べる。
    /// </summary>
    private void BuildMacMenus()
    {
        var moved = new HashSet<MenuItem> { FileMenu, SettingsMenuItem, KeyAssignMenuItem, AboutMenuItem };
        NativeMenu window = MacMenuBar.Mirror(MainMenu.Items, moved);
        // ファイルメニューは新規・開く・保存などを写し、ウィンドウを閉じるを足す（終了はアプリ名のメニューにある）
        var exit = FileMenu.Items.OfType<MenuItem>().Where(m => ReferenceEquals(m.Command, _shell.ExitCommand)).ToHashSet();
        window.Items.Insert(0, MacMenuBar.BuildFileMenu(Close, FileMenu, exit));
        MacWindowMenu = window;
        NativeMenu.SetMenu(this, window);

        MacAppMenu = MacMenuBar.BuildAppMenu(
            _shell.OpenAboutCommand,
            _shell.OpenSettingsCommand,
            SettingsMenuItem.InputGesture,
            _shell.OpenKeyAssignCommand,
            () => MacMenuBar.HideApp(MacMenuBar.EnterBackgroundOf(Application.Current!.TryGetFeature<IActivatableLifetime>())),
            _shell.ExitCommand);
        NativeMenu.SetMenu(Application.Current!, MacAppMenu);
    }

    // 操作に割り当てた先頭のキー（メニューに出す）
    private KeyGesture? GestureOf(string commandId) => MenuGesture.From(_shell.Shortcuts.KeysOf(commandId).FirstOrDefault(), _os);

    /// <summary>
    /// 「操作の履歴」を作り直す。新しい順に最大 <see cref="HistoryMenuMax"/> 件並べ、
    /// 選ぶとその操作まで（その操作を含めて）元に戻す。
    /// </summary>
    internal void RebuildHistoryMenu()
    {
        HistoryMenu.Items.Clear();
        IReadOnlyList<string> names = _shell.CurrentHistory?.UndoNames ?? Array.Empty<string>();
        for (int i = 0; i < names.Count && i < HistoryMenuMax; i++)
        {
            int steps = i + 1;
            var item = new MenuItem { Header = $"{steps}. {names[i]}" };
            item.Click += (_, _) => _shell.UndoSteps(steps);
            HistoryMenu.Items.Add(item);
        }

        HistoryMenu.IsEnabled = HistoryMenu.Items.Count > 0;
    }

    // ---- ステータスバー ----

    private Border BuildStatusBar()
    {
        UpdateStatusText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
        ReleaseNotesButton = new Button { Content = "更新内容", Command = _shell.ShowReleaseNotesCommand, Classes = { "small" } };
        ApplyUpdateButton = new Button { Content = "再起動して更新", Command = _shell.ApplyUpdateCommand, FontWeight = FontWeight.Bold, Classes = { "small" } };
        var update = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal, Spacing = 4 };
        update.Children.Add(UpdateStatusText);
        update.Children.Add(ReleaseNotesButton);
        update.Children.Add(ApplyUpdateButton);

        // 押すと出力デバイスの一覧を出し、その場で切り替える
        OutputDeviceButton = new Button
        {
            Margin = new Thickness(8, 0),
            Padding = new Thickness(6, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(OutputDeviceButton, "クリックして出力デバイス（スピーカー）を選ぶ");
        OutputDeviceButton.Click += (_, _) => OpenOutputDeviceMenu();

        // MIDI 機器（詳細設計書 2.27）。信号が来ると丸が光る。押すと機器の一覧を出し、その場で切り替える
        MidiLamp = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, Fill = MidiLampOff };
        MidiDeviceText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var midiContent = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal };
        midiContent.Children.Add(MidiLamp);
        midiContent.Children.Add(MidiDeviceText);
        MidiDeviceButton = new Button
        {
            Content = midiContent,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(6, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        MidiDeviceButton.Click += (_, _) => OpenMidiDeviceMenu();

        // 音を出しているモード（詳細設計書 2.21）。名前を押すとそのモードへ移り、■ ですべての音を止める
        SoundingModeButton = new Button
        {
            Command = _shell.ShowSoundingModeCommand,
            Margin = new Thickness(8, 0, 2, 0),
            Padding = new Thickness(6, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(SoundingModeButton, "クリックして音を出しているモードへ移る");
        StopAllSoundButton = new Button
        {
            Content = "■",
            Command = _shell.StopAllSoundCommand,
            Padding = new Thickness(6, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        SoundingPanel = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal };
        SoundingPanel.Children.Add(SoundingModeButton);
        SoundingPanel.Children.Add(StopAllSoundButton);

        // 音声処理の負荷と、音切れが起きたときの設定への案内（Issue #189）
        AudioLoadText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
        ToolTip.SetTip(AudioLoadText, "音声処理の負荷（100% に近いと音が途切れます）");
        BufferAdviceButton = new Button { Content = "バッファを大きく…", Classes = { "small" }, IsVisible = false };
        ToolTip.SetTip(BufferAdviceButton, "音が途切れました。設定を開いてバッファを大きくしてください");
        BufferAdviceButton.Click += (_, _) => _shell.OpenBufferSettings();
        var load = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal, Spacing = 4 };
        load.Children.Add(BufferAdviceButton);
        load.Children.Add(AudioLoadText);

        // 時間のかかる処理の進み具合（詳細設計書 2.32、Issue #181）。どのモードにいても見られ、Dock のアイコンにも出す
        TaskProgressBar = new ProgressBar { Width = 80, Height = 8, MinHeight = 8, Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center };
        TaskProgressText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        TaskProgressPanel = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 0), IsVisible = false };
        TaskProgressPanel.Children.Add(TaskProgressBar);
        TaskProgressPanel.Children.Add(TaskProgressText);
        ToolTip.SetTip(TaskProgressPanel, "時間のかかる処理の進み具合（処理中もほかのモードは使えます）");

        // お知らせ（詳細設計書 2.26）。情報は5秒で消え、注意・失敗は色と記号を変えて × で閉じるまで残す。
        // 文を押すとお知らせの履歴を開く。履歴をまだ開いていない注意・失敗の件数を「⚠ 2」で出す
        StatusIconText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
        StatusText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var message = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal };
        message.Children.Add(StatusIconText);
        message.Children.Add(StatusText);
        StatusMessageButton = new Button
        {
            Content = message,
            Command = _shell.ShowStatusHistoryCommand,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(StatusMessageButton, "クリックしてお知らせの履歴を開く");
        UnreadAlertButton = new Button
        {
            Command = _shell.ShowStatusHistoryCommand,
            Foreground = ThemeBrushes.Warning,
            Margin = new Thickness(0, 0, 6, 0),
            Padding = new Thickness(4, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        global::Avalonia.Automation.AutomationProperties.SetName(UnreadAlertButton, "まだ見ていない注意と失敗のお知らせ。押すと履歴を開く");
        ToolTip.SetTip(UnreadAlertButton, "まだ見ていない注意・失敗のお知らせがあります。クリックしてお知らせの履歴を開く");
        DismissStatusButton = new Button
        {
            Content = "×",
            Command = _shell.DismissStatusCommand,
            Margin = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(4, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        global::Avalonia.Automation.AutomationProperties.SetName(DismissStatusButton, "お知らせを閉じる");
        ToolTip.SetTip(DismissStatusButton, "お知らせを閉じる");
        StatusActionButton = new Button { Command = _shell.RunStatusActionCommand, Margin = new Thickness(6, 0, 0, 0), Classes = { "small" } };
        var notice = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(UnreadAlertButton, global::Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(DismissStatusButton, global::Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(StatusActionButton, global::Avalonia.Controls.Dock.Right);
        notice.Children.Add(UnreadAlertButton);
        notice.Children.Add(DismissStatusButton);
        notice.Children.Add(StatusActionButton);
        notice.Children.Add(StatusMessageButton);

        var panel = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(update, global::Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(OutputDeviceButton, global::Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(load, global::Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(MidiDeviceButton, global::Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(SoundingPanel, global::Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(TaskProgressPanel, global::Avalonia.Controls.Dock.Right);
        panel.Children.Add(update);
        panel.Children.Add(OutputDeviceButton);
        panel.Children.Add(MidiDeviceButton);
        panel.Children.Add(load);
        panel.Children.Add(SoundingPanel);
        panel.Children.Add(TaskProgressPanel);
        panel.Children.Add(notice);
        return new Border
        {
            Child = panel,
            Padding = new Thickness(4, 2),
            Background = ThemeBrushes.Surface,
            BorderBrush = ThemeBrushes.Border,
            BorderThickness = new Thickness(0, 1, 0, 0),
        };
    }

    /// <summary>1 秒ごと：表示時間を過ぎたメッセージを消し、音声処理の負荷と音切れを入れる（Issue #189）。</summary>
    internal void OnStatusTick()
    {
        _shell.ClearExpiredStatus();
        if (_services.AudioOutput.Load is { } meter)
        {
            AudioLoadReading reading = meter.Take();
            _shell.UpdateAudioLoad(reading.Load, reading.Dropouts);
        }
    }

    // シェルの状態を画面に写す（WPF 版のバインディングに当たる）
    private void RefreshStatus()
    {
        Title = _shell.WindowTitle;
        StatusText.Text = _shell.StatusMessage;
        StatusIconText.Text = _shell.StatusIcon;
        StatusIconText.IsVisible = _shell.StatusIcon.Length > 0;
        IBrush? noticeBrush = _shell.StatusKind switch
        {
            StatusKind.Warning => ThemeBrushes.Warning,
            StatusKind.Error => ThemeBrushes.Error,
            _ => null,
        };
        if (noticeBrush is null)
        {
            StatusText.ClearValue(TextBlock.ForegroundProperty);
            StatusIconText.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            StatusText.Foreground = noticeBrush;
            StatusIconText.Foreground = noticeBrush;
        }

        global::Avalonia.Automation.AutomationProperties.SetName(StatusMessageButton, _shell.StatusAccessibleText);
        DismissStatusButton.IsVisible = _shell.IsStatusSticky;
        StatusActionButton.Content = _shell.StatusActionLabel;
        StatusActionButton.IsVisible = _shell.HasStatusAction;
        UnreadAlertButton.Content = _shell.UnreadAlertText;
        UnreadAlertButton.IsVisible = _shell.HasUnreadAlerts;
        UpdateStatusText.Text = _shell.UpdateStatus;
        ReleaseNotesButton.IsVisible = _shell.HasReleaseNotes;
        ApplyUpdateButton.IsVisible = _shell.CanApplyUpdate;
        OutputDeviceButton.Content = $"出力: {_shell.OutputDeviceName} ▾";
        AudioLoadText.Text = _shell.AudioLoadText;
        AudioLoadText.Foreground = _shell.IsAudioLoadHigh ? ThemeBrushes.Warning : ThemeBrushes.TextDim;
        BufferAdviceButton.IsVisible = _shell.ShowBufferAdvice;
        TaskProgressPanel.IsVisible = _shell.HasTaskProgress;
        TaskProgressText.Text = _shell.TaskProgressText;
        TaskProgressBar.IsIndeterminate = _shell.IsTaskProgressIndeterminate;
        TaskProgressBar.Value = _shell.TaskProgressPercent;
        AutomationProperties.SetName(TaskProgressBar, _shell.TaskProgressText);
        MidiDeviceText.Text = $"{_shell.MidiStatusText} ▾";
        ToolTip.SetTip(MidiDeviceButton, _shell.MidiToolTip);
        AutomationProperties.SetName(MidiDeviceButton, _shell.MidiStatusText);
        SoundingModeButton.Content = _shell.SoundingText;
        SoundingPanel.IsVisible = _shell.HasSoundingMode;
        ToolTip.SetTip(StopAllSoundButton, KeyMapping.GestureText(_shell.StopAllSoundToolTip, _os));
        UndoMenuItem.Header = _shell.UndoText;
        RedoMenuItem.Header = _shell.RedoText;
    }

    /// <summary>MIDI 機器の一覧を出す（抜き差しした機器も出るように、開くたびに一覧を取り直す）。</summary>
    internal void OpenMidiDeviceMenu()
    {
        var menu = new ContextMenu { Placement = PlacementMode.Top };
        foreach (MidiDeviceMenuItem item in Core.ViewModels.MidiDeviceMenu.Build(ReadMidiDevices(), _shell.AppSettings.MidiInputDevice))
        {
            var menuItem = new MenuItem
            {
                Header = item.Text,
                ToggleType = item.IsEnabled ? MenuItemToggleType.CheckBox : MenuItemToggleType.None,
                IsChecked = item.IsSelected,
                IsEnabled = item.IsEnabled,
            };
            string? name = item.Name;
            menuItem.Click += (_, _) => ChangeMidiDevice(name);
            menu.Items.Add(menuItem);
        }

        MidiDeviceMenu = menu;
        menu.Open(MidiDeviceButton);
    }

    // MIDI 機器の一覧を取り直す（取れなくても「すべての機器」は選べるよう、空にしてログに残す）
    private IReadOnlyList<string> ReadMidiDevices()
    {
        try
        {
            return _services.MidiInput.GetDevices();
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("MIDI 機器の一覧を取得できませんでした", ex);
            return Array.Empty<string>();
        }
    }

    /// <summary>使う MIDI 機器を切り替える。同じ項目を選んだ場合も開き直す（開けなかった機器をもう一度試すため）。保存は変わったときだけ。</summary>
    internal void ChangeMidiDevice(string? deviceName)
    {
        _shell.ChangeMidiInputDevice(deviceName);
        _services.MidiInput.Open(deviceName);
    }

    /// <summary>MIDI の丸を光らせ、しばらく信号が来なければ消す。</summary>
    internal void LightMidiLamp()
    {
        MidiLamp.Fill = MidiLampOn;
        _midiLampTimer.Stop();
        _midiLampTimer.Start();
    }

    /// <summary>MIDI の丸を消す。</summary>
    internal void TurnOffMidiLamp()
    {
        _midiLampTimer.Stop();
        MidiLamp.Fill = MidiLampOff;
    }

    /// <summary>出力デバイスの一覧を出す（抜き差ししたデバイスも出るように、開くたびに一覧を取り直す）。</summary>
    internal void OpenOutputDeviceMenu()
    {
        var menu = new ContextMenu { Placement = PlacementMode.Top };
        foreach (OutputDeviceMenuItem item in Core.ViewModels.OutputDeviceMenu.Build(ReadOutputDevices("出力デバイスの一覧を取得できませんでした"), _shell.AppSettings.OutputDeviceId))
        {
            var menuItem = new MenuItem { Header = item.Name, ToggleType = MenuItemToggleType.CheckBox, IsChecked = item.IsSelected };
            string? id = item.Id;
            menuItem.Click += (_, _) => _ = ChangeOutputDeviceAsync(id);
            menu.Items.Add(menuItem);
        }

        OutputDeviceMenu = menu;
        menu.Open(OutputDeviceButton);
    }

    /// <summary>
    /// 出力デバイスを切り替える。同じ項目を選んだ場合も開き直す（抜いたデバイスを挿し直したときに既定のデバイスから戻すため）。
    /// </summary>
    internal async Task ChangeOutputDeviceAsync(string? deviceId)
    {
        _shell.ChangeOutputDevice(deviceId);
        try
        {
            _services.AudioOutput.Start(deviceId, _shell.AppSettings.BufferMs, _shell.AppSettings.OutputMode, _shell.AppSettings.AsioDriverName);
            ReportOutputModeFallback(_shell.AppSettings.OutputMode);
        }
        catch (Exception ex)
        {
            _services.Logger.Error("出力デバイスを開き直せませんでした", ex);
            await MessageWindow.ShowAsync(this, "出力デバイス", FailureExplainer.Compose("出力デバイスを開けませんでした。", ex), MessageKind.Warning, FailureExplainer.TechnicalDetail(ex));
        }
    }

    /// <summary>ASIO ドライバーの設定画面（メーカーのもの）を開く。</summary>
    private void ShowAsioControlPanel(string driverName)
    {
        try
        {
            _services.AudioOutput.ShowAsioControlPanel(driverName);
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("ASIO の設定画面を開けませんでした", ex);
            _shell.ReportError("ASIO の設定画面を開けませんでした");
        }
    }

    /// <summary>今の音の遅れ（設定画面に出す）</summary>
    private string DescribeLatency()
    {
        double? input = _services.AudioInput.IsRunning ? _services.AudioInput.Latency.TotalMilliseconds : null;
        return AudioLatencyText.Describe(_services.AudioOutput.Latency.TotalMilliseconds, input, _services.AudioOutput.ActiveMode);
    }

    /// <summary>排他モードで開けなかったらステータスバーで知らせる。</summary>
    private void ReportOutputModeFallback(AudioOutputMode requested)
    {
        if (AudioLatencyText.FallbackMessage(requested, _services.AudioOutput.ActiveMode) is string fallback)
        {
            _shell.Report(fallback);
        }
    }

    private List<DeviceChoice> ReadOutputDevices(string failureMessage)
    {
        try
        {
            return _services.AudioOutput.GetDevices().Select(d => new DeviceChoice(d.Id, d.Name)).ToList();
        }
        catch (Exception ex)
        {
            _services.Logger.Warn(failureMessage, ex);
            return new List<DeviceChoice>();
        }
    }

    // ---- ダイアログ ----

    /// <summary>設定画面を開き、OK なら反映する。</summary>
    internal async Task OpenSettingsAsync()
    {
        List<DeviceChoice> devices = ReadOutputDevices("デバイスの一覧を取得できませんでした");
        IReadOnlyList<string> midi;
        try
        {
            midi = _services.MidiInput.GetDevices();
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("デバイスの一覧を取得できませんでした", ex);
            midi = Array.Empty<string>();
        }

        SettingsWindow? settingsWindow = null;
        var vm = new SettingsViewModel(_shell.AppSettings, devices, midi, _services.AudioOutput.GetAsioDrivers())
        {
            IsOutputModeSupported = _services.AudioOutput.SupportsExclusiveMode,
            AsioControlPanel = ShowAsioControlPanel,
            LatencyText = DescribeLatency(),
            OpenDataStorage = () => _ = OpenDataStorageAsync(settingsWindow ?? (Window)this),
        };
        settingsWindow = new SettingsWindow(vm);
        if (!await settingsWindow.ShowDialog<bool>(this))
        {
            return;
        }

        AppSettings updated = vm.ToSettings();
        _services.AudioOutput.LimiterEnabled = updated.OutputLimiter;
        if (vm.AudioChanged)
        {
            try
            {
                _services.AudioOutput.Start(updated.OutputDeviceId, updated.BufferMs, updated.OutputMode, updated.AsioDriverName);
                if (AudioLatencyText.FallbackMessage(updated.OutputMode, _services.AudioOutput.ActiveMode) is string fallback)
                {
                    await MessageWindow.ShowAsync(this, "設定", fallback, MessageKind.Warning);
                }
            }
            catch (Exception ex)
            {
                _services.Logger.Error("出力デバイスを開き直せませんでした", ex);
                await MessageWindow.ShowAsync(this, "設定", FailureExplainer.Compose("出力デバイスを開けませんでした。", ex), MessageKind.Warning, FailureExplainer.TechnicalDetail(ex));
            }
        }

        if (vm.MidiChanged)
        {
            _services.MidiInput.Open(updated.MidiInputDevice);
        }

        _shell.ApplySettings(updated);
        _services.PhoneImport.Coordinator.OnSettingsChanged();
        if (vm.UiScaleChanged)
        {
            ApplyUiScale(updated.UiScalePercent);
        }

        // 更新の系統（安定版／開発者版）を変えたら、新しい系統で確認し直す（自動更新が OFF なら確認しない）
        if (vm.UpdateChannelChanged)
        {
            _ = _shell.CheckForUpdateAsync(manual: false);
        }
    }

    /// <summary>「データと容量」の画面を開く（設定画面の「データと容量…」。Issue #183）。</summary>
    internal async Task OpenDataStorageAsync(Window owner)
    {
        DataStorageWindow? window = null;
        var vm = new DataStorageViewModel(new DataStorageServices
        {
            Categories = DataCategories.Create(AppPaths.Current),
            Dialogs = new AvaloniaDialogService(() => window ?? owner),
            Dispatcher = new AvaloniaUiDispatcher(Dispatcher.UIThread),
            Pending = new PendingSettingsChange(AppPaths.Current.RoamingData, _services.Logger),
            SettingsFolder = AppPaths.Current.RoamingData,
            AppVersion = _shell.AppVersion,
            ReadCurrentSettings = () =>
            {
                _shell.SaveSettingsNow(); // 各モードの今の設定を書き出してから読む
                return PendingSettingsChange.ReadSettingsFile(AppPaths.Current.RoamingData, _services.Logger);
            },
            Reveal = _services.DesktopShell.Reveal,
            Logger = _services.Logger,
        });
        window = new DataStorageWindow(vm);
        await window.ShowDialog<bool>(owner);
    }

    /// <summary>キー割り当て画面を開き、OK なら反映する。</summary>
    internal async Task OpenKeyAssignAsync()
    {
        var vm = new ShortcutSettingsViewModel(_shell.Shortcuts, _shell.MidiShortcuts, new AvaloniaUiDispatcher(Dispatcher.UIThread));
        if (await new KeyAssignWindow(vm, _os).ShowDialog<bool>(this))
        {
            _shell.ApplyShortcuts(vm.Bindings);
        }
    }

    /// <summary>「スマホから取り込み」画面を開く（開いていれば前に出す）。</summary>
    internal void OpenPhoneImport()
    {
        if (PhoneImportWindow is not null)
        {
            PhoneImportWindow.Activate();
            return;
        }

        var vm = new PhoneImportViewModel(
            _services.PhoneImport.Service,
            _services.PhoneImport.Coordinator,
            new AvaloniaUiDispatcher(Dispatcher.UIThread),
            TimeProvider.System,
            (title, message) => ModalRunner.Run(() => MessageWindow.ShowAsync(this, title, message, MessageKind.Question)),
            text => _ = Clipboard?.SetTextAsync(text));
        PhoneImportWindow = new PhoneImportWindow(vm);
        PhoneImportWindow.Closed += (_, _) => PhoneImportWindow = null;
        PhoneImportWindow.Show(this);
    }

    /// <summary>「意見・要望を送る」画面を開く。開く前のアプリの画面を撮っておき、添えるかは利用者が選ぶ。</summary>
    internal async Task OpenFeedbackAsync()
    {
        if (_services.Feedback is null)
        {
            return;
        }

        var vm = new FeedbackViewModel(
            _services.Feedback,
            _services.FeedbackSession,
            new PrivacyScrubber(Environment.UserName, Environment.MachineName),
            _services.ReadLog,
            CaptureScreenshot());
        await new FeedbackWindow(vm).ShowDialog<bool>(this);
    }

    /// <summary>「ヘルプ → 説明書（PDF）」の項目</summary>
    internal MenuItem ManualMenuItem { get; private set; } = null!;

    /// <summary>「ヘルプ → この版の新機能ツアー」の項目</summary>
    internal MenuItem WhatsNewTourMenuItem { get; private set; } = null!;

    /// <summary>
    /// アプリに同梱した説明書（PDF）を OS の既定のアプリ（Mac はプレビュー）で開く。なければリリースのページを案内する（UserManual）。
    /// </summary>
    internal UserManualOpenResult OpenManual() => UserManual.Open(
        AppContext.BaseDirectory,
        File.Exists,
        path =>
        {
            using Process? _ = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        },
        (title, message) => _ = MessageWindow.ShowAsync(this, title, message, MessageKind.Information));

    /// <summary>このウィンドウの中身を PNG にする（大きさがない・撮れなければ null）。ほかのアプリやデスクトップは写らない。</summary>
    internal byte[]? CaptureScreenshot() => Capture(this, Bounds.Size, RenderScaling, _services.Logger);

    /// <summary>部品の見た目を PNG にする（大きさがない・撮れなければ null）。</summary>
    internal static byte[]? Capture(Visual visual, Size size, double scaling, IAppLogger logger)
    {
        try
        {
            var pixels = new PixelSize((int)Math.Ceiling(size.Width * scaling), (int)Math.Ceiling(size.Height * scaling));
            if (pixels.Width < 1 || pixels.Height < 1)
            {
                return null;
            }

            using var bitmap = new RenderTargetBitmap(pixels, new Vector(96 * scaling, 96 * scaling));
            bitmap.Render(visual);
            using var stream = new MemoryStream();
            bitmap.Save(stream, new PngBitmapEncoderOptions());
            return stream.ToArray();
        }
        catch (Exception ex)
        {
            logger.Warn("意見に添える画面の画像を作れませんでした", ex);
            return null;
        }
    }

    // ---- キー入力 ----

    /// <summary>キー入力をシェルへ渡す。文字入力欄にフォーカスがあるときは渡さない。</summary>
    internal bool RouteKey(KeyEventArgs e, bool isDown)
    {
        bool isRepeat = false;
        KeyInput input = KeyMapping.ToKeyInput(e.Key, e.KeyModifiers, isDown, false, _os);
        if (isDown)
        {
            isRepeat = _keyRepeat.OnDown(e.Key);

            // Tab で部品を選んだかを覚える（文字入力欄から Tab で移ったときも数えるため、先に）
            _focusInput.OnKeyDown(input.Key, input.Ctrl);
        }
        else
        {
            _keyRepeat.OnUp(e.Key);
        }

        // 機能ツアーの間はショートカットを使わず、コーチマークの操作（→・←・Enter・Esc）に回す
        if (Tour is not null || FocusManager.GetFocusedElement() is TextBox)
        {
            return false;
        }

        // つまみにフォーカスがあるときは、つまみで使うキー（↑↓・Home など）をショートカットより優先する
        if (isDown && FocusManager.GetFocusedElement() is KnobControl knob && knob.HandlesKey(e.Key, e.KeyModifiers))
        {
            return false;
        }

        // Tab で選んだボタン・スライダー・一覧などは、Space・矢印などを部品の操作にする（Issue #185）
        if (FocusedControlKeys.ControlHandles(FocusedControl.KindOf(FocusManager.GetFocusedElement()), input.Key, input.Ctrl, input.Shift, input.Alt, _focusInput.FocusedByKeyboard))
        {
            return false;
        }

        return _shell.HandleKey(KeyMapping.ToKeyInput(e.Key, e.KeyModifiers, isDown, isRepeat, _os), FocusedPanelId());
    }

    // 文字入力以外のフォーカスがパネル（素材ブラウザなど）の中にあれば、そのモードID
    private string? FocusedPanelId()
    {
        if (FocusManager.GetFocusedElement() is not Visual focused)
        {
            return null;
        }

        foreach (DockItem item in _dockItems.Values)
        {
            if (_shell.IsPanel(item.Module.Id) && (ReferenceEquals(item.View, focused) || item.View.IsVisualAncestorOf(focused)))
            {
                return item.Module.Id;
            }
        }

        return null;
    }

    // 切り離したウィンドウで押したキーを、メイン画面へ渡す（処理済みのキーはクラスの受け取り口に届かない）
    private static void OnFloatingKey(KeyEventArgs e, bool isDown)
    {
        if (s_current is { } main)
        {
            e.Handled = main.RouteKey(e, isDown);
        }
    }

    // ---- 全画面・ウィンドウの位置 ----

    /// <summary>
    /// 全画面表示にする・やめる。全画面中はメニュー・ステータスバー・配置を隠し、表示中のモード画面だけを画面いっぱいに出す。
    /// やめるときは前のウィンドウの状態に戻す。
    /// </summary>
    internal void ApplyFullScreen(bool fullScreen)
    {
        if (fullScreen == _isFullScreen)
        {
            return;
        }

        _isFullScreen = fullScreen;
        MainMenu.IsVisible = !fullScreen;
        StatusBar.IsVisible = !fullScreen;
        WithDockSync(() =>
        {
            if (fullScreen)
            {
                _fullScreenDockable = DockLayoutBuilder.Find(_root, _shell.CurrentModeId);
                Control? view = _fullScreenDockable?.View;
                if (_fullScreenDockable is not null)
                {
                    _fullScreenDockable.View = null;
                }

                FullScreenHost.Content = view;
                FullScreenHost.IsVisible = true;
                DockHost.IsVisible = false;
                _savedState = WindowState;
                WindowState = WindowState.FullScreen;
                return;
            }

            object? moved = FullScreenHost.Content;
            FullScreenHost.Content = null;
            FullScreenHost.IsVisible = false;
            DockHost.IsVisible = true;
            if (_fullScreenDockable is not null)
            {
                _fullScreenDockable.View = moved as Control;
                _fullScreenDockable = null;
            }

            WindowState = _savedState;
        });

        if (!fullScreen)
        {
            ActivateDocument(_shell.CurrentModeId);
        }
    }

    // 通常の状態のときだけ、位置と大きさ（論理ピクセル）を覚える
    private void RememberNormalBounds()
    {
        if (WindowState == WindowState.Normal)
        {
            double scaling = DesktopScaling;
            _normalBounds = new Rect(Position.X / scaling, Position.Y / scaling, ClientSize.Width, ClientSize.Height);
        }
    }

    /// <summary>前回の位置に戻す（画面の外にはみ出すときは画面の中へ寄せる）。</summary>
    internal void RestorePlacement(WindowPlacement? saved) =>
        RestorePlacement(saved, VirtualScreen(Screens.All.Select(s => (s.Bounds, s.Scaling)).ToList()));

    /// <summary>前回の位置に戻す（画面の範囲を指定する。範囲がわからなければ戻さない）。</summary>
    internal void RestorePlacement(WindowPlacement? saved, Rect? screen)
    {
        if (screen is not Rect area)
        {
            return;
        }

        WindowPlacement? placement = WindowPlacementValidator.Validate(saved, area.X, area.Y, area.Width, area.Height);
        if (placement is null)
        {
            return;
        }

        double scaling = DesktopScaling;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint((int)Math.Round(placement.Left * scaling), (int)Math.Round(placement.Top * scaling));
        Width = placement.Width;
        Height = placement.Height;
        _normalBounds = new Rect(placement.Left, placement.Top, placement.Width, placement.Height);
        if (placement.Maximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>今の位置（最大化中は「元に戻したときの位置」）。</summary>
    internal WindowPlacement CapturePlacement()
    {
        RememberNormalBounds();
        return new WindowPlacement
        {
            Left = _normalBounds.X,
            Top = _normalBounds.Y,
            Width = _normalBounds.Width,
            Height = _normalBounds.Height,
            Maximized = WindowState == WindowState.Maximized,
        };
    }

    /// <summary>すべての画面（大きさは物理ピクセルと拡大率）を合わせた範囲（論理ピクセル）。画面の情報がなければ null。</summary>
    internal static Rect? VirtualScreen(IReadOnlyList<(PixelRect Bounds, double Scaling)>? screens)
    {
        if (screens is null || screens.Count == 0)
        {
            return null;
        }

        Rect union = default;
        bool first = true;
        foreach ((PixelRect bounds, double rawScaling) in screens)
        {
            double scaling = rawScaling > 0 ? rawScaling : 1;
            var rect = new Rect(bounds.X / scaling, bounds.Y / scaling, bounds.Width / scaling, bounds.Height / scaling);
            union = first ? rect : union.Union(rect);
            first = false;
        }

        return union;
    }

    /// <summary>ウィンドウのアイコンの場所</summary>
    internal static readonly Uri IconUri = new("avares://MusicSoftware.App.Avalonia/Assets/app.ico");

    /// <summary>アイコンを読む。読めなくても起動は続ける（null）。</summary>
    internal static WindowIcon? LoadIcon(Uri uri)
    {
        try
        {
            return new WindowIcon(AssetLoader.Open(uri));
        }
        catch (Exception)
        {
            return null;
        }
    }
}
