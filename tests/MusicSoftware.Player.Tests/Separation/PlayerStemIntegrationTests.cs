using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>プレイヤーとパート分離のつながり、および残りの分岐のテスト。</summary>
public class PlayerStemIntegrationTests
{
    private static (PlayerFixture F, SeparationFixture S, PlayerViewModel Vm) Create(bool withStems = true)
    {
        var f = new PlayerFixture();
        var s = new SeparationFixture();
        ModeContext baseContext = f.Context;
        var context = new ModeContext
        {
            Dispatcher = baseContext.Dispatcher,
            Dialogs = baseContext.Dialogs,
            Settings = baseContext.Settings,
            Logger = baseContext.Logger,
            Status = baseContext.Status,
            Navigator = null!,
            AudioOutput = s.Output,
            AudioInput = null!,
            MidiInput = null!,
            SynthesizerFactory = null!,
            PlaylistSink = null!,
        };
        PlayerDependencies baseDeps = f.Deps;
        var deps = new PlayerDependencies
        {
            Engine = baseDeps.Engine,
            TagReader = baseDeps.TagReader,
            WaveformLoader = baseDeps.WaveformLoader,
            ChordAnalyzer = baseDeps.ChordAnalyzer,
            FileStore = baseDeps.FileStore,
            Time = baseDeps.Time,
            FileExists = baseDeps.FileExists,
            RunInBackground = baseDeps.RunInBackground,
            StemSeparation = withStems ? s.Deps : null,
        };
        return (f, s, new PlayerViewModel(context, deps));
    }

    [Fact]
    public void 部品がなければパート分離は使えない()
    {
        var (_, _, vm) = Create(withStems: false);
        using var _ = vm;
        Assert.Null(vm.StemSeparation);
        vm.Tick();
        vm.SaveState();
    }

    [Fact]
    public async Task パートの再生を始めるとプレイヤーの再生を止める()
    {
        var (f, s, vm) = Create();
        using var _ = vm;
        vm.AddFiles([TestPaths.Song(0)], playNow: false);
        vm.PlayPause();
        Assert.True(vm.IsPlaying);

        s.InstallModel();
        s.AddSong(SeparationFixture.Song, 100);
        StemSeparationViewModel stems = vm.StemSeparation!;
        stems.SetSource(SeparationFixture.Song);
        await stems.SeparateAsync();
        stems.PlayPauseCommand.Execute(null);

        Assert.False(vm.IsPlaying);
        Assert.True(stems.IsPlaying);

        // プレイヤーが止まっていれば何もしない
        stems.PlayPauseCommand.Execute(null);
        stems.PlayPauseCommand.Execute(null);
        Assert.False(vm.IsPlaying);
    }

    [Fact]
    public async Task 書き出したファイルはプレイリストに入り設定と後片付けもつながる()
    {
        var (f, s, vm) = Create();
        s.InstallModel();
        s.AddSong(SeparationFixture.Song, 100);
        StemSeparationViewModel stems = vm.StemSeparation!;
        stems.SetSource(SeparationFixture.Song);
        await stems.SeparateAsync();
        string output = Path.Combine(SeparationFixture.Root, "mix.wav");
        f.Dialogs.SaveResult = output;

        await stems.ExportMixAsync();
        Assert.Contains(vm.Tracks, t => t.Path == output);

        var names = new List<string?>();
        stems.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        vm.Tick();
        Assert.Contains(nameof(StemSeparationViewModel.PositionSeconds), names);

        vm.SaveState();
        Assert.True(f.Settings.Sections.ContainsKey(StemSeparationViewModel.SettingsSection));

        vm.Dispose();
        Assert.True(s.Output.Sources.Single().Handle.Disposed);
    }

    [Fact]
    public void 同じ曲をもう一度選んでも変わらない()
    {
        using var vm = new SeparationFixture().CreateViewModel();
        var names = new List<string?>();
        vm.SetSource("a.mp3");
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        vm.SetSource("a.mp3");

        Assert.Empty(names);
    }

    [Fact]
    public async Task 終わったあとに届いた取得の進み具合は無視する()
    {
        var s = new SeparationFixture { Http = new FakeHttpHandler((_, _) => FakeHttpHandler.Ok(new byte[StemModelInfo.MinBytes])) };
        s.Dispatcher.Immediate = false;
        using var vm = s.CreateViewModel();

        Assert.True(await vm.DownloadModelAsync());
        s.Dispatcher.RunPending();

        Assert.Equal("AI モデルを取得しました。", vm.StatusText);
    }

    [Fact]
    public async Task 処理中に閉じても中止できる()
    {
        var s = new SeparationFixture();
        s.InstallModel();
        s.AddSong(SeparationFixture.Song, 500);
        StemSeparationViewModel? vm = null;
        s.ModelFactory = _ => new FakeStemModel
        {
            OnRun = _ =>
            {
                vm!.Dispose();
                vm.CancelCommand.Execute(null);   // 閉じたあとでも落ちない
            },
        };
        vm = s.CreateViewModel();
        vm.SetSource(SeparationFixture.Song);

        await vm.SeparateAsync();

        Assert.Equal("分離を中止しました。", vm.StatusText);
    }

    [Fact]
    public void 最後まで再生した知らせを受け取る人がいなくても止まる()
    {
        var output = new FakeAudioOutput();
        using var player = new StemMixPlayer(output, _ => new ArrayDecoder([0.5f, 0.5f]));
        player.Load(["a"]);
        player.Play();

        output.Sources.Single().Source.Read(new float[4]);
        output.Sources.Single().Source.Read(new float[4]);

        Assert.True(player.HasEnded);
    }

    [Fact]
    public void モデルを開けない例外の作り方()
    {
        Assert.NotNull(new StemModelLoadException().Message);
        Assert.Equal("壊れています", new StemModelLoadException("壊れています").Message);
        var inner = new InvalidDataException();
        Assert.Same(inner, new StemModelLoadException("x", inner).InnerException);
    }
}
