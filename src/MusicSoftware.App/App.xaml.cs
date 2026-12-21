using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using MusicSoftware.App.Diagnostics;
using MusicSoftware.App.Services;
using MusicSoftware.App.Update;
using MusicSoftware.App.Views;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Audio.Synthesis;
using MusicSoftware.Core.Changelog;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Recovery;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.Util;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Wpf.Modes;
using MusicSoftware.Shared.Wpf.Services;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.App;

/// <summary>
/// アプリ本体。共通サービスを組み立て、全モードを作り、メイン画面を表示する。
/// </summary>
public partial class App : Application
{
    /// <summary>設定などを置くフォルダ名</summary>
    public const string DataFolderName = "MusicSoftwareP1";

    private IAppLogger _logger = NullLogger.Instance;
    private CrashReporter? _crashReporter;
    private ShellViewModel? _shell;
    private IAudioOutputDevice? _audioOutput;
    private IAudioInputDevice? _audioInput;
    private IMidiInputDevice? _midiInput;
    private MusicSoftware.Audio.Midi.FilteringMidiInput? _modeMidiInput;
    private IDisposable? _midiStatus;
    private MusicSoftware.App.PhoneImport.PhoneImportComponents? _phoneImport;
    private MusicSoftware.Platform.Windows.Media.SmtcMediaSession? _smtc;
    private RunMarkerStore? _runMarker;
    private IReadOnlyList<RunMarker> _previousAbnormalExits = Array.Empty<RunMarker>();
    private DateTime _startedLocal;
    private bool _previousRunCrashed;
    private IReadOnlyList<RecoveryItem> _recoveryItems = Array.Empty<RecoveryItem>();
    private bool _crashGuideInRecovery;
    private AutoSaveCoordinator? _autoSave;
    private DispatcherTimer? _autoSaveTimer;

    /// <summary>自動保存の間隔を確かめる周期（実際の間隔は設定の分数。AutoSaveCoordinator.Tick）</summary>
    private static readonly TimeSpan AutoSaveCheckPeriod = TimeSpan.FromSeconds(15);

    /// <summary>起動時に渡された開くファイルとモードの指定（ダブルクリックした曲、--mode など。Program が引数から取り出す）</summary>
    internal LaunchRequest StartupRequest { get; init; } = LaunchRequest.Empty;

    /// <summary>2つ目に起動したアプリからファイルを受け取る待ち受け役（すでに別のアプリが待ち受けていれば null）</summary>
    internal SingleInstanceChannel? SingleInstance { get; init; }

    /// <summary>%APPDATA%\MusicSoftwareP1</summary>
    public static string RoamingDataFolder =>
        AppPaths.Current.RoamingData;

    /// <summary>%LOCALAPPDATA%\MusicSoftwareP1</summary>
    public static string LocalDataFolder =>
        AppPaths.Current.LocalData;

    /// <summary>アプリのバージョン（"0.1.0" など）</summary>
    public static string AppVersion
    {
        get
        {
            Assembly assembly = typeof(App).Assembly;
            string? info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            return VersionFormatter.Format(info, assembly.GetName().Version);
        }
    }

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        // 同梱の Visual C++ ランタイムを最初に読み込む。ファイルを開く画面などからほかのソフトの古い版が先に入ると、
        // パート分離・変換の AI（ONNX Runtime）がそれを使ってアプリごと落ちるため（VcRuntimeLoader）
        IReadOnlyList<VcRuntimePreloadEntry> vcRuntime = VcRuntimeLoader.PreloadFromAppFolder();
        base.OnStartup(e);
        WindowTheme.Install(); // すべてのウィンドウを暗い配色にする

        // 前回の起動のログと分けるため、ログを書き始める前の時刻を今回の起動の時刻とする
        _startedLocal = DateTime.Now;
        _logger = CreateLogger();
        _logger.Info($"起動しました（バージョン {AppVersion}）");

