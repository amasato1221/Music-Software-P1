using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.App.Diagnostics;
using MusicSoftware.App.Update;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Core.Util;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.App.Avalonia;

/// <summary>
/// アプリ本体（Avalonia 版）。共通サービスを組み立て（<see cref="AppHost"/>）、メイン画面を表示する。
/// </summary>
[ExcludeFromCodeCoverage(Justification = "本物のデバイス・Sentry・Velopack をつなぐ起動処理。組み立ては AppHost、画面は MainWindow のテストで確かめる")]
public partial class App : Application
{
    private IAppLogger _logger = NullLogger.Instance;
    private CrashReporter? _crashReporter;
    private AppHost? _host;
    private RunMarkerStore? _runMarker;
    private IReadOnlyList<RunMarker> _previousAbnormalExits = Array.Empty<RunMarker>();
    private DateTime _startedLocal;

    /// <summary>画面の準備ができる前に届いた開くファイル（起動引数・Mac の「ファイルを開く」の知らせ）</summary>
    private readonly MusicSoftware.Core.FileOpen.FileOpenQueue _fileQueue = new();

    /// <summary>起動引数の「--mode」で指定された開くモード（最初に開くファイルにだけ使う。Mac では起動中のアプリへは届かない）</summary>
    private string? _startupModeId;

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
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        // Mac で書類をダブルクリック・アイコンへドロップしたときの知らせ（起動と同時に届くこともあるので先につなぐ）
        if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
        {
            activatable.Activated += OnActivated;
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MusicSoftware.Core.FileOpen.LaunchRequest request = MusicSoftware.Core.FileOpen.LaunchArguments.Parse(desktop.Args);
            _startupModeId = request.ModeId;
            _fileQueue.Enqueue(request.Files);
            Startup(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void Startup(IClassicDesktopStyleApplicationLifetime desktop)
    {
        // Windows では同梱の Visual C++ ランタイムを最初に読み込む（ほかのソフトの古い版で AI が落ちるのを防ぐ。VcRuntimeLoader）
        IReadOnlyList<VcRuntimePreloadEntry> vcRuntime = VcRuntimeLoader.PreloadFromAppFolder();

        // 前回の起動のログと分けるため、ログを書き始める前の時刻を今回の起動の時刻とする
        _startedLocal = DateTime.Now;
        _logger = AppFiles.CreateLogger();
        _logger.Info($"起動しました（バージョン {AppVersion}、Avalonia 版）");

        // 実行中の印を書き、前回の起動の印が残っていれば異常終了として覚えておく（Issue #105。知らせるのは同意の確認の後）
        var runMarker = new RunMarkerStore(Path.Combine(AppPaths.Current.LocalData, "run"), _logger);
        _runMarker = runMarker;
        _previousAbnormalExits = runMarker.Begin(Environment.ProcessId, ProcessLiveness.CurrentStartUtc(), AppVersion);
        if (VcRuntimeLoader.Describe(vcRuntime) is { } vcRuntimeText)
        {
            _logger.Info(vcRuntimeText);
        }
        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger.Error("裏の処理で想定外のエラーが発生しました", args.Exception);
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            _logger.Error("想定外のエラーでアプリが終了します", args.ExceptionObject as Exception);

        // 「設定を初期値に戻す」「設定を読み込む」の予約は、設定を読む前に反映する（Issue #183）
        PendingSettingsResult pendingSettings = new PendingSettingsChange(AppPaths.Current.RoamingData, _logger).ApplyAtStartup(DateTime.Now);
        var settings = new JsonSettingsStore(Path.Combine(AppPaths.Current.RoamingData, "settings.json"), _logger);
        AppSettings startSettings = settings.Load<AppSettings>(ModeIds.App);

        // 不具合の送信。同意は設定画面で変わるので、送るたびにそのときの値を見る
        _crashReporter = new CrashReporter(
            AppVersion,
            () => (_host?.Shell.AppSettings ?? startSettings).SendCrashReports,
            () => AppFiles.ReadTodayLog(_logger),
            _logger);

        MainWindow? mainWindow = null;
        _host = AppHost.Start(new AppHostOptions
        {
            Logger = _logger,
            Settings = settings,
            Platform = PlatformFactory.Create(_logger),
            Dispatcher = AvaloniaUiDispatcher.UIThread,
            Dialogs = new AvaloniaDialogService(() => mainWindow, _logger),
            Problems = _crashReporter,
            // 更新して再起動するときは終了処理を通らないので、先に実行中の印を消す（失敗したら書き直す）
            CreateUpdateClient = channel => new CleanExitUpdateClient(new VelopackUpdateClient(_logger, channel), runMarker.EndCleanly, runMarker.Resume),
            AppVersion = AppVersion,
            Changelog = AppFiles.ReadEmbeddedChangelog(typeof(App).Assembly, _logger),
            StartupMessage = pendingSettings.Message is string pendingMessage
                ? new MusicSoftware.Core.Services.StatusNotice(pendingMessage, pendingSettings.Succeeded ? MusicSoftware.Core.Services.StatusKind.Info : MusicSoftware.Core.Services.StatusKind.Error)
                : null,
            UserGuide = UserGuideResources.Read(typeof(App).Assembly, _logger),
            Feedback = new SentryFeedbackSender(_logger),
            ReadLog = () => AppFiles.ReadTodayLog(_logger),
        });

        // 最後に開いていたモードを実行中の印に書き残す（異常終了のときに添える）
        ShellViewModel shell = _host.Shell;
        runMarker.SetMode(shell.CurrentModeId);
        shell.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ShellViewModel.CurrentModeId))
            {
                runMarker.SetMode(shell.CurrentModeId);
            }
        };

