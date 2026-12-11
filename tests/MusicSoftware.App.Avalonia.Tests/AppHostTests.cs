using Avalonia.Controls;
using MusicSoftware.App.Avalonia;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Synthesis;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.App.Avalonia.Tests;

public class AppHostTests
{
    /// <summary>リポジトリに同梱している生楽器の音源</summary>
    internal static readonly string SoundFont = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "SoundFonts", "GeneralUser-GS.sf2"));

    [Fact]
    public void 組み立てるとデバイスを開きシェルとモードを作る()
    {
        var rig = new TestRig();
        rig.Settings.Save(ModeIds.App, new AppSettings { OutputDeviceId = "hp", MidiInputDevice = "キーボード" });
        using AppHost host = AppHost.Start(rig.Options());
        Assert.Equal(new string?[] { "hp" }, rig.Output.Started);
        Assert.Equal(new string?[] { "キーボード" }, rig.Midi.Opened);
        Assert.Equal(7, host.Shell.Modes.Count);
        Assert.Equal("スピーカー", host.Shell.OutputDeviceName);
        Assert.Contains(host.Shell.Changelog, e => e.Version == "1.2.3");
        Assert.Same(rig.Output, host.Services.AudioOutput);
        Assert.Same(rig.Input, host.Services.AudioInput);
        Assert.Same(rig.Midi, host.Services.MidiInput);
        Assert.Null(host.Services.Feedback);
        Assert.Equal("ログ", host.Services.ReadLog());
        Assert.NotNull(host.Services.PhoneImport);
        Assert.NotNull(host.Services.FeedbackSession);
    }

    [Fact]
    public void 出力デバイスを開けなくても起動してステータスで知らせる()
    {
        var rig = new TestRig();
        rig.Output.StartError = new InvalidOperationException("開けない");
        using AppHost host = AppHost.Start(rig.Options());
        Assert.Contains("出力デバイスを開けませんでした", host.Shell.StatusMessage);
        Assert.Contains("E 出力デバイスを開けませんでした", rig.Logger.Lines);
    }

    [Fact]
    public void デバイスが変わったら名前を写す()
    {
        var rig = new TestRig();
        using AppHost host = AppHost.Start(rig.Options());
        rig.Output.RaiseChanged("USB");
        Assert.Equal("USB", host.Shell.OutputDeviceName);
    }

    [Fact]
    public void 更新の確認は今の受け取る版を読む()
    {
        var rig = new TestRig();
        Func<UpdateChannel>? channel = null;
        AppHostOptions options = rig.Options();
        options = new AppHostOptions
        {
            Logger = options.Logger,
            Settings = options.Settings,
            Platform = options.Platform,
            Dispatcher = options.Dispatcher,
            Dialogs = options.Dialogs,
            Problems = options.Problems,
            AppVersion = options.AppVersion,
            CreateUpdateClient = c =>
            {
                channel = c;
                Assert.Equal(UpdateChannel.Stable, c()); // シェルを作る前は安定版
                return new FakeUpdateClient();
            },
        };
        using AppHost host = AppHost.Start(options);
        host.Shell.ApplySettings(new AppSettings { UpdateChannel = UpdateChannel.Developer });
        Assert.Equal(UpdateChannel.Developer, channel!());
        Assert.Null(options.Changelog);
        Assert.Null(options.Feedback);
        Assert.Null(options.ReadLog());
        Assert.EndsWith("GeneralUser-GS.sf2", options.SoundFontPath);
    }

    [Fact]
    public void 閉じるとデバイスを閉じ二度目は何もしない()
    {
        var rig = new TestRig();
        AppHost host = AppHost.Start(rig.Options());
        host.Dispose();
        host.Dispose();
        Assert.True(rig.Output.Disposed);
        Assert.True(rig.Input.Disposed);
        Assert.True(rig.Midi.Disposed);
    }

    [Fact]
    public void 材料なしでは組み立てない() => Assert.Throws<ArgumentNullException>(() => AppHost.Start(null!));

    // ---- モード同士のつなぎ方（ConnectModes） ----

    [Fact]
    public void 中継先と楽器を持つモードがなければつながない()
    {
        var proxies = new Proxies();
        var logger = new ListLogger();
        AppHost.ConnectModes(Factories(new PlainModule("a")), proxies.Playlist, proxies.Tracks, proxies.Synth, SoundFont, logger);
        Assert.Null(proxies.Playlist.Target);
        Assert.Null(proxies.Tracks.Target);
        Assert.Null(proxies.Synth.Target);
        Assert.Empty(logger.Lines);
    }

    [Fact]
    public void 楽器の作成元が一つで音源がなければそのまま使う()
    {
        var proxies = new Proxies();
        var logger = new ListLogger();
        var synth = new SinkModule("s");
        AppHost.ConnectModes(Factories(synth), proxies.Playlist, proxies.Tracks, proxies.Synth, Path.Combine(Path.GetTempPath(), "ない.sf2"), logger);
        Assert.Same(synth, proxies.Playlist.Target);
        Assert.Same(synth, proxies.Tracks.Target);
        Assert.Same(synth, proxies.Synth.Target);
        Assert.Contains(logger.Lines, l => l.StartsWith("W 生楽器の音源を読み込めません", StringComparison.Ordinal));
    }

    [Fact]
    public void 楽器の作成元と音源があればまとめる()
    {
        var proxies = new Proxies();
        AppHost.ConnectModes(Factories(new SinkModule("s")), proxies.Playlist, proxies.Tracks, proxies.Synth, SoundFont, new ListLogger());
        Assert.IsType<CombinedSynthesizerFactory>(proxies.Synth.Target);
    }

    [Fact]
    public void 生楽器の音源の読み込み中と読み込み後をステータスバー向けに知らせる()
    {
        var proxies = new Proxies();
        var messages = new List<string>();
        using var loaded = new ManualResetEventSlim(false);
        AppHost.ConnectModes(
            Factories(new InstrumentModule("i")), proxies.Playlist, proxies.Tracks, proxies.Synth, SoundFont, new ListLogger(),
            m =>
            {
                lock (messages)
                {
                    messages.Add(m);
                }

                if (m == MusicSoftware.Audio.SoundFonts.SoundFontBank.LoadedMessage)
                {
                    loaded.Set();
                }
            });

        // GM の音色の楽器を作ると、裏で読み込みが始まる
        using var synth = proxies.Synth.Target!.Create("GM: アコースティックピアノ");
        Assert.True(loaded.Wait(TimeSpan.FromSeconds(30)));
        lock (messages)
        {
            Assert.Equal(new[] { "生楽器の音源を読み込み中…", "生楽器の音源を読み込みました" }, messages);
        }
    }

    [Fact]
    public void 楽器の作成元がなければ音源があっても足さない()
    {
        var proxies = new Proxies();
        var logger = new ListLogger();
        AppHost.ConnectModes(Factories(new PlainModule("a")), proxies.Playlist, proxies.Tracks, proxies.Synth, SoundFont, logger);
        Assert.Null(proxies.Synth.Target);
        Assert.Empty(logger.Lines);
    }

    private static IReadOnlyList<IModeViewFactory> Factories(params IModeModule[] modules) =>
        modules.Select(m => (IModeViewFactory)new SimpleFactory(m)).ToList();

    private sealed class Proxies
    {
        public PlaylistSinkProxy Playlist { get; } = new(new NullStatus());

        public TrackImportSinkProxy Tracks { get; } = new();

        public SynthesizerFactoryProxy Synth { get; } = new();
    }

    private sealed class NullStatus : IStatusReporter
    {
        public void Report(string message)
        {
        }
    }

    private sealed class SimpleFactory : IModeViewFactory
    {
        public SimpleFactory(IModeModule module) => Module = module;

        public IModeModule Module { get; }

        public Control CreateView() => new TextBlock();
    }
}