        // 実行中の印を書き、前回の起動の印が残っていれば異常終了として覚えておく（Issue #105。知らせるのは同意の確認の後）
        _runMarker = new RunMarkerStore(Path.Combine(LocalDataFolder, "run"), _logger);
        _previousAbnormalExits = _runMarker.Begin(Environment.ProcessId, ProcessLiveness.CurrentStartUtc(), AppVersion);
        _previousRunCrashed = _previousAbnormalExits.Count > 0; // 復元の確認画面の見出し用（HandlePreviousAbnormalExit が一覧を空にするため先に取る）
        if (VcRuntimeLoader.Describe(vcRuntime) is { } vcRuntimeText)
        {
            _logger.Info(vcRuntimeText);
        }
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger.Error("裏の処理で想定外のエラーが発生しました", args.Exception);
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            _logger.Error("想定外のエラーでアプリが終了します", args.ExceptionObject as Exception);

        // 「設定を初期値に戻す」「設定を読み込む」の予約は、設定を読む前に反映する（Issue #183）
        PendingSettingsResult pendingSettings = new PendingSettingsChange(RoamingDataFolder, _logger).ApplyAtStartup(DateTime.Now);
        var settings = new JsonSettingsStore(Path.Combine(RoamingDataFolder, "settings.json"), _logger);
        AppSettings appSettings = settings.Load<AppSettings>(ModeIds.App);

        // 不具合の送信。同意は設定画面で変わるので、送るたびにそのときの値を見る
        _crashReporter = new CrashReporter(
            AppVersion,
            () => (_shell?.AppSettings ?? appSettings).SendCrashReports,
            ReadTodayLog,
            _logger);
        var dispatcher = new WpfUiDispatcher(Dispatcher);
        var bridge = new ShellBridge();
        if (pendingSettings.Message is string pendingMessage)
        {
            bridge.Report(new StatusNotice(pendingMessage, pendingSettings.Succeeded ? StatusKind.Info : StatusKind.Error));
        }

        // OS ごとの部品（音声・MIDI デバイス、音声ファイルの読み書き、ごみ箱など）
        PlatformServices platform = MusicSoftware.Platform.Windows.WindowsPlatform.Create(_logger);

        // OS のメディア操作（メディアキー・音量の表示）とタスクバーのボタン（Issue #172）。プレイヤーが使う
        _smtc = MusicSoftware.Platform.Windows.Media.SmtcMediaSession.TryCreate(_logger);
        var taskbarButtons = new TaskbarMediaButtons();
        var mediaSession = new CompositeMediaSession(
            new IMediaSession[] { (IMediaSession?)_smtc ?? UnsupportedMediaSession.Instance, taskbarButtons },
            ex => _logger.Warn("再生中の曲を Windows に知らせられませんでした", ex));

        // 音声・MIDI デバイス。開けなくてもアプリは起動する
        _audioOutput = platform.AudioOutput;
        _audioOutput.LimiterEnabled = appSettings.OutputLimiter;   // 音割れを防ぐ（Issue #246）
        try
        {
            _audioOutput.Start(appSettings.OutputDeviceId, appSettings.BufferMs, appSettings.OutputMode, appSettings.AsioDriverName);
            if (AudioLatencyText.FallbackMessage(appSettings.OutputMode, _audioOutput.ActiveMode) is string fallback)
            {
                bridge.Report(fallback);
            }
        }
        catch (Exception ex)
        {
            _logger.Error("出力デバイスを開けませんでした", ex);
            bridge.ReportError(
                "出力デバイスを開けませんでした。設定画面で出力デバイスを確認してください",
                action: new StatusAction("設定を開く", () => bridge.Shell?.OpenSettingsCommand.Execute(null)));
        }

        _audioInput = platform.AudioInput;
        _midiInput = platform.MidiInput;
        _midiInput.Open(appSettings.MidiInputDevice);

        // モードへは MIDI コマンドに使ったメッセージを除いて渡す（判定はシェルを作った後でつなぐ）
        _modeMidiInput = new MusicSoftware.Audio.Midi.FilteringMidiInput(_midiInput);

