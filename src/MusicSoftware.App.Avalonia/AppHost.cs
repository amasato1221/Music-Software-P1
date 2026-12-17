using MusicSoftware.App.PhoneImport;
using MusicSoftware.App.Services;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Audio.SoundFonts;
using MusicSoftware.Audio.Synthesis;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Feedback;
using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.App.Avalonia;

/// <summary>起動時に組み立てるときの材料。</summary>
internal sealed class AppHostOptions
{
    /// <summary>ログ</summary>
    public required IAppLogger Logger { get; init; }

    /// <summary>設定の保存先</summary>
    public required ISettingsStore Settings { get; init; }

    /// <summary>OS ごとの部品</summary>
    public required PlatformServices Platform { get; init; }

    /// <summary>画面のスレッド</summary>
    public required IUiDispatcher Dispatcher { get; init; }

    /// <summary>ファイル選択・確認のダイアログ</summary>
    public required IDialogService Dialogs { get; init; }

    /// <summary>不具合の送信</summary>
    public required IProblemReporter Problems { get; init; }

    /// <summary>更新の確認（受け取る版を読む関数を受け取って作る）</summary>
    public required Func<Func<UpdateChannel>, IUpdateClient> CreateUpdateClient { get; init; }

    /// <summary>アプリのバージョン</summary>
    public required string AppVersion { get; init; }

    /// <summary>更新履歴（CHANGELOG.md の中身。読めなければ null）</summary>
    public string? Changelog { get; init; }

    /// <summary>起動したときにステータスバーへ出すお知らせ（設定を初期値に戻した、など。なければ null）</summary>
    public StatusNotice? StartupMessage { get; init; }

    /// <summary>使い方の手引き（docs/使い方/*.md の中身、名前の順）</summary>
    public IReadOnlyList<string> UserGuide { get; init; } = Array.Empty<string>();

    /// <summary>同梱の生楽器の音源（GeneralUser GS）の場所</summary>
    public string SoundFontPath { get; init; } = Path.Combine(AppContext.BaseDirectory, "SoundFonts", "GeneralUser-GS.sf2");

    /// <summary>VST3 の読み込み（Avalonia 版はまだ使えない）</summary>
    public IVst3Host Vst3Host { get; init; } = UnsupportedVst3Host.Instance;

    /// <summary>モードを作る（既定は <see cref="ModeCatalog.CreateAll"/>）</summary>
    public Func<ModeContext, IAppLogger, IReadOnlyList<IModeViewFactory>> CreateModes { get; init; } = ModeCatalog.CreateAll;

    /// <summary>意見の送り先（null なら「意見・要望を送る」を出さない）</summary>
    public IFeedbackSender? Feedback { get; init; }

    /// <summary>今日のログを読む</summary>
    public Func<string?> ReadLog { get; init; } = () => null;
}

/// <summary>
/// 共通サービスを組み立て、全モードとシェルを作る（WPF 版の App.OnStartup と同じ流れ）。画面はまだ作らない。
/// </summary>
internal sealed class AppHost : IDisposable
{
    private readonly FilteringMidiInput _modeMidiInput;
    private IDisposable? _midiStatus;
    private bool _disposed;

    private AppHost(ShellViewModel shell, IReadOnlyList<IModeViewFactory> factories, AppServices services, FilteringMidiInput modeMidiInput, FileOpenRouter fileOpener)
    {
        Shell = shell;
        Factories = factories;
        Services = services;
        _modeMidiInput = modeMidiInput;
        FileOpener = fileOpener;
    }

    /// <summary>シェル</summary>
    public ShellViewModel Shell { get; }

    /// <summary>全モード（並びは登録順）</summary>
    public IReadOnlyList<IModeViewFactory> Factories { get; }

    /// <summary>メイン画面が使うデバイス類</summary>
    public AppServices Services { get; }

    /// <summary>ダブルクリック・起動引数・「ファイルを開く」の知らせで渡されたファイルを、拡張子に合うモードで開く</summary>
    public FileOpenRouter FileOpener { get; }

