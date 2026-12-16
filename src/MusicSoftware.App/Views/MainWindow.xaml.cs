using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using MusicSoftware.App.Docking;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Files;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Player;
using MusicSoftware.Shared.Wpf.Controls;
using MusicSoftware.Shared.Wpf.Input;
using MusicSoftware.Shared.Wpf.Modes;
using MusicSoftware.Shared.Wpf.Services;
using MusicSoftware.Shared.Wpf.Theme;
using MusicSoftware.Core.Services;

namespace MusicSoftware.App.Views;

/// <summary>
/// メイン画面（シェル）。モード画面とパネルの配置（ドッキング）、メニュー、ステータスバーを持つ。
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>「操作の履歴」に並べる最大件数</summary>
    private const int HistoryMenuMax = 30;

    private readonly ShellViewModel _shell;
    private readonly FocusInputTracker _focusInput = new();
    private readonly AppServices _services;
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _midiLampTimer;
    private static readonly System.Windows.Media.Brush MidiLampOn = Freeze(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x18, 0xC4, 0xDA)));
    private static readonly System.Windows.Media.Brush MidiLampOff = Freeze(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x4A, 0x4E, 0x56)));
    private readonly WindowCloseGuard _closeGuard = new();
    private PhoneImportWindow? _phoneImportWindow;

    // 全画面表示の前のウィンドウの状態（全画面を終えたときに戻す）
    private bool _isFullScreen;
    private WindowState _savedState;
    private WindowStyle _savedStyle;
    private ResizeMode _savedResizeMode;

    // 配置（ドッキング）。モードID → 画面
    private readonly Dictionary<string, DockItem> _dockItems = new(StringComparer.Ordinal);
    private readonly DockLayoutBuilder _dockBuilder;
    private readonly List<LayoutAnchorable> _watchedPanels = new();
    private bool _syncingDock;

    // 全画面表示の間だけ FullScreenHost へ移した画面と、隠した切り離しウィンドウ
    private LayoutContent? _fullScreenContent;
    private readonly List<LayoutFloatingWindowControl> _hiddenFloatingWindows = new();

    static MainWindow()
    {
        // 切り離したウィンドウでもキー操作（再生・ショートカット）が効くよう、メイン画面と同じ振り分けへ渡す
        EventManager.RegisterClassHandler(typeof(LayoutFloatingWindowControl), PreviewKeyDownEvent, new KeyEventHandler((s, e) => OnFloatingKey(s, e, isDown: true)));
        EventManager.RegisterClassHandler(typeof(LayoutFloatingWindowControl), PreviewKeyUpEvent, new KeyEventHandler((s, e) => OnFloatingKey(s, e, isDown: false)));
    }

    /// <summary>作成する。</summary>
    public MainWindow(ShellViewModel shell, IReadOnlyList<IModeViewFactory> factories, AppServices services)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        InitializeComponent();
        DataContext = shell;
        ApplyUiScale(shell.AppSettings.UiScalePercent);

        BuildDockItems(factories);
        _dockBuilder = new DockLayoutBuilder(shell.DockPlan, _dockItems, services.Logger);
        InitializeDocking();
        BuildViewMenu();
        RestorePlacement(shell.AppSettings.Window);

        shell.SettingsRequested += (_, _) => OpenSettings();
        shell.KeyAssignRequested += (_, _) => OpenKeyAssign();
        shell.ShortcutsChanged += (_, _) => UpdateMenuGestures();
        UpdateMenuGestures();
        shell.AboutRequested += (_, _) => new AboutWindow(shell) { Owner = this }.ShowDialog();
        shell.ReleaseNotesRequested += (_, _) => new ReleaseNotesWindow(shell) { Owner = this }.ShowDialog();
        shell.ChangelogRequested += (_, _) => new ChangelogWindow("更新履歴", shell.Changelog) { Owner = this }.ShowDialog();
        shell.UserGuideRequested += (_, _) => new UserGuideWindow(shell.UserGuide, shell.UserGuideStartIndex) { Owner = this }.ShowDialog();
        shell.ManualRequested += (_, _) => OpenManual();
        shell.WelcomeRequested += (_, _) => new WelcomeWindow(shell) { Owner = this }.ShowDialog();
        shell.TourRequested += (_, _) => _ = RunTourAsync();
        shell.WhatsNewTourRequested += (_, _) => _ = RunTourAsync(shell.LatestWhatsNewTourSteps);
        shell.StatusHistoryRequested += (_, _) => new StatusHistoryWindow(shell.StatusHistory) { Owner = this }.ShowDialog();
        shell.KeyListRequested += (_, _) => new KeyListWindow(shell) { Owner = this }.ShowDialog();
        shell.FeatureSearchRequested += (_, _) => new FeatureSearchWindow(shell) { Owner = this }.ShowDialog();
        shell.FeatureLocateRequested += (_, step) => _ = RunTourAsync(new[] { step });
        // 時間のかかる処理の進み具合をタスクバーに出し、終わったら点滅で知らせる（Issue #181）
        TaskbarTaskProgress.Attach(this, shell);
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
        };

        // ステータスメッセージを一定時間で消すためのタイマー
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _statusTimer.Tick += (_, _) =>
        {
            _shell.ClearExpiredStatus();
            if (_services.AudioOutput.Load is { } meter)
            {
                MusicSoftware.Audio.Mixing.AudioLoadReading reading = meter.Take();
                _shell.UpdateAudioLoad(reading.Load, reading.Dropouts);
            }
        };
        _statusTimer.Start();

        // MIDI の信号が来たら丸を光らせ、しばらく来なければ消す（詳細設計書 2.27）
        _midiLampTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(MidiActivityLamp.LitMilliseconds) };
        _midiLampTimer.Tick += (_, _) =>
        {
            _midiLampTimer.Stop();
            MidiLamp.Fill = MidiLampOff;
        };
        _shell.MidiActivity += (_, _) =>
        {
            MidiLamp.Fill = MidiLampOn;
            _midiLampTimer.Stop();
            _midiLampTimer.Start();
        };

        FeedbackMenuItem.Visibility = services.Feedback is null ? Visibility.Collapsed : Visibility.Visible;

        PreviewKeyDown += (_, e) => e.Handled = RouteKey(e, isDown: true);
        PreviewMouseDown += (_, _) => _focusInput.OnPointerPressed();
        PreviewKeyUp += (_, e) => e.Handled = RouteKey(e, isDown: false);
    }

    /// <inheritdoc />
    protected override async void OnClosing(CancelEventArgs e)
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
        catch
        {
            // 確認中の状態のままだと二度と閉じられなくなるため、未確認に戻してから例外を伝える
            _closeGuard.CompleteCheck(false);
            throw;
        }

        if (!_closeGuard.CompleteCheck(canClose))
        {
            return;
        }

        _statusTimer.Stop();

        // 全画面のままだと位置が「画面いっぱい」で保存されるため、先に元の状態へ戻す
        _shell.ExitFullScreen();
        _shell.Shutdown(CapturePlacement(), CaptureDockLayout());

        // 確認がすぐ終わるとここはまだ Closing の処理中で、Close() を呼ぶと例外になる（Sentry MUSIC-SOFTWARE-P1-1）。
        // Closing が終わってから呼び直す。その間に閉じていれば（Windows の終了など）呼ばない。
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
        {
            if (_closeGuard.ShouldInvokeClose)
            {
                Close();
            }
        }));
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _closeGuard.MarkClosed();
        base.OnClosed(e);
    }

    private void BuildDockItems(IReadOnlyList<IModeViewFactory> factories)
    {
        // シェルと同じ並び（Order 順）にする
        foreach (IModeModule module in _shell.Modes)
        {
            IModeViewFactory factory = factories.First(f => ReferenceEquals(f.Module, module));
            FrameworkElement view;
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

    /// <summary>配置を作り（前回の配置があれば読み込み）、シェルとつなぐ。</summary>
    private void InitializeDocking()
    {
        DockManager.Theme = DockTheme.Create();
        DockManager.ActiveContentChanged += OnDockActiveContentChanged;
        _shell.PanelRequested += (_, id) => ShowPanel(id);
        _shell.ResetLayoutRequested += (_, _) => ResetLayout();
        WithDockSync(() => _dockBuilder.Restore(DockManager, _shell.SavedDockLayout));
        AfterLayoutChanged();
    }

    /// <summary>「配置を元に戻す」。全画面なら先に終えてから初期配置にする。</summary>
    private void ResetLayout()
    {
        _shell.ExitFullScreen();
        WithDockSync(() => _dockBuilder.ApplyDefault(DockManager));
        AfterLayoutChanged();
        _shell.Report("画面の配置を元に戻しました");
    }

    // 配置を作り直したあと：パネルの表示状態を見張り直し、今のモード画面を前に出す
    private void AfterLayoutChanged()
    {
        foreach (LayoutAnchorable old in _watchedPanels)
        {
            old.IsVisibleChanged -= OnPanelVisibleChanged;
        }

        _watchedPanels.Clear();
        foreach (DockPanelPlacementInfo info in PanelsInLayout())
        {
            info.Panel.IsVisibleChanged += OnPanelVisibleChanged;
            _watchedPanels.Add(info.Panel);
            _shell.SetPanelVisible(info.Id, info.Panel.IsVisible);
        }

        ActivateDocument(_shell.CurrentModeId);
    }

    private IEnumerable<DockPanelPlacementInfo> PanelsInLayout() =>
        DockManager.Layout.Descendents().OfType<LayoutAnchorable>()
            .Where(a => _shell.IsPanel(a.ContentId))
            .Select(a => new DockPanelPlacementInfo(a.ContentId, a));

    private void OnPanelVisibleChanged(object? sender, EventArgs e)
    {
        if (sender is LayoutAnchorable panel)
        {
            _shell.SetPanelVisible(panel.ContentId, panel.IsVisible);
        }
    }

    // 画面でモード画面を選んだら、シェルの「今のモード」を合わせる（パネルを選んでも今のモードは変えない）
    private void OnDockActiveContentChanged(object? sender, EventArgs e)
    {
        if (_syncingDock || DockManager.ActiveContent is not FrameworkElement view)
        {
            return;
        }

        foreach (DockItem item in _dockItems.Values)
        {
            if (ReferenceEquals(item.View, view) && !_shell.IsPanel(item.Module.Id))
            {
                _shell.SwitchTo(item.Module.Id);
                return;
            }
        }
    }

    // シェルの「今のモード」を画面に合わせる（そのモード画面のタブを選んで前に出す）
    private void ActivateDocument(string modeId)
    {
        if (_syncingDock || _shell.IsPanel(modeId) || DockLayoutBuilder.Find(DockManager, modeId) is not LayoutContent content)
        {
            return;
        }

        WithDockSync(() =>
        {
            content.IsSelected = true;
            content.IsActive = true;
        });
    }

    /// <summary>パネルを表示して前に出す（隠していれば戻す）。</summary>
    private void ShowPanel(string modeId)
    {
        if (DockLayoutBuilder.Find(DockManager, modeId) is not LayoutAnchorable panel)
        {
            return;
        }

        if (panel.IsHidden)
        {
            panel.Show();
        }

        panel.IsSelected = true;
        panel.IsActive = true;
    }

    private void TogglePanel(string modeId)
    {
        if (DockLayoutBuilder.Find(DockManager, modeId) is LayoutAnchorable panel && panel.IsVisible)
        {
            panel.Hide();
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

    // 終了時に保存する配置。書き出せなければ前回の配置のまま（null）
    private string? CaptureDockLayout()
    {
        try
        {
            return DockLayoutBuilder.Save(DockManager);
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("画面の配置を保存できませんでした", ex);
            return null;
        }
    }

    private sealed record DockPanelPlacementInfo(string Id, LayoutAnchorable Panel);

    private void BuildViewMenu()
    {
        for (int i = 0; i < _shell.Modes.Count; i++)
        {
            IModeModule module = _shell.Modes[i];
            var item = new MenuItem { Header = module.DisplayName, Tag = $"App.Mode.{module.Id}" };
            if (_shell.IsPanel(module.Id))
            {
                // パネルはチェックで表示・非表示を切り替える
                string id = module.Id;
                item.IsCheckable = true;
                item.Click += (_, _) => TogglePanel(id);
            }
            else
            {
                item.Command = _shell.SwitchModeCommand;
                item.CommandParameter = module.Id;
            }

            ViewMenu.Items.Add(item);
        }

        ViewMenu.Items.Add(new Separator());
        ViewMenu.Items.Add(new MenuItem
        {
            Header = "配置を元に戻す(_R)",
            Command = _shell.ResetLayoutCommand,
            ToolTip = "モード画面とパネルの並び・大きさ・切り離しを最初の状態に戻します",
        });
    }

    // 表示メニューを開いたときに、パネルのチェックを今の表示状態に合わせる
    private void OnViewMenuOpened(object sender, RoutedEventArgs e)
    {
        foreach (MenuItem item in ViewMenu.Items.OfType<MenuItem>().Where(m => m.IsCheckable))
        {
            string id = ((string)item.Tag)["App.Mode.".Length..];
            item.IsChecked = _shell.IsPanelVisible(id);
        }
    }

    /// <summary>メニューに出すキーを、今のキー割り当てに合わせる。</summary>
    private void UpdateMenuGestures()
    {
        foreach (MenuItem item in ViewMenu.Items.OfType<MenuItem>().Where(m => m.Tag is string))
        {
            item.InputGestureText = _shell.KeyTextOf((string)item.Tag);
        }

        SettingsMenuItem.InputGestureText = _shell.KeyTextOf("App.Settings");
        KeyAssignMenuItem.InputGestureText = _shell.KeyTextOf("App.KeyAssign");
        KeyListMenuItem.InputGestureText = _shell.KeyTextOf("App.KeyList");
        FeatureSearchMenuItem.InputGestureText = _shell.KeyTextOf("App.FindFeature");
        UndoMenuItem.InputGestureText = _shell.KeyTextOf("Edit.Undo");
        RedoMenuItem.InputGestureText = _shell.KeyTextOf("Edit.Redo");
        FileNewMenuItem.InputGestureText = _shell.KeyTextOf("File.New");
        FileOpenMenuItem.InputGestureText = _shell.KeyTextOf("File.Open");
        FileSaveMenuItem.InputGestureText = _shell.KeyTextOf("File.Save");
        FileSaveAsMenuItem.InputGestureText = _shell.KeyTextOf("File.SaveAs");
        FileExportMenuItem.InputGestureText = _shell.KeyTextOf("File.Export");
    }

    /// <summary>
    /// 「ファイル」メニューを開いたときに、表示中のモードに合わせて見出しと押せるかを直し、最近使ったファイルを作り直す。
    /// </summary>
    private void OnFileMenuOpened(object sender, RoutedEventArgs e)
    {
        // 「最近使ったファイル」を開いたときもここへ届く（イベントが親へ伝わる）ので、ファイルメニュー自身のときだけ作り直す
        if (!ReferenceEquals(e.OriginalSource, sender))
        {
            return;
        }

        FileNewMenuItem.Header = _shell.FileCommandText(FileCommand.New);
        FileOpenMenuItem.Header = _shell.FileCommandText(FileCommand.Open);
        FileSaveMenuItem.Header = _shell.FileCommandText(FileCommand.Save);
        FileSaveAsMenuItem.Header = _shell.FileCommandText(FileCommand.SaveAs);
        FileExportMenuItem.Header = _shell.FileCommandText(FileCommand.Export);
        _shell.RefreshFileCommands();

        RecentFilesMenu.Items.Clear();
        IReadOnlyList<RecentFile> files = _shell.RecentFiles;
        for (int i = 0; i < files.Count; i++)
        {
            RecentFile file = files[i];
            var item = new MenuItem { Header = _shell.RecentFileHeader(i), ToolTip = file.Path };
            item.Click += (_, _) => _shell.OpenRecentFile(file);
            RecentFilesMenu.Items.Add(item);
        }

        if (files.Count > 0)
        {
            RecentFilesMenu.Items.Add(new Separator());
        }

        RecentFilesMenu.Items.Add(new MenuItem { Header = "一覧を消去(_C)", Command = _shell.ClearRecentFilesCommand });
        RecentFilesMenu.IsEnabled = files.Count > 0;
    }

    private void OpenKeyAssign()
    {
        var vm = new ShortcutSettingsViewModel(_shell.Shortcuts, _shell.MidiShortcuts, new WpfUiDispatcher(Dispatcher));
        if (new KeyAssignWindow(vm) { Owner = this }.ShowDialog() == true)
        {
            _shell.ApplyShortcuts(vm.Bindings);
        }
    }

    /// <summary>
    /// 「編集」メニューを開いたときに「操作の履歴」を作り直す。新しい順に最大 <see cref="HistoryMenuMax"/> 件並べ、
    /// 選ぶとその操作まで（その操作を含めて）元に戻す。
    /// </summary>
    private void OnEditMenuOpened(object sender, RoutedEventArgs e)
    {
        // 「操作の履歴」を開いたときもここへ届く（イベントが親へ伝わる）ので、編集メニュー自身のときだけ作り直す
        if (!ReferenceEquals(e.OriginalSource, sender))
        {
            return;
        }

        HistoryMenu.Items.Clear();
        IReadOnlyList<string> names = _shell.CurrentHistory?.UndoNames ?? Array.Empty<string>();
        for (int i = 0; i < names.Count && i < HistoryMenuMax; i++)
        {
            int steps = i + 1;
            var item = new MenuItem { Header = new TextBlock { Text = $"{steps}. {names[i]}" } };
            item.Click += (_, _) => _shell.UndoSteps(steps);
            HistoryMenu.Items.Add(item);
        }

        HistoryMenu.IsEnabled = HistoryMenu.Items.Count > 0;
    }

    /// <summary>キー入力をシェルへ渡す。文字入力欄にフォーカスがあるときは渡さない。</summary>
    /// <summary>機能ツアーの途中か</summary>
    public TourSession? Tour { get; private set; }

    private TaskCompletionSource? _tourDone;

    /// <summary>
    /// 機能ツアーを始め、終わる（最後まで進む・スキップ）まで待つ。場所ごとにモードを切り替え、画面が並べ終わってから部品を探して囲む。
    /// すでにツアー中なら、そのツアーが終わるのを待つだけ（Mac 版の MainWindow.RunTourAsync と同じ流れ）。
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
            Dispatcher.BeginInvoke(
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
    public TourRect? LocateTourTarget(string? targetId)
    {
        if (targetId is null || CoachMark.Find(this, targetId) is not { } target)
        {
            return null;
        }

        Point topLeft = target.TranslatePoint(default, TourOverlay);
        return new TourRect(topLeft.X, topLeft.Y, target.ActualWidth, target.ActualHeight);
    }

    private bool RouteKey(KeyEventArgs e, bool isDown)
    {
        // Tab で部品を選んだかを覚える（文字入力欄から Tab で移ったときも数えるため、いちばん先に）
        if (isDown)
        {
            _focusInput.OnKeyDown((e.Key == Key.System ? e.SystemKey : e.Key).ToString(), Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        }

        // 機能ツアーの間はショートカットを使わず、コーチマークの操作（→・←・Enter・Esc）に回す
        if (Tour is not null)
        {
            return false;
        }

        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox or ComboBox { IsEditable: true })
        {
            return false;
        }

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        ModifierKeys modifiers = Keyboard.Modifiers;

        // つまみにフォーカスがあるときは、つまみで使うキー（↑↓・Home など）をショートカットより優先する
        if (isDown && Keyboard.FocusedElement is KnobControl knob && knob.HandlesKey(key, modifiers))
        {
            return false;
        }

        // Tab で選んだボタン・スライダー・一覧などは、Space・矢印などを部品の操作にする（Issue #185）
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control);
        bool shift = modifiers.HasFlag(ModifierKeys.Shift);
        bool alt = modifiers.HasFlag(ModifierKeys.Alt);
        if (FocusedControlKeys.ControlHandles(FocusedControl.KindOf(Keyboard.FocusedElement), key.ToString(), ctrl, shift, alt, _focusInput.FocusedByKeyboard))
        {
            return false;
        }
        var input = new KeyInput(
            key.ToString(),
            isDown,
            e.IsRepeat,
            modifiers.HasFlag(ModifierKeys.Control),
            modifiers.HasFlag(ModifierKeys.Shift),
            modifiers.HasFlag(ModifierKeys.Alt));
        return _shell.HandleKey(input, FocusedPanelId());
    }

    // 文字入力以外のフォーカスがパネル（素材ブラウザなど）の中にあれば、そのモードID
    private string? FocusedPanelId()
    {
        if (Keyboard.FocusedElement is not DependencyObject focused)
        {
            return null;
        }

        foreach (DockItem item in _dockItems.Values)
        {
            if (_shell.IsPanel(item.Module.Id) && (ReferenceEquals(item.View, focused) || item.View.IsAncestorOf(focused)))
            {
                return item.Module.Id;
            }
        }

        return null;
    }

    // 切り離したウィンドウで押したキーを、そのウィンドウの持ち主のメイン画面へ渡す
    private static void OnFloatingKey(object sender, KeyEventArgs e, bool isDown)
    {
        if (e.Handled || sender is not LayoutFloatingWindowControl floating || floating.Model?.Root?.Manager is not DockingManager manager)
        {
            return;
        }

        if (GetWindow(manager) is MainWindow main)
        {
            e.Handled = main.RouteKey(e, isDown);
        }
    }

    /// <summary>「スマホから取り込み」画面を開く（開いていれば前に出す）。</summary>
    /// <summary>「ヘルプ → 利用上の注意」：初回の同意のあとは画面に出さない注意書きをまとめて見せる。</summary>
    private void OnUsageNoticesClick(object sender, RoutedEventArgs e) =>
        new UsageNoticesWindow(PlayerUsageNotices.All) { Owner = this }.ShowDialog();

    private void OnPhoneImportClick(object sender, RoutedEventArgs e)
    {
        if (_phoneImportWindow is not null)
        {
            _phoneImportWindow.Activate();
            return;
        }

        var vm = new PhoneImportViewModel(
            _services.PhoneImport.Service,
            _services.PhoneImport.Coordinator,
            new WpfUiDispatcher(Dispatcher),
            TimeProvider.System,
            (title, message) => MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes,
            text => Clipboard.SetText(text));
        _phoneImportWindow = new PhoneImportWindow(vm) { Owner = this };
        _phoneImportWindow.Closed += (_, _) => _phoneImportWindow = null;
        _phoneImportWindow.Show();
    }

    /// <summary>「意見・要望を送る」画面を開けるか（送り先がないとき＝画面プレビューのテストなどでは開けない）</summary>
    internal bool CanSendFeedback => _services.Feedback is not null;

    /// <summary>メニューの「意見・要望を送る」</summary>
    private void OnFeedbackClick(object sender, RoutedEventArgs e) => OpenFeedback();

    /// <summary>
    /// 「意見・要望を送る」画面を開く。開く前のアプリの画面を撮っておき、添えるかは利用者が選ぶ。
    /// 前回の異常終了の案内からも開く（Issue #105）。
    /// </summary>
    internal void OpenFeedback()
    {
        if (_services.Feedback is null)
        {
            return;
        }

        var vm = new FeedbackViewModel(
            _services.Feedback,
            _services.FeedbackSession,
            new MusicSoftware.Core.Diagnostics.PrivacyScrubber(Environment.UserName, Environment.MachineName),
            _services.ReadLog,
            CaptureScreenshot());
        new FeedbackWindow(vm) { Owner = this }.ShowDialog();
    }

    /// <summary>このウィンドウの中身を PNG にする（撮れなければ null）。</summary>
    private byte[]? CaptureScreenshot()
    {
        try
        {
            return WindowSnapshot.ToPng(this);
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("意見に添える画面の画像を作れませんでした", ex);
            return null;
        }
    }

    /// <summary>
    /// アプリに同梱した説明書（PDF）を既定のアプリ（Edge など）で開く。なければリリースのページを案内する（UserManual）。
    /// </summary>
    private void OpenManual() => UserManual.Open(
        AppContext.BaseDirectory,
        System.IO.File.Exists,
        path =>
        {
            using Process? _ = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        },
        (title, message) => MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Information));

    /// <summary>
    /// 表示の大きさ（百分率）をメイン画面全体にかける。選択肢にない値は 100%（Issue #125）。
    /// メニューの開いた中身や切り離したウィンドウは別のウィンドウなので対象外。
    /// </summary>
    /// <param name="percent">表示の大きさ（90/100/125/150）</param>
    public void ApplyUiScale(int percent) => UiScaleTransform.Apply(ScaleRoot, UiScale.ToFactor(percent));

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
            MessageBox.Show(this, FailureExplainer.Compose("ASIO の設定画面を開けませんでした。", ex), "設定", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenSettings()
    {
        var devices = new List<DeviceChoice>();
        IReadOnlyList<string> midi = Array.Empty<string>();
        try
        {
            devices.AddRange(_services.AudioOutput.GetDevices().Select(d => new DeviceChoice(d.Id, d.Name)));
            midi = _services.MidiInput.GetDevices();
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("デバイスの一覧を取得できませんでした", ex);
        }

        double? inputLatency = _services.AudioInput.IsRunning ? _services.AudioInput.Latency.TotalMilliseconds : null;
        SettingsWindow? settingsWindow = null;
        var vm = new SettingsViewModel(_shell.AppSettings, devices, midi, _services.AudioOutput.GetAsioDrivers())
        {
            IsOutputModeSupported = _services.AudioOutput.SupportsExclusiveMode,
            AsioControlPanel = ShowAsioControlPanel,
            LatencyText = AudioLatencyText.Describe(_services.AudioOutput.Latency.TotalMilliseconds, inputLatency, _services.AudioOutput.ActiveMode),
            OpenDataStorage = () => OpenDataStorage(settingsWindow ?? (Window)this),
        };
        settingsWindow = new SettingsWindow(vm) { Owner = this };
        if (settingsWindow.ShowDialog() != true)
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
                    MessageBox.Show(this, fallback, "設定", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                _services.Logger.Error("出力デバイスを開き直せませんでした", ex);
                MessageBox.Show(this, FailureExplainer.Compose("出力デバイスを開けませんでした。", ex), "設定", MessageBoxButton.OK, MessageBoxImage.Warning);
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

    /// <summary>「バッファを大きく…」：案内を消して設定を開く（Issue #189）。</summary>
    private void OnBufferAdviceClick(object sender, RoutedEventArgs e) => _shell.OpenBufferSettings();
    /// <summary>「データと容量」の画面を開く（設定画面の「データと容量…」。Issue #183）。</summary>
    private void OpenDataStorage(Window owner)
    {
        DataStorageWindow? window = null;
        var vm = new DataStorageViewModel(new DataStorageServices
        {
            Categories = DataCategories.Create(AppPaths.Current),
            Dialogs = new WpfDialogService(() => window ?? owner),
            Dispatcher = new WpfUiDispatcher(Dispatcher),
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
        window = new DataStorageWindow(vm) { Owner = owner };
        window.ShowDialog();
    }

    private static System.Windows.Media.Brush Freeze(System.Windows.Media.Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private void OnMidiDeviceClick(object sender, RoutedEventArgs e)
    {
        // 抜き差しした機器も出るように、開くたびに一覧を取り直す（一覧の取得に失敗しても空で出す）
        IReadOnlyList<string> devices = ReadMidiDevices();
        var menu = new ContextMenu { PlacementTarget = MidiDeviceButton, Placement = PlacementMode.Top };
        foreach (MidiDeviceMenuItem item in MidiDeviceMenu.Build(devices, _shell.AppSettings.MidiInputDevice))
        {
            var menuItem = new MenuItem { Header = item.Text, IsCheckable = item.IsEnabled, IsChecked = item.IsSelected, IsEnabled = item.IsEnabled };
            string? name = item.Name;
            menuItem.Click += (_, _) => ChangeMidiDevice(name);
            menu.Items.Add(menuItem);
        }

        menu.IsOpen = true;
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

    private void ChangeMidiDevice(string? deviceName)
    {
        // 同じ項目を選んだ場合も開き直す（開けなかった機器をもう一度試すため）。保存は変わったときだけ
        _shell.ChangeMidiInputDevice(deviceName);
        _services.MidiInput.Open(deviceName);
    }

    private void OnOutputDeviceClick(object sender, RoutedEventArgs e)
    {
        // 抜き差ししたデバイスも出るように、開くたびに一覧を取り直す
        var devices = new List<DeviceChoice>();
        try
        {
            devices.AddRange(_services.AudioOutput.GetDevices().Select(d => new DeviceChoice(d.Id, d.Name)));
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("出力デバイスの一覧を取得できませんでした", ex);
        }

        var menu = new ContextMenu { PlacementTarget = OutputDeviceButton, Placement = PlacementMode.Top };
        foreach (OutputDeviceMenuItem item in OutputDeviceMenu.Build(devices, _shell.AppSettings.OutputDeviceId))
        {
            var menuItem = new MenuItem { Header = item.Name, IsCheckable = true, IsChecked = item.IsSelected };
            string? id = item.Id;
            menuItem.Click += (_, _) => ChangeOutputDevice(id);
            menu.Items.Add(menuItem);
        }

        menu.IsOpen = true;
    }

    private void ChangeOutputDevice(string? deviceId)
    {
        // 同じ項目を選んだ場合も開き直す（抜いたデバイスを挿し直したときに既定のデバイスから戻すため）。保存は変わったときだけ
        _shell.ChangeOutputDevice(deviceId);
        try
        {
            _services.AudioOutput.Start(deviceId, _shell.AppSettings.BufferMs, _shell.AppSettings.OutputMode, _shell.AppSettings.AsioDriverName);
            if (AudioLatencyText.FallbackMessage(_shell.AppSettings.OutputMode, _services.AudioOutput.ActiveMode) is string fallback)
            {
                _shell.Report(fallback);
            }
        }
        catch (Exception ex)
        {
            _services.Logger.Error("出力デバイスを開き直せませんでした", ex);
            MessageBox.Show(this, FailureExplainer.Compose("出力デバイスを開けませんでした。", ex), "出力デバイス", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// 全画面表示にする・やめる。全画面中はメニュー・タブの帯・ステータスバーを隠し、
    /// 枠なしで最大化してタスクバーも隠す。やめるときは前のウィンドウの状態に戻す。
    /// </summary>
    private void ApplyFullScreen(bool fullScreen)
    {
        if (fullScreen == _isFullScreen)
        {
            return;
        }

        _isFullScreen = fullScreen;
        Visibility chrome = fullScreen ? Visibility.Collapsed : Visibility.Visible;
        MainMenu.Visibility = chrome;
        MainStatusBar.Visibility = chrome;
        MoveForFullScreen(fullScreen);

        if (fullScreen)
        {
            _savedState = WindowState;
            _savedStyle = WindowStyle;
            _savedResizeMode = ResizeMode;

            // 最大化したまま枠を消してもタスクバーが残るため、いったん通常に戻してから枠を消して最大化する
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = _savedStyle;
            ResizeMode = _savedResizeMode;
            WindowState = _savedState;
        }
    }

    /// <summary>
    /// 全画面にするときは、表示中のモード画面を配置から外して FullScreenHost に出し、配置と切り離したウィンドウを隠す。
    /// やめるときは元の場所へ戻す。
    /// </summary>
    private void MoveForFullScreen(bool fullScreen)
    {
        WithDockSync(() =>
        {
            if (fullScreen)
            {
                if (DockLayoutBuilder.Find(DockManager, _shell.CurrentModeId) is { Content: FrameworkElement view } content)
                {
                    _fullScreenContent = content;
                    content.Content = null;
                    FullScreenHost.Content = view;
                }

                foreach (LayoutFloatingWindowControl floating in DockManager.FloatingWindows.Where(w => w.IsVisible))
                {
                    floating.Hide();
                    _hiddenFloatingWindows.Add(floating);
                }

                FullScreenHost.Visibility = Visibility.Visible;
                DockManager.Visibility = Visibility.Collapsed;
                return;
            }

            object? moved = FullScreenHost.Content;
            FullScreenHost.Content = null;
            FullScreenHost.Visibility = Visibility.Collapsed;
            DockManager.Visibility = Visibility.Visible;
            if (_fullScreenContent is not null)
            {
                _fullScreenContent.Content = moved;
                _fullScreenContent = null;
            }

            foreach (LayoutFloatingWindowControl floating in _hiddenFloatingWindows)
            {
                floating.Show();
            }

            _hiddenFloatingWindows.Clear();
        });

        if (!fullScreen)
        {
            ActivateDocument(_shell.CurrentModeId);
        }
    }

    private void RestorePlacement(WindowPlacement? saved)
    {
        WindowPlacement? placement = WindowPlacementValidator.Validate(
            saved,
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight);
        if (placement is null)
        {
            return;
        }

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = placement.Left;
        Top = placement.Top;
        Width = placement.Width;
        Height = placement.Height;
        if (placement.Maximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private WindowPlacement CapturePlacement()
    {
        // 最大化中は「元に戻したときの位置」を保存する
        Rect bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        return new WindowPlacement
        {
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = WindowState == WindowState.Maximized,
        };
    }
}