        var playlistSink = new PlaylistSinkProxy(bridge);
        var trackImportSink = new TrackImportSinkProxy();
        var synthFactory = new SynthesizerFactoryProxy();
        // 時間のかかる処理の進み具合（モードが知らせ、シェルがステータスバー・タスクバーに出す、Issue #181）
        var backgroundTasks = new BackgroundTaskList();
        MainWindow? mainWindow = null;
        var context = new ModeContext
        {
            Dispatcher = dispatcher,
            Dialogs = new WpfDialogService(() => mainWindow, _logger),
            Settings = settings,
            Logger = _logger,
            Status = bridge,
            Tasks = backgroundTasks,
            Navigator = bridge,
            AudioOutput = _audioOutput,
            AudioInput = _audioInput,
            MidiInput = _modeMidiInput,
            SynthesizerFactory = synthFactory,
            PlaylistSink = playlistSink,
            ProblemReporter = _crashReporter,
            TrackImportSink = trackImportSink,
            AudioFiles = platform.AudioFiles,
            Mp3Encoder = platform.Mp3Encoder,
            DesktopShell = platform.DesktopShell,
            MediaSession = mediaSession,

            // VST3 の読み込み・画面は UI スレッドで行う決まりのため、UI スレッドで作る
            Vst3Host = new MusicSoftware.Shared.Wpf.Audio.Vst3.WindowsVst3Host(System.Windows.Threading.Dispatcher.CurrentDispatcher),
        };

        IReadOnlyList<IModeViewFactory> factories = ModeCatalog.CreateAll(context, _logger);

        // モード同士の連携：実装しているモードがあれば中継先としてつなぐ
        var instrumentSources = new List<MusicSoftware.Audio.Abstractions.ISynthesizerFactory>();
        foreach (IModeModule module in factories.Select(f => f.Module))
        {
            if (module is IPlaylistSink sink)
            {
                playlistSink.Target = sink;
            }

            if (module is ITrackImportSink trackSink)
            {
                trackImportSink.Target = trackSink;
            }

            if (module is MusicSoftware.Audio.Abstractions.ISynthesizerFactory factory)
            {
                instrumentSources.Add(factory);
            }
        }

        // パート分離の「音の切り出し」などからサンプラーのパッドへ送れるようにする
        context.SamplerImport.Connect(factories.Select(f => f.Module));

        // 録音の「曲のテンポに合わせる」がシーケンサーの曲のテンポを読めるようにする（Issue #178）
        context.SongTempo.Connect(factories.Select(f => f.Module));

        // 同梱の生楽器の音源（GM 音色）を楽器の作成元の最後に足す（ファイルが無い・読めないときは足さない）
        var soundFontBank = new MusicSoftware.Audio.SoundFonts.SoundFontBank(
            System.IO.Path.Combine(AppContext.BaseDirectory, "SoundFonts", "GeneralUser-GS.sf2"));
        if (instrumentSources.Count > 0 && soundFontBank.IsAvailable)
        {
            // 波形は GM の音色を選んだとき・GM を含む曲を開いたときに裏で読む。読み込み中はステータスバーで知らせる
            soundFontBank.ReportLoadingTo(message => dispatcher.Post(() => bridge.Report(message)));
            instrumentSources.Add(new MusicSoftware.Audio.SoundFonts.SoundFontSynthesizerFactory(soundFontBank));
        }
        else if (soundFontBank.LastError is not null)
        {
            _logger.Warn($"生楽器の音源を読み込めません: {soundFontBank.LastError}");
        }

        // 楽器の作成元が複数（シンセとサンプラー）なら、音色の一覧を1つにまとめてシーケンサーへ渡す（先頭のシンセが既定）
        if (instrumentSources.Count > 0)
        {
            synthFactory.Target = instrumentSources.Count == 1
                ? instrumentSources[0]
                : new CombinedSynthesizerFactory(instrumentSources);
        }