/// <summary>何も持たないモード。</summary>
internal class PlainModule : IModeModule
{
    public PlainModule(string id, int order = 10)
    {
        Id = id;
        Order = order;
    }

    public string Id { get; }

    public string DisplayName => Id;

    public string Description => string.Empty;

    public int Order { get; }

    public bool IsAvailable => true;

    public object ViewModel { get; } = new object();

    public void OnActivated()
    {
    }

    public void OnDeactivated()
    {
    }

    public virtual bool HandleKey(KeyInput key) => false;

    public virtual Task<bool> CanCloseAsync() => Task.FromResult(true);

    public void SaveState()
    {
    }

    public void Dispose()
    {
    }
}

/// <summary>再生リスト・トラックの取り込み先と楽器の作成元を持つモード。</summary>
internal sealed class SinkModule : PlainModule, IPlaylistSink, ITrackImportSink, ISynthesizerFactory
{
    public SinkModule(string id)
        : base(id)
    {
    }

    public void Enqueue(IEnumerable<string> filePaths, bool playNow)
    {
    }

    public bool CanImport(TrackImportKind kind) => false;

    public TrackImportResult Import(TrackImportRequest request) => throw new NotSupportedException();

    public ISynthesizer Create(string? presetName = null) => throw new NotSupportedException();
}

/// <summary>音色を1つも持たない楽器を作るモード（生楽器の音源と組み合わせる確認用）。</summary>
internal sealed class InstrumentModule : PlainModule, ISynthesizerFactory
{
    public InstrumentModule(string id)
        : base(id)
    {
    }

    public ISynthesizer Create(string? presetName = null) =>
        new MusicSoftware.Audio.SoundFonts.SoundFontSynthesizer(
            new MusicSoftware.Audio.SoundFonts.SoundFontBank(Path.Combine(Path.GetTempPath(), "ない.sf2")));
}
