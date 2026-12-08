using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Wpf.Audio;
using MusicSoftware.Shared.Wpf.Modes;
using MusicSoftware.Shared.Wpf.Services;

namespace MusicSoftware.App.Views;

/// <summary>
/// メイン画面（シェル）。モードのタブ、メニュー、ステータスバーを持つ。
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>「操作の履歴」に並べる最大件数</summary>
    private const int HistoryMenuMax = 30;

    private readonly ShellViewModel _shell;
    private readonly AppServices _services;
    private readonly DispatcherTimer _statusTimer;
    private readonly WindowCloseGuard _closeGuard = new();
    private PhoneImportWindow? _phoneImportWindow;

    // 全画面表示の前のウィンドウの状態（全画面を終えたときに戻す）
    private bool _isFullScreen;
    private WindowState _savedState;
    private WindowStyle _savedStyle;
    private ResizeMode _savedResizeMode;

    /// <summary>作成する。</summary>
    public MainWindow(ShellViewModel shell, IReadOnlyList<IModeViewFactory> factories, AppServices services)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        InitializeComponent();
        DataContext = shell;

        BuildTabs(factories);
        BuildViewMenu();
        RestorePlacement(shell.AppSettings.Window);

        shell.SettingsRequested += (_, _) => OpenSettings();
        shell.KeyAssignRequested += (_, _) => OpenKeyAssign();
        shell.ShortcutsChanged += (_, _) => UpdateMenuGestures();
        UpdateMenuGestures();
        shell.AboutRequested += (_, _) => new AboutWindow(shell) { Owner = this }.ShowDialog();
        shell.ReleaseNotesRequested += (_, _) => new ReleaseNotesWindow(shell) { Owner = this }.ShowDialog();
        shell.ChangelogRequested += (_, _) => new ChangelogWindow("更新履歴", shell.Changelog) { Owner = this }.ShowDialog();
        shell.ExitRequested += (_, _) => Close();
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.IsFullScreen))
            {
                ApplyFullScreen(_shell.IsFullScreen);
            }
        };

        // ステータスメッセージを一定時間で消すためのタイマー
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _statusTimer.Tick += (_, _) => _shell.ClearExpiredStatus();
        _statusTimer.Start();

        PreviewKeyDown += (_, e) => e.Handled = RouteKey(e, isDown: true);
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
            canClose = await _shell.CanCloseAsync();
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
        _shell.Shutdown(CapturePlacement());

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

    private void BuildTabs(IReadOnlyList<IModeViewFactory> factories)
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
            ModeTabs.Items.Add(new TabItem { Header = module.DisplayName, ToolTip = module.Description, Content = view });
        }

        ModeTabs.SelectedIndex = _shell.SelectedIndex;
    }

    private void BuildViewMenu()
    {
        for (int i = 0; i < _shell.Modes.Count; i++)
        {
            IModeModule module = _shell.Modes[i];
            ViewMenu.Items.Add(new MenuItem
            {
                Header = module.DisplayName,
                Command = _shell.SwitchModeCommand,
                CommandParameter = module.Id,
                Tag = $"App.Mode.{module.Id}",
            });
        }
    }

    /// <summary>メニューに出すキーを、今のキー割り当てに合わせる。</summary>
    private void UpdateMenuGestures()
    {
        foreach (MenuItem item in ViewMenu.Items.OfType<MenuItem>())
        {
            item.InputGestureText = _shell.KeyTextOf((string)item.Tag);
        }

        SettingsMenuItem.InputGestureText = _shell.KeyTextOf("App.Settings");
        KeyAssignMenuItem.InputGestureText = _shell.KeyTextOf("App.KeyAssign");
        UndoMenuItem.InputGestureText = _shell.KeyTextOf("Edit.Undo");
        RedoMenuItem.InputGestureText = _shell.KeyTextOf("Edit.Redo");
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
    private bool RouteKey(KeyEventArgs e, bool isDown)
    {
        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox or ComboBox { IsEditable: true })
        {
            return false;
        }

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        ModifierKeys modifiers = Keyboard.Modifiers;
        var input = new KeyInput(
            key.ToString(),
            isDown,
            e.IsRepeat,
            modifiers.HasFlag(ModifierKeys.Control),
            modifiers.HasFlag(ModifierKeys.Shift),
            modifiers.HasFlag(ModifierKeys.Alt));
        return _shell.HandleKey(input);
    }

    /// <summary>「スマホから取り込み」画面を開く（開いていれば前に出す）。</summary>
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

    private void OpenSettings()
    {
        var devices = new List<DeviceChoice>();
        IReadOnlyList<string> midi = Array.Empty<string>();
        try
        {
            devices.AddRange(WasapiAudioOutput.GetDevices().Select(d => new DeviceChoice(d.Id, d.Name)));
            midi = _services.MidiInput.GetDevices();
        }
        catch (Exception ex)
        {
            _services.Logger.Warn("デバイスの一覧を取得できませんでした", ex);
        }

        var vm = new SettingsViewModel(_shell.AppSettings, devices, midi);
        if (new SettingsWindow(vm) { Owner = this }.ShowDialog() != true)
        {
            return;
        }

        AppSettings updated = vm.ToSettings();
        if (vm.AudioChanged)
        {
            try
            {
                _services.AudioOutput.Start(updated.OutputDeviceId, updated.BufferMs);
            }
            catch (Exception ex)
            {
                _services.Logger.Error("出力デバイスを開き直せませんでした", ex);
                MessageBox.Show(this, $"出力デバイスを開けませんでした。\n{ex.Message}", "設定", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        if (vm.MidiChanged)
        {
            _services.MidiInput.Open(updated.MidiInputDevice);
        }

        _shell.ApplySettings(updated);
        _services.PhoneImport.Coordinator.OnSettingsChanged();
    }

    private void OnOutputDeviceClick(object sender, RoutedEventArgs e)
    {
        // 抜き差ししたデバイスも出るように、開くたびに一覧を取り直す
        var devices = new List<DeviceChoice>();
        try
        {
            devices.AddRange(WasapiAudioOutput.GetDevices().Select(d => new DeviceChoice(d.Id, d.Name)));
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
            _services.AudioOutput.Start(deviceId, _shell.AppSettings.BufferMs);
        }
        catch (Exception ex)
        {
            _services.Logger.Error("出力デバイスを開き直せませんでした", ex);
            MessageBox.Show(this, $"出力デバイスを開けませんでした。\n{ex.Message}", "出力デバイス", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        if (FindTabHeaderBand() is { } band)
        {
            band.Visibility = chrome;
        }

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

    // モードのタブの帯（Theme.ModeTabControl のテンプレートで TabPanel を囲む枠）を探す
    private FrameworkElement? FindTabHeaderBand()
    {
        TabPanel? panel = FindChild<TabPanel>(ModeTabs);
        return panel?.Parent as FrameworkElement ?? panel;
    }

    private static T? FindChild<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
            {
                return found;
            }

            if (FindChild<T>(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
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