        mainWindow = new MainWindow(_host.Shell, _host.Factories, _host.Services, settings);
        desktop.MainWindow = mainWindow;
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        desktop.Exit += (_, _) => OnExit();
        mainWindow.Opened += async (_, _) =>
        {
            // 渡されたファイルを開いてから、ようこそ画面などを出す。以後に届いたファイルはすぐ開いて画面を前に出す
            AppHost host = _host;
            _fileQueue.Attach(files =>
            {
                mainWindow.Activate();
                string? modeId = _startupModeId;
                _startupModeId = null;
                host.FileOpener.Open(files, modeId);
            });
            await mainWindow.ShowWhatsNewAsync();
            await mainWindow.AskCrashReportConsentAsync();
            await HandlePreviousAbnormalExitAsync(shell, mainWindow);
            await mainWindow.ShowWelcomeOnStartupAsync();
        };

        // 起動の邪魔をしないよう、更新の確認は裏で行う
        _ = _host.Shell.CheckForUpdateAsync(manual: false);
    }

    /// <summary>
    /// 前回の異常終了を扱う（Issue #105）。送信に同意していれば、前回のログ（伏せ字済み）と最後のモードを裏で送ってステータスバーで知らせる。
    /// 同意していなければ、意見・要望から知らせるよう案内する。
    /// </summary>
    private async Task HandlePreviousAbnormalExitAsync(ShellViewModel shell, MainWindow owner)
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
                if (_host?.Services.Feedback is not null)
                {
                    if (await MessageWindow.ShowAsync(owner, AbnormalExitPolicy.GuideTitle, AbnormalExitPolicy.GuideMessage, MessageKind.Question))
                    {
                        await owner.OpenFeedbackAsync();
                    }
                }
                else
                {
                    await MessageWindow.ShowAsync(owner, AbnormalExitPolicy.GuideTitle, AbnormalExitPolicy.GuideMessageWithoutFeedback, MessageKind.Information);
                }

                break;
        }
    }

    /// <summary>「ファイルを開く」の知らせ（Mac）。画面のスレッドで受け付ける。</summary>
    private void OnActivated(object? sender, ActivatedEventArgs e)
    {
        if (e is not FileActivatedEventArgs { Kind: ActivationKind.File } fileArgs)
        {
            return;
        }

        string[] files = fileArgs.Files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();
        Dispatcher.UIThread.Post(() => _fileQueue.Enqueue(files));
    }

    private void OnExit()
    {
        _host?.Dispose();
        _logger.Info("終了しました");
        _runMarker?.EndCleanly();   // 正常に終了したので実行中の印を消す
        _crashReporter?.Dispose();
    }

    private void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger.Error("想定外のエラーが発生しました", e.Exception);
        _crashReporter?.Capture(e.Exception);
        _ = MessageWindow.ShowAsync(
            (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow,
            "エラー",
            $"想定外のエラーが発生しました。\n\n{e.Exception.Message}\n\n詳しい内容はログに記録しました。\n{AppPaths.Current.Logs}",
            MessageKind.Error);
        e.Handled = true;
    }
}
