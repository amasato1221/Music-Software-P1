using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.Tests.Mixing;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// シーケンサーでの VST3 の扱い（ミキサーのインサート、トラックの楽器、書き出し、保存）のテスト
/// （シーケンサーテスト仕様書 3.x「VST3 プラグイン」）。
/// </summary>
public sealed class Vst3SequencerTests : IDisposable
{
    private const string EffectPath = @"C:\VST3\Reverb.vst3";
    private const string SynthPath = @"C:\VST3\Synth.vst3";

    private readonly TestEnvironment _env = new();
    private readonly FakeVst3Host _host = new();
    private SequencerViewModel? _vm;

    public Vst3SequencerTests()
    {
        _host.Installed.Add(new Vst3PluginInfo(EffectPath, "Reverb"));
        _host.Installed.Add(new Vst3PluginInfo(SynthPath, "Synth"));
        _env.Vst3Host = _host;
    }

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    private static InsertSlot PluginSlot(string id, string path = EffectPath) =>
        new() { Id = id, TypeId = Vst3Effect.Id, Plugin = new Vst3PluginReference { Path = path, Name = Path.GetFileNameWithoutExtension(path.Replace('\\', '/')) } };

    private static SequencePlayer Player(SequencerProject project, IVst3Host? host, params ISynthesizer[] synths)
    {
        var player = new SequencePlayer(new TransportClock(), vst3Host: host);
        player.SetSnapshot(PlaybackSnapshot.Build(project, synths));
        return player;
    }