        // 更新の系統は設定画面で変えられるので、確認のたびに今の設定を読む（シェルを作る前は安定版）
        ShellViewModel? shellForUpdate = null;
        // 更新して再起動するときは終了処理を通らないので、先に実行中の印を消す（失敗したら書き直す）
        RunMarkerStore runMarker = _runMarker;
        var updater = new UpdateCoordinator(new CleanExitUpdateClient(
            new VelopackUpdateClient(
                _logger,
                () => shellForUpdate?.AppSettings.UpdateChannel ?? UpdateChannel.Stable),
            runMarker.EndCleanly,
            runMarker.Resume));
        var shell = new ShellViewModel(factories.Select(f => f.Module), settings, updater, dispatcher, _logger, AppVersion)
        {
            OutputDeviceName = _audioOutput.DeviceName,
        };
        bridge.Shell = shell;
        shell.UseTasks(backgroundTasks);
        shellForUpdate = shell;
        _modeMidiInput.Filter = shell.MidiShortcuts;
        _audioOutput.DeviceChanged += (_, _) => dispatcher.Post(() => shell.OutputDeviceName = _audioOutput.DeviceName);
        // MIDI 機器の抜き差しを見張り、ステータスバーの表示と信号の印を更新する（Issue #175）
        _midiStatus = MusicSoftware.Audio.Midi.MidiStatusConnector.Connect(_midiInput, shell, dispatcher);

        shell.Initialize();
        _shell = shell;