    /// <summary>組み立てる。デバイスを開けなくても起動は続ける（ステータスバーで知らせる）。</summary>
    public static AppHost Start(AppHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        IAppLogger logger = options.Logger;
        ISettingsStore settings = options.Settings;
        PlatformServices platform = options.Platform;
        AppSettings appSettings = settings.Load<AppSettings>(ModeIds.App);
        var bridge = new ShellBridge();
        if (options.StartupMessage is StatusNotice startupMessage)
        {
            bridge.Report(startupMessage);
        }

        // 音声・MIDI デバイス。開けなくてもアプリは起動する
        IAudioOutputDevice audioOutput = platform.AudioOutput;
        audioOutput.LimiterEnabled = appSettings.OutputLimiter;   // 音割れを防ぐ（Issue #246）
        try
        {
            audioOutput.Start(appSettings.OutputDeviceId, appSettings.BufferMs, appSettings.OutputMode, appSettings.AsioDriverName);
            if (AudioLatencyText.FallbackMessage(appSettings.OutputMode, audioOutput.ActiveMode) is string fallback)
            {
                bridge.Report(fallback);
            }
        }
        catch (Exception ex)
        {
            logger.Error("出力デバイスを開けませんでした", ex);
            bridge.ReportError(
                "出力デバイスを開けませんでした。設定画面で出力デバイスを確認してください",
                action: new StatusAction("設定を開く", () => bridge.Shell?.OpenSettingsCommand.Execute(null)));
        }

        IMidiInputDevice midiInput = platform.MidiInput;
        midiInput.Open(appSettings.MidiInputDevice);

        // モードへは MIDI コマンドに使ったメッセージを除いて渡す（判定はシェルを作った後でつなぐ）
        var modeMidiInput = new FilteringMidiInput(midiInput);
        var playlistSink = new PlaylistSinkProxy(bridge);
        var trackImportSink = new TrackImportSinkProxy();
        var synthFactory = new SynthesizerFactoryProxy();
        // 時間のかかる処理の進み具合（モードが知らせ、シェルがステータスバー・タスクバーに出す、Issue #181）
        var backgroundTasks = new BackgroundTaskList();
        var context = new ModeContext
        {
            Dispatcher = options.Dispatcher,
            Dialogs = options.Dialogs,
            Settings = settings,
            Logger = logger,
            Status = bridge,
            Tasks = backgroundTasks,
            Navigator = bridge,
            AudioOutput = audioOutput,
            AudioInput = platform.AudioInput,
            MidiInput = modeMidiInput,
            SynthesizerFactory = synthFactory,
            PlaylistSink = playlistSink,
            ProblemReporter = options.Problems,
            TrackImportSink = trackImportSink,
            AudioFiles = platform.AudioFiles,
            Mp3Encoder = platform.Mp3Encoder,
            DesktopShell = platform.DesktopShell,
            MediaSession = platform.MediaSession,
            Vst3Host = options.Vst3Host,
        };

        IReadOnlyList<IModeViewFactory> factories = options.CreateModes(context, logger);
        ConnectModes(
            factories, playlistSink, trackImportSink, synthFactory, options.SoundFontPath, logger,
            message => options.Dispatcher.Post(() => bridge.Report(message)));
        context.SamplerImport.Connect(factories.Select(f => f.Module));

        // 録音の「曲のテンポに合わせる」がシーケンサーの曲のテンポを読めるようにする（Issue #178）
        context.SongTempo.Connect(factories.Select(f => f.Module));

        // 更新の系統は設定画面で変えられるので、確認のたびに今の設定を読む（シェルを作る前は安定版）
        ShellViewModel? shellForUpdate = null;
        var updater = new UpdateCoordinator(options.CreateUpdateClient(() => shellForUpdate?.AppSettings.UpdateChannel ?? UpdateChannel.Stable));
        var shell = new ShellViewModel(factories.Select(f => f.Module), settings, updater, options.Dispatcher, logger, options.AppVersion)
        {
            OutputDeviceName = audioOutput.DeviceName,
        };
        bridge.Shell = shell;
        shell.UseTasks(backgroundTasks);
        shellForUpdate = shell;
        modeMidiInput.Filter = shell.MidiShortcuts;
        audioOutput.DeviceChanged += OnDeviceChanged;

        shell.Initialize();
        shell.LoadChangelog(options.Changelog);
        shell.LoadUserGuide(options.UserGuide);

        // スマホからの取り込み（設定で「常に受け付ける」なら起動時に受け付けを始める）
        PhoneImportComponents phoneImport = PhoneImportComponents.Create(
            () => shell.AppSettings,
            () =>
            {
                settings.Save(ModeIds.App, shell.AppSettings);
                settings.Flush();
            },
            factories.Select(f => f.Module),
            playlistSink,
            options.Dispatcher,
            bridge,
            platform.WavConverter,
            logger);
        phoneImport.Coordinator.OnStartup();

        var services = new AppServices(audioOutput, platform.AudioInput, midiInput, logger, phoneImport)
        {
            Feedback = options.Feedback,
            ReadLog = options.ReadLog,
            Dialogs = options.Dialogs,
            DesktopShell = platform.DesktopShell,
            AppIcon = platform.AppIcon,
        };
        var fileOpener = new FileOpenRouter(factories.Select(f => f.Module).OfType<IFileOpenTarget>(), bridge, bridge);
        return new AppHost(shell, factories, services, modeMidiInput, fileOpener)
        {
            // MIDI 機器の抜き差しを見張り、ステータスバーの表示と信号の印を更新する（Issue #175）
            _midiStatus = MidiStatusConnector.Connect(midiInput, shell, options.Dispatcher),
        };

        // 出力デバイスが変わったら、ステータスバーの名前を画面のスレッドで変える
        void OnDeviceChanged(object? sender, EventArgs e) => options.Dispatcher.Post(() => shell.OutputDeviceName = audioOutput.DeviceName);
    }