    private static SequencerProject OneTrack(params InsertSlot[] inserts)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].Inserts.AddRange(inserts);
        return p;
    }

    private static FakeSynth Sounding()
    {
        var synth = new FakeSynth { Level = 0.4f };
        synth.NoteOn(60, 1f);
        return synth;
    }

    private ISynthesizer SynthOf(int track) => Vm.Player.Snapshot.Tracks[track].Synth;

    // ───────────── ミキサーのエンジン（MCC: 種類が vst3 && 場所の情報がある && 同じ場所） ─────────────

    [Fact]
    public void エンジン_VST3インサートを読み込んで通す()
    {
        SequencePlayer player = Player(OneTrack(PluginSlot("a")), _host, Sounding());
        var effect = Assert.IsType<Vst3Effect>(player.FindInsertEffect("a"));
        Assert.True(effect.IsLoaded);
        Assert.Equal(Vst3PluginKind.Effect, _host.LoadKinds.Single());
        Assert.Equal(48000, _host.Loads.Single().SampleRate);

        var buf = new float[8];
        player.Read(buf);
        Assert.Equal(0.2f, buf[0], 5); // 0.4 × プラグインの 0.5 倍（センターのパンは左右とも 1 倍）
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(true, " ")]
    public void エンジン_場所の情報がないVST3インサートは作らず素通し(bool hasPlugin, string path)
    {
        var slot = new InsertSlot { Id = "a", TypeId = Vst3Effect.Id, Plugin = hasPlugin ? new Vst3PluginReference { Path = path } : null };
        SequencePlayer player = Player(OneTrack(slot), _host, Sounding());
        Assert.Null(player.FindInsertEffect("a"));
        var buf = new float[8];
        player.Read(buf);
        Assert.Equal(0.4f, buf[0], 5);
        Assert.Empty(_host.Loads);
    }

    [Fact]
    public void エンジン_同じ場所なら作り直さない_違う場所なら閉じて作り直す()
    {
        SequencerProject p = OneTrack(PluginSlot("a"));
        ISynthesizer synth = Sounding();
        SequencePlayer player = Player(p, _host, synth);
        var first = (Vst3Effect)player.FindInsertEffect("a")!;

        player.SetSnapshot(PlaybackSnapshot.Build(p, new[] { synth }));
        Assert.Same(first, player.FindInsertEffect("a"));
        Assert.Single(_host.Loads);

        p.Tracks[0].Inserts[0].Plugin!.Path = SynthPath;
        player.SetSnapshot(PlaybackSnapshot.Build(p, new[] { synth }));
        var second = (Vst3Effect)player.FindInsertEffect("a")!;
        Assert.NotSame(first, second);
        Assert.Equal(SynthPath, second.PluginPath);
        Assert.True(_host.Created[0].Disposed);
    }

    [Fact]
    public void エンジン_内蔵エフェクトからVST3へ変えたら作り直す_外したら閉じる()
    {
        var factory = new FakeEffectFactory();
        SequencerProject p = OneTrack(new InsertSlot { Id = "a", TypeId = "fake" });
        ISynthesizer synth = Sounding();
        var player = new SequencePlayer(new TransportClock(), factory.Create, _host);
        player.SetSnapshot(PlaybackSnapshot.Build(p, new[] { synth }));
        Assert.IsType<FakeEffect>(player.FindInsertEffect("a"));

        p.Tracks[0].Inserts[0] = PluginSlot("a");
        player.SetSnapshot(PlaybackSnapshot.Build(p, new[] { synth }));
        Assert.IsType<Vst3Effect>(player.FindInsertEffect("a"));

        p.Tracks[0].Inserts.Clear();
        player.SetSnapshot(PlaybackSnapshot.Build(p, new[] { synth }));
        Assert.Null(player.FindInsertEffect("a"));
        Assert.True(_host.Created[0].Disposed);
    }

    [Fact]
    public void エンジン_VST3インサートの場所の情報を消したら閉じて外す()
    {
        SequencerProject p = OneTrack(PluginSlot("a"));
        ISynthesizer synth = Sounding();
        SequencePlayer player = Player(p, _host, synth);
        p.Tracks[0].Inserts[0].Plugin = null;
        player.SetSnapshot(PlaybackSnapshot.Build(p, new[] { synth }));
        Assert.Null(player.FindInsertEffect("a"));
        Assert.True(_host.Created[0].Disposed);
    }

    [Fact]
    public void エンジン_読み込めないVST3は素通しで理由を残す()
    {
        _host.LoadError = new IOException("ない");
        SequencePlayer player = Player(OneTrack(PluginSlot("a")), _host, Sounding());
        var effect = (Vst3Effect)player.FindInsertEffect("a")!;
        Assert.Contains("ない", effect.LastError);
        var buf = new float[8];
        player.Read(buf);
        Assert.Equal(0.4f, buf[0], 5);
    }

    [Fact]
    public void エンジン_ホストを渡さなければ使えない扱いで素通し()
    {
        SequencePlayer player = Player(OneTrack(PluginSlot("a")), null, Sounding());
        var effect = (Vst3Effect)player.FindInsertEffect("a")!;
        Assert.False(effect.IsLoaded);
        var buf = new float[8];
        player.Read(buf);
        Assert.Equal(0.4f, buf[0], 5);
    }

    [Fact]
    public void エンジン_バスのVST3インサートも使える_閉じると全部閉じて次の差し替えで作り直す()
    {
        SequencerProject p = OneTrack();
        MixerEditing.AddBus(p);
        p.Mixer.Buses[0].Inserts.Add(PluginSlot("b"));
        ISynthesizer synth = Sounding();
        SequencePlayer player = Player(p, _host, synth);
        Assert.IsType<Vst3Effect>(player.FindInsertEffect("b"));

        player.Dispose();
        Assert.True(_host.Created[0].Disposed);
        Assert.Null(player.FindInsertEffect("b"));

        player.SetSnapshot(PlaybackSnapshot.Build(p, new[] { synth }));
        Assert.NotNull(player.FindInsertEffect("b"));
        Assert.Equal(2, _host.Created.Count);
    }

    // ───────────── トラックの楽器（MCC: 場所の情報がある && 空でない） ─────────────

    [Fact]
    public void 楽器_VST3が指定されていれば読み込む_なければ内蔵の作成元()
    {
        var instruments = new SequencerInstrumentFactory(_env.Factory, new DrumLibrary("x", "y", _env.Logger), _host);
        Assert.Same(_host, instruments.Vst3Host);

        var track = new SequencerTrack { InstrumentPreset = "VST3: Synth", InstrumentPlugin = new Vst3PluginReference { Path = SynthPath, Name = "Synth", ClassId = "C" } };
        var vst = Assert.IsType<Vst3Instrument>(instruments.CreateFor(track));
        Assert.True(vst.IsLoaded);
        Assert.Equal(Vst3PluginKind.Instrument, _host.LoadKinds.Single());
        Assert.Equal("C", _host.Loads.Single().ClassId);

        Assert.IsType<FakeSynth>(instruments.CreateFor(new SequencerTrack { InstrumentPreset = "ピアノ" }));
        Assert.IsType<FakeSynth>(instruments.CreateFor(new SequencerTrack { InstrumentPreset = "ピアノ", InstrumentPlugin = new Vst3PluginReference() }));
        Assert.Equal(new string?[] { "ピアノ", "ピアノ" }, _env.Factory.Presets);
        Assert.Throws<ArgumentNullException>(() => instruments.CreateFor(null!));
    }

    [Fact]
    public void 楽器_作成元を選ぶ_シーケンサー以外の作成元ならプリセット名だけ使う()
    {
        var instruments = new SequencerInstrumentFactory(_env.Factory, new DrumLibrary("x", "y", _env.Logger), _host);
        var track = new SequencerTrack { InstrumentPreset = "ピアノ", InstrumentPlugin = new Vst3PluginReference { Path = SynthPath } };
        Assert.IsType<Vst3Instrument>(SequencerInstrumentFactory.CreateFor(instruments, track));
        Assert.IsType<FakeSynth>(SequencerInstrumentFactory.CreateFor(_env.Factory, track));
        Assert.Same(_host, SequencerInstrumentFactory.HostOf(instruments));
        Assert.Null(SequencerInstrumentFactory.HostOf(_env.Factory));
        Assert.Same(UnsupportedVst3Host.Instance, new SequencerInstrumentFactory(_env.Factory, new DrumLibrary("x", "y", _env.Logger)).Vst3Host);
        Assert.Throws<ArgumentNullException>(() => SequencerInstrumentFactory.CreateFor(null!, track));
        Assert.Throws<ArgumentNullException>(() => SequencerInstrumentFactory.CreateFor(_env.Factory, null!));
    }

    [Fact]
    public void 楽器_VST3楽器は音色名で切り替えられない()
    {
        using var vst = new Vst3Instrument(_host, SynthPath, null, null, null);
        Assert.False(SequencerInstrumentFactory.IsSameKind(vst, "ピアノ"));
        Assert.True(SequencerInstrumentFactory.IsSameKind(new FakeSynth(), "ピアノ"));
    }

    // ───────────── 書き出し ─────────────

    [Fact]
    public void 書き出し_VST3の楽器とインサートを使い終わったら閉じる()
    {
        SequencerProject p = OneTrack(PluginSlot("a"));
        p.Tracks[0].InstrumentPlugin = new Vst3PluginReference { Path = SynthPath, Name = "Synth" };
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        var instruments = new SequencerInstrumentFactory(_env.Factory, new DrumLibrary("x", "y", _env.Logger), _host);
        using var ms = new MemoryStream();
        WavExporter.Export(p, instruments, ms, 16, null, CancellationToken.None);

        Assert.Equal(new[] { Vst3PluginKind.Instrument, Vst3PluginKind.Effect }, _host.LoadKinds);
        FakeVst3Instance synth = _host.Created[0];
        Assert.Contains("on 60 0.787", synth.Events);
        Assert.Contains("off 60", synth.Events);
        Assert.All(_host.Created, c => Assert.True(c.Disposed));
    }

    // ───────────── 保存（JSON） ─────────────

    [Fact]
    public void 保存_VST3の情報を書いて読み戻せる_使えるかは書かない()
    {
        SequencerProject p = OneTrack(PluginSlot("a"));
        p.Tracks[0].InstrumentPlugin = new Vst3PluginReference { Path = SynthPath, ClassId = "C", Name = "Synth", State = "AQI=" };
        string json = ProjectSerializer.Serialize(p);
        Assert.DoesNotContain("IsValid", json);
        SequencerProject back = ProjectSerializer.Deserialize(json);
        Vst3PluginReference plugin = back.Tracks[0].InstrumentPlugin!;
        Assert.Equal((SynthPath, "C", "Synth", "AQI="), (plugin.Path, plugin.ClassId, plugin.Name, plugin.State));
        Assert.Equal(EffectPath, back.Tracks[0].Inserts[0].Plugin!.Path);
    }

    [Fact]
    public void 保存_インサートの複製はVST3の情報も別物として写す()
    {
        InsertSlot slot = PluginSlot("a");
        InsertSlot copy = slot.Clone();
        Assert.NotSame(slot.Plugin, copy.Plugin);
        Assert.Equal(slot.Plugin!.Path, copy.Plugin!.Path);
        Assert.Null(new InsertSlot { TypeId = "fake" }.Clone().Plugin);
    }

    // ───────────── 画面：トラックの音色に VST3 を選ぶ ─────────────

    [Fact]
    public void 音色一覧_VST3を最後に足す_使えないときと探せないときは足さない()
    {
        TrackViewModel track = Vm.Tracks[0];
        IReadOnlyList<string> names = Vm.GetPresetNames(track);
        Assert.Equal(new[] { "VST3: Reverb", "VST3: Synth" }, names.TakeLast(2));
        Assert.Contains("ピアノ", names);

        _host.ScanError = new IOException("フォルダが読めない");
        Assert.DoesNotContain(Vm.GetPresetNames(track), n => n.StartsWith("VST3: ", StringComparison.Ordinal));
        Assert.Contains(_env.Status.Messages, m => m.StartsWith("VST3 プラグインを探せませんでした", StringComparison.Ordinal));

        _host.ScanError = null;
        _host.IsAvailable = false;
        Assert.DoesNotContain(Vm.GetPresetNames(track), n => n.StartsWith("VST3: ", StringComparison.Ordinal));
    }

    [Fact]
    public void 音色一覧_今のVST3が見つからなくても残す()
    {
        TrackViewModel track = Vm.Tracks[0];
        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        _host.Installed.Clear();
        Assert.Equal("VST3: Synth", Vm.GetPresetNames(track)[^1]);
    }

    [Fact]
    public void 音色一覧_楽器のないトラックは空()
    {
        var other = new TrackViewModel(new SequencerTrack(), 9, Vm.Document.History);
        Assert.Empty(Vm.GetPresetNames(other));
        Assert.Throws<ArgumentNullException>(() => Vm.GetPresetNames(null!));
    }

    [Fact]
    public void 音色_VST3を選ぶと楽器を作り直し_元に戻すと内蔵に戻る_やり直すと設定ごと戻る()
    {
        TrackViewModel track = Vm.Tracks[0];
        ISynthesizer before = SynthOf(0);
        string? beforePreset = track.Model.InstrumentPreset;
        Vm.GetPresetNames(track);

        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        var vst = Assert.IsType<Vst3Instrument>(SynthOf(0));
        Assert.True(vst.IsLoaded);
        Assert.True(track.UsesVst3);
        Assert.Equal(SynthPath, track.Model.InstrumentPlugin!.Path);
        Assert.Equal("VST3: Synth", track.Model.InstrumentPreset);
        Assert.True(((FakeSynth)before).Disposed);

        _host.Created[^1].State = [8, 8];
        Assert.True(Vm.Undo());
        Assert.IsNotType<Vst3Instrument>(SynthOf(0));
        Assert.Null(track.Model.InstrumentPlugin);
        Assert.Equal(beforePreset, track.Model.InstrumentPreset);
        Assert.True(_host.Created[^1].Disposed);
        Assert.False(track.UsesVst3);

        Assert.True(Vm.Redo());
        Assert.IsType<Vst3Instrument>(SynthOf(0));
        Assert.Equal(new byte[] { 8, 8 }, _host.Created[^1].LoadedState);
    }

    [Fact]
    public void 音色_同じVST3を選び直しても何もしない()
    {
        TrackViewModel track = Vm.Tracks[0];
        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        ISynthesizer vst = SynthOf(0);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        Assert.Same(vst, SynthOf(0));
        Assert.Single(_host.Loads);
    }

    [Fact]
    public void 音色_VST3から内蔵の音色へ戻すと作り直す()
    {
        TrackViewModel track = Vm.Tracks[0];
        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        Vm.ApplyTrackSettings(track, track.Name, "ピアノ", false);
        Assert.IsType<FakeSynth>(SynthOf(0));
        Assert.Null(track.Model.InstrumentPlugin);
        Assert.True(_host.Created[0].Disposed);

        // 既定（null）へ戻すときも作り直す
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        Vm.ApplyTrackSettings(track, track.Name, null, false);
        Assert.IsType<FakeSynth>(SynthOf(0));
    }

    [Fact]
    public void 音色_同じ名前でも場所の情報がなければ探した一覧から決める()
    {
        TrackViewModel track = Vm.Tracks[0];
        track.Model.InstrumentPreset = "VST3: Synth";
        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        Assert.Equal(SynthPath, track.Model.InstrumentPlugin!.Path);
        Assert.IsType<Vst3Instrument>(SynthOf(0));
    }

    [Fact]
    public void 音色_VST3楽器の情報が消えていても内蔵へ切り替えられる()
    {
        TrackViewModel track = Vm.Tracks[0];
        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        track.Model.InstrumentPlugin = null;
        Vm.ApplyTrackSettings(track, track.Name, "ピアノ", false);
        Assert.IsType<FakeSynth>(SynthOf(0));
        Assert.True(_host.Created[0].Disposed);
    }

    [Fact]
    public void 音色_見つからないVST3は既定の音色にして知らせる()
    {
        TrackViewModel track = Vm.Tracks[0];
        Vm.ApplyTrackSettings(track, track.Name, "VST3: ない", false);
        Assert.Null(track.Model.InstrumentPreset);
        Assert.Null(track.Model.InstrumentPlugin);
        Assert.Contains(_env.Status.Messages, m => m.Contains("見つからない"));
    }

    [Fact]
    public void 音色_楽器として読み込めなければ知らせて無音()
    {
        TrackViewModel track = Vm.Tracks[0];
        Vm.GetPresetNames(track);
        _host.LoadError = new InvalidOperationException("エフェクトです");
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Reverb", false);
        Assert.Contains(_env.Status.Messages, m => m.Contains("エフェクトです"));
        Assert.Contains("エフェクトです", Vm.GetInstrumentStatus(track));
    }

    [Fact]
    public void 楽器の状態_VST3でなければnull_読み込めていればnull_閉じていれば未読み込み()
    {
        TrackViewModel track = Vm.Tracks[0];
        Assert.Null(Vm.GetInstrumentStatus(track));
        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        Assert.Null(Vm.GetInstrumentStatus(track));
        ((Vst3Instrument)SynthOf(0)).Dispose();
        Assert.Equal("読み込まれていません。", Vm.GetInstrumentStatus(track));
        Assert.Throws<ArgumentNullException>(() => Vm.GetInstrumentStatus(null!));
    }

    // ───────────── 画面：楽器の画面を開く（MCC: VST3 && 読み込める && 画面がある） ─────────────

    [Fact]
    public void 楽器の画面_開く_画面がない_開けない_読み込めない()
    {
        TrackViewModel track = Vm.Tracks[0];
        Assert.True(Vm.OpenInstrumentEditorCommand.CanExecute(null));
        Vm.OpenInstrumentEditorCommand.Execute(null);
        Vm.OpenInstrumentEditorCommand.Execute(track);
        Assert.Empty(_host.Editors);

        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        Vm.OpenInstrumentEditorCommand.Execute(track);
        Assert.Equal($"{track.Name} - Synth", _host.Editors.Single().Title);

        _host.EditorResult = false;
        Vm.OpenInstrumentEditorCommand.Execute(track);
        Assert.Contains(_env.Status.Messages, m => m.Contains("画面がありません"));

        _host.EditorError = new InvalidOperationException("ウィンドウ失敗");
        Vm.OpenInstrumentEditorCommand.Execute(track);
        Assert.Contains(_env.Status.Messages, m => m.StartsWith("画面を開けませんでした", StringComparison.Ordinal));

        // 処理中のエラーで止まった楽器は読み込み直してから開く。読み込めなければ知らせる
        _host.Created[0].ProcessError = new InvalidOperationException("落ちた");
        SynthOf(0).Read(new float[8]);
        _host.LoadError = new IOException("消えた");
        Vm.OpenInstrumentEditorCommand.Execute(track);
        Assert.Contains(_env.Status.Messages, m => m.Contains("消えた"));
    }

    // ───────────── 画面：保存前に設定を取り込む ─────────────

    [Fact]
    public void 設定の取り込み_楽器とインサートの今の設定を写す()
    {
        TrackViewModel track = Vm.Tracks[0];
        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        MixerStripViewModel strip = Vm.Mixer.Strips[0];
        strip.AddPluginInsertCommand.Execute(_host.Installed[0]);
        InsertSlot slot = track.Model.Inserts.Single();
        _host.Created[0].State = [1];
        _host.Created[1].State = [2];

        // 場所が違うもの・作られていないものは写さない
        track.Model.Inserts.Add(new InsertSlot { Id = "z", TypeId = Vst3Effect.Id, Plugin = new Vst3PluginReference { Path = "別" } });
        Vm.CapturePluginStates();
        Assert.Equal(new byte[] { 1 }, track.Model.InstrumentPlugin!.GetStateBytes());
        Assert.Equal("CLASS-1", track.Model.InstrumentPlugin.ClassId);
        Assert.Equal(new byte[] { 2 }, slot.Plugin!.GetStateBytes());
        Assert.Null(track.Model.Inserts[1].Plugin!.State);
    }

    [Fact]
    public void 設定の取り込み_保存したファイルに設定が入る()
    {
        using var dir = new TempDir();
        TrackViewModel track = Vm.Tracks[0];
        Vm.GetPresetNames(track);
        Vm.ApplyTrackSettings(track, track.Name, "VST3: Synth", false);
        _host.Created[0].State = [3, 4];
        string path = Path.Combine(dir.Path, "曲.msproj");
        _env.Dialogs.SaveResults.Enqueue(path);
        Assert.True(Vm.SaveAs());
        Assert.Equal("AwQ=", ProjectSerializer.Load(path).Tracks[0].InstrumentPlugin!.State);
    }

    // ───────────── ミキサー画面 ─────────────

    [Fact]
    public void ミキサー_VST3を追加すると読み込まれ画面を開ける()
    {
        MixerViewModel mixer = Vm.Mixer;
        Assert.True(mixer.IsVst3Available);
        Assert.Equal(2, mixer.ScanVst3Effects().Count);
        MixerStripViewModel strip = mixer.Strips[0];
        Assert.False(strip.AddPluginInsertCommand.CanExecute("文字"));
        Assert.True(strip.AddPluginInsertCommand.CanExecute(_host.Installed[0]));

        strip.AddPluginInsertCommand.Execute(_host.Installed[0]);
        InsertSlotViewModel insert = mixer.SelectedInsert!;
        Assert.True(insert.IsPlugin);
        Assert.True(insert.IsAvailable);
        Assert.Equal("Reverb", insert.Name);
        Assert.Empty(insert.Parameters);
        Assert.Equal("", insert.PluginStatus);
        Assert.IsType<Vst3Effect>(Vm.Player.FindInsertEffect(insert.Slot.Id));

        Assert.True(insert.OpenEditorCommand.CanExecute(null));
        insert.OpenEditorCommand.Execute(null);
        Assert.Equal(insert.Header, _host.Editors.Single().Title);
    }

    [Fact]
    public void ミキサー_外して元に戻すと設定ごと戻る()
    {
        MixerStripViewModel strip = Vm.Mixer.Strips[0];
        strip.AddPluginInsertCommand.Execute(_host.Installed[0]);
        _host.Created[0].State = [5, 5];
        Vm.Mixer.SelectedInsert!.RemoveCommand.Execute(null);
        Assert.True(_host.Created[0].Disposed);
        Assert.True(Vm.Undo());
        Assert.Equal(new byte[] { 5, 5 }, _host.Created[1].LoadedState);
    }

    [Fact]
    public void ミキサー_使えないときはメニューに出さず追加もできない()
    {
        _host.IsAvailable = false;
        MixerViewModel mixer = Vm.Mixer;
        Assert.False(mixer.IsVst3Available);
        Assert.Empty(mixer.ScanVst3Effects());
        Assert.False(mixer.Strips[0].AddPluginInsertCommand.CanExecute(_host.Installed[0]));
    }

    [Fact]
    public void ミキサー_窓口がなければ使えない()
    {
        var doc = new SequencerDocument();
        doc.Project.Tracks[0].Inserts.Add(PluginSlot("a"));
        var mixer = new MixerViewModel(doc, _ => null, Array.Empty<Audio.Effects.EffectTypeInfo>());
        Assert.False(mixer.IsVst3Available);
        Assert.Empty(mixer.ScanVst3Effects());
        InsertSlotViewModel insert = mixer.Strips[0].Inserts.Single();
        Assert.True(insert.IsPlugin);
        Assert.False(insert.IsAvailable);
        Assert.Equal("", insert.PluginStatus);
        mixer.CapturePluginState(insert.Slot);
    }

    [Theory]
    [InlineData(true, true, "Reverb", true)]
    [InlineData(true, false, "Reverb（使えません）", false)]
    [InlineData(false, true, "VST3（使えません）", false)]
    public void ミキサー_インサートの名前と使えるか(bool hasPlugin, bool available, string name, bool canOpen)
    {
        _host.IsAvailable = available;
        Vm.Document.Project.Tracks[0].Inserts.Add(new InsertSlot
        {
            TypeId = Vst3Effect.Id,
            Plugin = hasPlugin ? new Vst3PluginReference { Path = EffectPath, Name = "Reverb" } : null,
        });
        Vm.Mixer.Refresh();
        InsertSlotViewModel insert = Vm.Mixer.Strips[0].Inserts.Single();
        Assert.Equal(name, insert.Name);
        Assert.Equal(canOpen, insert.OpenEditorCommand.CanExecute(null));
    }

    [Fact]
    public void ミキサー_内蔵エフェクトはVST3の表示をしない()
    {
        Vm.Mixer.Strips[0].AddInsertCommand.Execute("reverb");
        InsertSlotViewModel insert = Vm.Mixer.SelectedInsert!;
        Assert.False(insert.IsPlugin);
        Assert.Equal("", insert.PluginStatus);
        Assert.False(insert.OpenEditorCommand.CanExecute(null));
    }

    // ───────────── ミキサーの窓口（MixerPluginSupport） ─────────────

    private MixerPluginSupport Support(Func<string, Audio.Effects.IEffect?>? find = null) =>
        new(_host, find ?? (_ => null), _env.Status.Report);

    [Fact]
    public void 窓口_引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new MixerPluginSupport(null!, _ => null, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new MixerPluginSupport(_host, null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new MixerPluginSupport(_host, _ => null, null!));
        Assert.Throws<ArgumentNullException>(() => Support().Find(null!));
        Assert.Throws<ArgumentNullException>(() => Support().StatusOf(null!));
        Assert.Throws<ArgumentNullException>(() => Support().OpenEditor(null!, "t"));
    }

    [Fact]
    public void 窓口_探す_使えない_探せない()
    {
        Assert.Equal(2, Support().Scan().Count);
        _host.ScanError = new IOException("読めない");
        Assert.Empty(Support().Scan());
        Assert.Contains(_env.Status.Messages, m => m.StartsWith("VST3 プラグインを探せませんでした", StringComparison.Ordinal));
        _host.IsAvailable = false;
        Assert.Empty(Support().Scan());
    }

    [Fact]
    public void 窓口_見つける_VST3でない_場所が違う_情報がない()
    {
        InsertSlot slot = PluginSlot("a");
        var effect = new Vst3Effect(_host, EffectPath, null, null, null);
        Assert.Same(effect, Support(_ => effect).Find(slot));
        Assert.Null(Support(_ => new FakeEffect("fake")).Find(slot));
        Assert.Null(Support(_ => new Vst3Effect(_host, SynthPath, null, null, null)).Find(slot));
        Assert.Null(Support(_ => effect).Find(new InsertSlot { Id = "a", TypeId = Vst3Effect.Id }));

        // 作られていなければ設定の取り込みは何もしない
        Support().CaptureState(slot);
        Assert.Null(slot.Plugin!.State);
    }

    [Fact]
    public void 窓口_状態の表示()
    {
        InsertSlot slot = PluginSlot("a");
        Assert.Contains("読み込まれていません（", Support().StatusOf(slot));

        var notLoaded = new Vst3Effect(_host, EffectPath, null, null, null);
        Assert.Equal("読み込まれていません。", Support(_ => notLoaded).StatusOf(slot));

        _host.LoadError = new IOException("壊れている");
        var failed = new Vst3Effect(_host, EffectPath, null, null, null);
        failed.EnsureLoaded(48000);
        Assert.Contains("壊れている", Support(_ => failed).StatusOf(slot));

        _host.LoadError = null;
        var ok = new Vst3Effect(_host, EffectPath, null, null, null);
        ok.EnsureLoaded(48000);
        Assert.Equal("", Support(_ => ok).StatusOf(slot));

        _host.IsAvailable = false;
        Assert.Contains("使えません", Support(_ => ok).StatusOf(slot));
    }

    [Fact]
    public void 窓口_画面を開く_読み込めていない_画面がない_失敗()
    {
        InsertSlot slot = PluginSlot("a");
        Assert.False(Support().OpenEditor(slot, "t"));
        Assert.Contains(_env.Status.Messages, m => m.StartsWith("画面を開けません", StringComparison.Ordinal));

        var ok = new Vst3Effect(_host, EffectPath, null, "Reverb", null);
        ok.EnsureLoaded(48000);
        Assert.True(Support(_ => ok).OpenEditor(slot, "t"));

        _host.EditorResult = false;
        Assert.False(Support(_ => ok).OpenEditor(slot, "t"));
        Assert.Contains(_env.Status.Messages, m => m.Contains("Reverb には画面がありません"));

        _host.EditorError = new InvalidOperationException("ウィンドウ失敗");
        Assert.False(Support(_ => ok).OpenEditor(slot, "t"));
        Assert.Contains(_env.Status.Messages, m => m.StartsWith("画面を開けませんでした", StringComparison.Ordinal));
    }
}