        // 最後に開いていたモードを実行中の印に書き残す（異常終了のときに添える）
        runMarker.SetMode(shell.CurrentModeId);
        shell.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ShellViewModel.CurrentModeId))
            {
                runMarker.SetMode(shell.CurrentModeId);
            }
        };
        shell.LoadChangelog(ReadEmbeddedChangelog());
        shell.LoadUserGuide(UserGuideResources.Read(typeof(App).Assembly, _logger));
        // スマホからの取り込み（設定で「常に受け付ける」なら起動時に受け付けを始める）
        _phoneImport = MusicSoftware.App.PhoneImport.PhoneImportComponents.Create(
            () => shell.AppSettings,
            () =>
            {
                settings.Save(ModeIds.App, shell.AppSettings);
                settings.Flush();
            },
            factories.Select(f => f.Module),
            playlistSink,
            dispatcher,
            bridge,
            platform.WavConverter,
            _logger);
        _phoneImport.Coordinator.OnStartup();

        var services = new AppServices(_audioOutput, _audioInput, _midiInput, _logger, _phoneImport)
        {
            Feedback = new MusicSoftware.App.Diagnostics.SentryFeedbackSender(_logger),
            ReadLog = ReadTodayLog,
            Dialogs = context.Dialogs,
            DesktopShell = platform.DesktopShell,
        };
        mainWindow = new MainWindow(shell, factories, services);
        MainWindow = mainWindow;
        taskbarButtons.Attach(mainWindow);
        mainWindow.Show();

        // ダブルクリック・起動引数で渡されたファイルを拡張子に合うモードで開く。2つ目に起動したアプリから届いたファイルも同じ
        var fileOpener = new FileOpenRouter(factories.Select(f => f.Module).OfType<IFileOpenTarget>(), bridge, bridge);
        OpenStartupFiles(fileOpener, mainWindow);
        SingleInstance?.StartListeningForRequests(request => Dispatcher.BeginInvoke(() =>
        {
            BringToFront(mainWindow);
            fileOpener.OpenRequest(request);
        }));
        ShowWhatsNew(shell, mainWindow);

        // 自動保存（Issue #104）。前回までの作業の残りは、この起動で書き始める前に探しておく
        var autoSaveStore = new AutoSaveStore(Path.Combine(LocalDataFolder, "autosave"), _logger);
        _autoSave = new AutoSaveCoordinator(
            factories.Select(f => f.Module).OfType<IAutoSaveSource>(),
            autoSaveStore,
            ProcessIdentity.Current,
            DateTime.UtcNow,
            _logger);
        _recoveryItems = autoSaveStore.FindRecoverable(ProcessIdentity.IsAlive);

        // 送信の同意 → 前回の異常終了の送信・案内 → 前回の作業の復元 の順に出す
        AskCrashReportConsent(shell, mainWindow);
        StartAutoSave(shell);
        ShowWelcome(shell, mainWindow);

        // 起動の邪魔をしないよう、更新の確認は裏で行う
        _ = shell.CheckForUpdateAsync(manual: false);
    }

    /// <summary>起動時に渡されたファイルを、メイン画面が出たあと（ようこそ画面などより先）に開く。</summary>
    private void OpenStartupFiles(FileOpenRouter fileOpener, Window owner)
    {
        if (StartupRequest.Files.Count == 0)
        {
            return;
        }

        string mode = StartupRequest.ModeId is { } id ? $"、モード {id}" : string.Empty;
        _logger.Info($"起動時に渡されたファイルを開きます（{StartupRequest.Files.Count} 件{mode}）");
        owner.Dispatcher.BeginInvoke(() => fileOpener.OpenRequest(StartupRequest), DispatcherPriority.Loaded);
    }

    /// <summary>メイン画面を前に出す（最小化していれば元に戻す）。</summary>
    private static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();

        // ほかのアプリが前にあっても確実に前に出すため、一瞬だけ最前面にする
        window.Topmost = true;
        window.Topmost = false;
        window.Focus();
    }

    /// <summary>アプリに埋め込んだ CHANGELOG.md を読む。読めなければ null。</summary>
    private string? ReadEmbeddedChangelog()
    {
        try
        {
            using Stream? stream = typeof(App).Assembly.GetManifestResourceStream("CHANGELOG.md");
            if (stream is null)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex)
        {
            _logger.Warn("更新履歴を読めませんでした", ex);
            return null;
        }
    }

    /// <summary>初めての起動なら、送信の同意のあとに機能ツアーで案内してから「ようこそ」画面を出す（出したことを記録し、次からは出さない）。</summary>
    private void ShowWelcome(ShellViewModel shell, MainWindow owner)
    {
        if (!shell.NeedsWelcome)
        {
            return;
        }

        owner.Dispatcher.BeginInvoke(
            async () =>
            {
                // 初めての起動：機能ツアーで一通り案内してから、何から始めるかを選んでもらう
                shell.MarkWelcomeShown();
                await owner.RunTourAsync();

                new WelcomeWindow(shell) { Owner = owner }.ShowDialog();
            },
            DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// 前回までの起動で保存していない作業が残っていれば、復元するかを聞く（Issue #104。送信の同意・異常終了の扱いのあとに呼ぶ）。
    /// 前回が異常終了だったか（Issue #105）は同じ画面の見出しに出し、送信に同意していないときの案内もこの画面にまとめる。
    /// </summary>
    private void OfferRecovery(ShellViewModel shell, MainWindow owner)
    {
        IReadOnlyList<RecoveryItem> items = _recoveryItems;
        _recoveryItems = Array.Empty<RecoveryItem>();
        if (items.Count == 0 || _autoSave is null)
        {
            return;
        }

        var viewModel = new RecoveryViewModel(items, _previousRunCrashed, _crashGuideInRecovery, owner.CanSendFeedback);
        var window = new RecoveryWindow(viewModel) { Owner = owner };
        window.ShowDialog();
        RecoveryOutcome outcome = _autoSave.Resolve(window.Choice, items);
        _logger.Info($"前回の作業の復元: {window.Choice}（{items.Count} 件、復元 {outcome.RestoredSourceIds.Count} 件）");
        if (outcome.RestoredSourceIds.Count > 0)
        {
            shell.SwitchTo(outcome.RestoredSourceIds[0]);
        }

        if (outcome.FailedNames.Count > 0)
        {
            MessageBox.Show(
                owner,
                $"次の作業を復元できませんでした：{string.Join("、", outcome.FailedNames)}\n\nコピーは残してあるので、次の起動でもう一度お聞きします。",
                "前回の作業の復元",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        if (viewModel.OpenFeedbackAfterClose)
        {
            owner.OpenFeedback();
        }
    }

    /// <summary>保存していない作業の自動保存を始める。間隔は設定画面で変わるので、確かめるたびに今の設定を読む。</summary>
    private void StartAutoSave(ShellViewModel shell)
    {
        _autoSaveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = AutoSaveCheckPeriod };
        _autoSaveTimer.Tick += (_, _) => _autoSave?.Tick(DateTime.UtcNow, shell.AppSettings.AutoSaveMinutes);
        _autoSaveTimer.Start();
    }

    /// <summary>今日のログを読む（書き込み中でも読めるように共有して開く）。読めなければ null。</summary>
    private string? ReadTodayLog()
    {
        if (_logger is not FileLogger fileLogger)
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(fileLogger.CurrentFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// まだ聞いていなければ、不具合の情報を作成者へ送るかを聞く（初回だけ）。
    /// そのあとで、前回の異常終了を送るか案内する（同意の答えを使うため、この順にする）。
    /// </summary>
    private void AskCrashReportConsent(ShellViewModel shell, MainWindow owner)
    {
        if (!shell.NeedsCrashReportConsent)
        {
            if (_previousAbnormalExits.Count > 0 || _recoveryItems.Count > 0)
            {
                owner.Dispatcher.BeginInvoke(
                    () =>
                    {
                        HandlePreviousAbnormalExit(shell, owner);
                        OfferRecovery(shell, owner);
                    },
                    DispatcherPriority.ApplicationIdle);
            }

            return;
        }

        owner.Dispatcher.BeginInvoke(
            () =>
            {
                MessageBoxResult answer = MessageBox.Show(
                    owner,
                    "アプリで不具合やクラッシュが起きたとき、その情報を作成者に自動で送ってもよいですか？\n\n"
                    + "送るもの：エラーの内容、アプリと Windows の版、直前のログ（50行まで）\n"
                    + "YouTube の取り込みに失敗したときは、そのリンクと取り込みの記録も送ります\n"
                    + "送らないもの：ユーザー名、PC 名、IP アドレス、ファイルの名前と場所（拡張子だけ残します）\n\n"
                    + "あとから「ツール > 設定」でいつでも変えられます。",
                    "不具合の情報の送信",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    MessageBoxResult.No);
                shell.SetCrashReportConsent(answer == MessageBoxResult.Yes);
                HandlePreviousAbnormalExit(shell, owner);
                OfferRecovery(shell, owner);
            },
            DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// 前回の異常終了を扱う（Issue #105）。送信に同意していれば、前回のログ（伏せ字済み）と最後のモードを裏で送ってステータスバーで知らせる。
    /// 同意していなければ、意見・要望から知らせるよう案内する。
    /// </summary>
    private void HandlePreviousAbnormalExit(ShellViewModel shell, MainWindow owner)
    {
        IReadOnlyList<RunMarker> exits = _previousAbnormalExits;
        _previousAbnormalExits = Array.Empty<RunMarker>();
        bool? consented = shell.AppSettings.SendCrashReports;
        switch (AbnormalExitPolicy.Decide(exits.Count, consented))
        {
            case AbnormalExitAction.Reported:
                // 送信は待ち時間があるので裏で行う
                IProblemReporter reporter = (IProblemReporter?)_crashReporter ?? NullProblemReporter.Instance;
                DateTime startedLocal = _startedLocal;
                _ = Task.Run(() => AbnormalExitPolicy.Handle(
                    exits,
                    consented,
                    reporter,
                    date => LogFiles.ReadShared(LogFiles.PathFor(AppPaths.Current.Logs, date)),
                    startedLocal,
                    AppVersion));
                shell.Report(AbnormalExitPolicy.ReportedStatus);
                break;
            case AbnormalExitAction.Guide:
                if (_recoveryItems.Count > 0)
                {
                    // このあと出す「前回の作業の復元」の画面に案内をまとめる（Issue #104）
                    _crashGuideInRecovery = true;
                }
                else if (owner.CanSendFeedback)
                {
                    MessageBoxResult open = MessageBox.Show(
                        owner,
                        AbnormalExitPolicy.GuideMessage,
                        AbnormalExitPolicy.GuideTitle,
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information,
                        MessageBoxResult.No);
                    if (open == MessageBoxResult.Yes)
                    {
                        owner.OpenFeedback();
                    }
                }
                else
                {
                    MessageBox.Show(owner, AbnormalExitPolicy.GuideMessageWithoutFeedback, AbnormalExitPolicy.GuideTitle, MessageBoxButton.OK, MessageBoxImage.Information);
                }

                break;
        }
    }

    /// <summary>
    /// 更新して最初の起動なら、メイン画面が出たあとに前に見た版から今の版までの変更点を見せ、
    /// 閉じたらその版で追加・変更された場所を新機能ツアーで案内する。
    /// </summary>
    private void ShowWhatsNew(ShellViewModel shell, MainWindow owner)
    {
        try
        {
            IReadOnlyList<ChangelogEntry> entries = shell.TakeWhatsNew();
            owner.Dispatcher.BeginInvoke(
                () =>
                {
                    if (entries.Count > 0)
                    {
                        new ChangelogWindow("新しいバージョンの変更点", entries) { Owner = owner }.ShowDialog();
                    }

                    try
                    {
                        IReadOnlyList<TourStep> tour = shell.TakeWhatsNewTour();
                        if (tour.Count > 0)
                        {
                            _ = owner.RunTourAsync(tour);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn("新機能ツアーの表示に失敗しました", ex);
                    }
                },
                DispatcherPriority.ApplicationIdle);
        }
        catch (Exception ex)
        {
            _logger.Warn("変更点の表示に失敗しました", ex);
        }
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        // 正常に終了したので、この起動で書いた自動保存のコピーは要らない（Issue #104）
        _autoSaveTimer?.Stop();
        _autoSave?.CompleteCleanExit();
        _phoneImport?.Dispose();
        _midiStatus?.Dispose();
        _smtc?.Dispose();
        _modeMidiInput?.Dispose();
        _midiInput?.Dispose();
        _audioInput?.Dispose();
        _audioOutput?.Dispose();
        _logger.Info("終了しました");
        _runMarker?.EndCleanly();   // 正常に終了したので実行中の印を消す
        _crashReporter?.Dispose();
        base.OnExit(e);
    }

    private static IAppLogger CreateLogger()
    {
        try
        {
            return new FileLogger(AppPaths.Current.Logs);
        }
        catch (Exception)
        {
            // ログのフォルダが作れない場合でも起動は続ける
            return NullLogger.Instance;
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger.Error("想定外のエラーが発生しました", e.Exception);
        _crashReporter?.Capture(e.Exception);
        MessageBox.Show(
            $"想定外のエラーが発生しました。\n\n{e.Exception.Message}\n\n詳しい内容はログに記録しました。\n{AppPaths.Current.Logs}",
            "エラー",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}

/// <summary>メイン画面が設定画面などで使うデバイス類。</summary>
/// <param name="AudioOutput">出力</param>
/// <param name="AudioInput">入力</param>
/// <param name="MidiInput">MIDI 入力</param>
/// <param name="Logger">ログ</param>
public sealed record AppServices(
    IAudioOutputDevice AudioOutput,
    IAudioInputDevice AudioInput,
    IMidiInputDevice MidiInput,
    IAppLogger Logger,
    MusicSoftware.App.PhoneImport.PhoneImportComponents PhoneImport)
{
    /// <summary>意見の送り先（null なら「意見・要望を送る」を出さない。画面プレビューのテストなど）</summary>
    public MusicSoftware.Core.Feedback.IFeedbackSender? Feedback { get; init; }

    /// <summary>終了時に保存していない変更をまとめて確認するダイアログ（null なら各モードが順に確認する。画面プレビューのテストなど）</summary>
    public MusicSoftware.Core.Services.IDialogService? Dialogs { get; init; }

    /// <summary>今日のログを読む（意見に添える。読めなければ null）</summary>
    public Func<string?> ReadLog { get; init; } = () => null;

    /// <summary>フォルダを開いて見せる（「データと容量」の画面で使う）</summary>
    public IDesktopShell DesktopShell { get; init; } = UnsupportedDesktopShell.Instance;

    /// <summary>この起動で送った意見の数</summary>
    public MusicSoftware.Core.Feedback.FeedbackSession FeedbackSession { get; } = new();
}