    /// <summary>
    /// モード同士をつなぐ（再生リスト・トラックの取り込み先、楽器の作成元）。
    /// 楽器の作成元が複数なら音色の一覧を1つにまとめる（先頭が既定）。同梱の生楽器の音源は読めたときだけ最後に足す。
    /// </summary>
    internal static void ConnectModes(
        IReadOnlyList<IModeViewFactory> factories,
        PlaylistSinkProxy playlistSink,
        TrackImportSinkProxy trackImportSink,
        SynthesizerFactoryProxy synthFactory,
        string soundFontPath,
        IAppLogger logger,
        Action<string>? reportStatus = null)
    {
        var instrumentSources = new List<ISynthesizerFactory>();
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

            if (module is ISynthesizerFactory factory)
            {
                instrumentSources.Add(factory);
            }
        }

        var soundFontBank = new SoundFontBank(soundFontPath);
        if (instrumentSources.Count > 0 && soundFontBank.IsAvailable)
        {
            // 波形は GM の音色を選んだとき・GM を含む曲を開いたときに裏で読む。読み込み中はステータスバーで知らせる
            if (reportStatus is not null)
            {
                soundFontBank.ReportLoadingTo(reportStatus);
            }

            instrumentSources.Add(new SoundFontSynthesizerFactory(soundFontBank));
        }
        else if (soundFontBank.LastError is not null)
        {
            logger.Warn($"生楽器の音源を読み込めません: {soundFontBank.LastError}");
        }

        if (instrumentSources.Count > 0)
        {
            synthFactory.Target = instrumentSources.Count == 1
                ? instrumentSources[0]
                : new CombinedSynthesizerFactory(instrumentSources);
        }
    }

    /// <summary>デバイスとスマホからの取り込みを閉じる（WPF 版の OnExit と同じ順）。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Services.PhoneImport.Dispose();
        _midiStatus?.Dispose();
        _modeMidiInput.Dispose();
        Services.MidiInput.Dispose();
        Services.AudioInput.Dispose();
        Services.AudioOutput.Dispose();
    }
}
