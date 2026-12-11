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
    private MusicSoftware.App.PhoneImport.PhoneImportComponents? _phoneImport;
    private AutoSaveCoordinator? _autoSave;
    private DispatcherTimer? _autoSaveTimer;

    /// <summary>自動保存の間隔を確かめる周期（実際の間隔は設定の分数。AutoSaveCoordinator.Tick）</summary>
    private static readonly TimeSpan AutoSaveCheckPeriod = TimeSpan.FromSeconds(15);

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

        _logger = CreateLogger();
        _logger.Info($"起動しました（バージョン {AppVersion}）");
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

        // OS ごとの部品（音声・MIDI デバイス、音声ファイルの読み書き、ごみ箱など）
        PlatformServices platform = MusicSoftware.Platform.Windows.WindowsPlatform.Create(_logger);

        // 音声・MIDI デバイス。開けなくてもアプリは起動する
        _audioOutput = platform.AudioOutput;
        try
        {
            _audioOutput.Start(appSettings.OutputDeviceId, appSettings.BufferMs);
        }
        catch (Exception ex)
        {
            _logger.Error("出力デバイスを開けませんでした", ex);
            bridge.Report("出力デバイスを開けませんでした。設定画面で出力デバイスを確認してください");
        }

        _audioInput = platform.AudioInput;
        _midiInput = platform.MidiInput;
        _midiInput.Open(appSettings.MidiInputDevice);

        // モードへは MIDI コマンドに使ったメッセージを除いて渡す（判定はシェルを作った後でつなぐ）
        _modeMidiInput = new MusicSoftware.Audio.Midi.FilteringMidiInput(_midiInput);

        var playlistSink = new PlaylistSinkProxy(bridge);
        var trackImportSink = new TrackImportSinkProxy();
        var synthFactory = new SynthesizerFactoryProxy();
        MainWindow? mainWindow = null;
        var context = new ModeContext
        {
            Dispatcher = dispatcher,
            Dialogs = new WpfDialogService(() => mainWindow),
            Settings = settings,
            Logger = _logger,
            Status = bridge,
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

        // 同梱の生楽器の音源（GM 音色）を楽器の作成元の最後に足す（ファイルが無い・読めないときは足さない）
        var soundFontBank = new MusicSoftware.Audio.SoundFonts.SoundFontBank(
            System.IO.Path.Combine(AppContext.BaseDirectory, "SoundFonts", "GeneralUser-GS.sf2"));
        if (instrumentSources.Count > 0 && soundFontBank.IsAvailable)
        {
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
        var updater = new UpdateCoordinator(new VelopackUpdateClient(
            _logger,
            () => shellForUpdate?.AppSettings.UpdateChannel ?? UpdateChannel.Stable));
        var shell = new ShellViewModel(factories.Select(f => f.Module), settings, updater, dispatcher, _logger, AppVersion)
        {
            OutputDeviceName = _audioOutput.DeviceName,
        };
        bridge.Shell = shell;
        shellForUpdate = shell;
        _modeMidiInput.Filter = shell.MidiShortcuts;
        _audioOutput.DeviceChanged += (_, _) => dispatcher.Post(() => shell.OutputDeviceName = _audioOutput.DeviceName);

        shell.Initialize();
        _shell = shell;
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
        };
        mainWindow = new MainWindow(shell, factories, services);
        MainWindow = mainWindow;
        mainWindow.Show();
        ShowWhatsNew(shell, mainWindow);
        AskCrashReportConsent(shell, mainWindow);

        // 自動保存（Issue #104）。前回の作業が残っていれば復元するかを聞いてから、自動保存を始める
        var autoSaveStore = new AutoSaveStore(Path.Combine(LocalDataFolder, "autosave"), _logger);
        _autoSave = new AutoSaveCoordinator(
            factories.Select(f => f.Module).OfType<IAutoSaveSource>(),
            autoSaveStore,
            ProcessIdentity.Current,
            DateTime.UtcNow,
            _logger);
        OfferRecovery(shell, mainWindow, autoSaveStore, previousRunCrashed: false);
        StartAutoSave(shell);
        ShowWelcome(shell, mainWindow);

        // 起動の邪魔をしないよう、更新の確認は裏で行う
        _ = shell.CheckForUpdateAsync(manual: false);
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
    /// 前回までの起動で保存していない作業が残っていれば、復元するかを聞く（Issue #104）。
    /// 前回が異常終了だったか（Issue #105 の検知結果）は同じ画面の見出しに出す。
    /// </summary>
    private void OfferRecovery(ShellViewModel shell, Window owner, AutoSaveStore store, bool previousRunCrashed)
    {
        owner.Dispatcher.BeginInvoke(
            () =>
            {
                IReadOnlyList<RecoveryItem> items = store.FindRecoverable(ProcessIdentity.IsAlive);
                if (items.Count == 0 || _autoSave is null)
                {
                    return;
                }

                var window = new RecoveryWindow(new RecoveryViewModel(items, previousRunCrashed)) { Owner = owner };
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
            },
            DispatcherPriority.ApplicationIdle);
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

    /// <summary>まだ聞いていなければ、不具合の情報を作成者へ送るかを聞く（初回だけ）。</summary>
    private void AskCrashReportConsent(ShellViewModel shell, Window owner)
    {
        if (!shell.NeedsCrashReportConsent)
        {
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
            },
            DispatcherPriority.ApplicationIdle);
    }

    /// <summary>更新して最初の起動なら、メイン画面が出たあとに前に見た版から今の版までの変更点を見せる。</summary>
    private void ShowWhatsNew(ShellViewModel shell, Window owner)
    {
        try
        {
            IReadOnlyList<ChangelogEntry> entries = shell.TakeWhatsNew();
            if (entries.Count > 0)
            {
                owner.Dispatcher.BeginInvoke(
                    () => new ChangelogWindow("新しいバージョンの変更点", entries) { Owner = owner }.ShowDialog(),
                    DispatcherPriority.ApplicationIdle);
            }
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
        _modeMidiInput?.Dispose();
        _midiInput?.Dispose();
        _audioInput?.Dispose();
        _audioOutput?.Dispose();
        _logger.Info("終了しました");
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

    /// <summary>今日のログを読む（意見に添える。読めなければ null）</summary>
    public Func<string?> ReadLog { get; init; } = () => null;

    /// <summary>この起動で送った意見の数</summary>
    public MusicSoftware.Core.Feedback.FeedbackSession FeedbackSession { get; } = new();
}
