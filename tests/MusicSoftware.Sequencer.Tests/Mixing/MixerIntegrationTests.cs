using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>ミキサーと再生エンジン・保存・シーケンサー画面のつながりのテスト。</summary>
public sealed class MixerIntegrationTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    [Fact]
    public void 再生エンジン_ミキサーを通して鳴らしオートメーションとメーターを使える()
    {
        var factory = new FakeEffectFactory();
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "a", TypeId = "fake", Parameters = { ["gain"] = 2f } });
        var synth = new FakeSynth { Level = 0.1f };
        synth.NoteOn(60, 1f);
        var player = new SequencePlayer(new TransportClock(), factory.Create);
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        Assert.Same(factory.Created[0], player.FindInsertEffect("a"));
        Assert.Null(player.FindInsertEffect("x"));

        var buf = new float[16];
        player.Read(buf);
        Assert.Equal(0.2f, buf[0], 5); // 0.1 × 2倍

        IMixerAutomationTarget target = player;
        Assert.Contains(target.GetAutomatableParameters(0), x => x.Id == "insert.0.gain");
        Assert.True(target.SetNormalized(0, "track.volume", 0.5));
        Assert.Equal(0.2f, player.TakeMeters().Channels[0], 5);
        player.Read(buf);
        Assert.Equal(0.1f, buf[0], 5);
        Assert.Equal(0.1f, player.TakeMeters().Channels[0], 5);
    }

    [Fact]
    public void 再生エンジン_ミュートしたトラックは余韻も止める()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].Mute = true;
        var synth = new FakeSynth();
        synth.NoteOn(60, 1f);
        var player = new SequencePlayer(new TransportClock());
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));
        var buf = new float[8];
        player.Read(buf);
        Assert.All(buf, v => Assert.Equal(0f, v));
        Assert.True(synth.FramesRead > 0); // 楽器は読み進める
    }

    [Fact]
    public void 写し_ミキサーの設定を含む()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks.Add(new SequencerTrack { Solo = true });
        p.Mixer.MasterVolume = 0.5f;
        PlaybackSnapshot s = PlaybackSnapshot.Build(p, new ISynthesizer[] { new FakeSynth(), new FakeSynth() });
        Assert.Equal(0.5f, s.Mixer.MasterVolume);
        Assert.Equal(new[] { false, true }, s.Mixer.Channels.Select(c => c.Audible));
        Assert.Same(MixerSnapshot.Empty, PlaybackSnapshot.Empty.Mixer);
    }

    [Fact]
    public void 保存と読み込みでミキサーの設定が戻る()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        MixerEditing.AddBus(p);
        p.Mixer.MasterVolume = 0.7f;
        p.Mixer.Buses[0].Inserts.Add(new InsertSlot { Id = "bus-fx", TypeId = "reverb", Parameters = { ["mix"] = 0.3f } });
        SequencerTrack t = p.Tracks[0];
        t.Group = 2;
        t.Inserts.Add(new InsertSlot { Id = "fx", TypeId = "delay", Enabled = false, Parameters = { ["time"] = 250f } });
        t.Sends.Add(new TrackSend { Bus = 0, Level = 0.4f, PreFader = true });

        SequencerProject back = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p));
        Assert.Equal(0.7f, back.Mixer.MasterVolume);
        Assert.Equal("バス 1", back.Mixer.Buses[0].Name);
        Assert.Equal(("bus-fx", "reverb", 0.3f), (back.Mixer.Buses[0].Inserts[0].Id, back.Mixer.Buses[0].Inserts[0].TypeId, back.Mixer.Buses[0].Inserts[0].Parameters["mix"]));
        SequencerTrack bt = back.Tracks[0];
        Assert.Equal(2, bt.Group);
        Assert.Equal(("fx", "delay", false, 250f), (bt.Inserts[0].Id, bt.Inserts[0].TypeId, bt.Inserts[0].Enabled, bt.Inserts[0].Parameters["time"]));
        Assert.Equal((0, 0.4f, true), (bt.Sends[0].Bus, bt.Sends[0].Level, bt.Sends[0].PreFader));
    }

    [Fact]
    public void 古いファイル_ミキサーの項目がなくても読める()
    {
        const string json = """
            { "version": 1, "tempo": 120, "numerator": 4, "denominator": 4, "ticksPerQuarter": 480,
              "tracks": [ { "name": "古い", "volume": 0.6, "pan": 0.5, "notes": [] } ] }
            """;
        SequencerProject p = ProjectSerializer.Deserialize(json);
        Assert.Empty(p.Mixer.Buses);
        Assert.Equal(1f, p.Mixer.MasterVolume);
        Assert.Empty(p.Tracks[0].Inserts);
        Assert.Empty(p.Tracks[0].Sends);
        Assert.Equal(0, p.Tracks[0].Group);
    }

    [Fact]
    public void 画面_表示の切り替え()
    {
        var changed = new List<string?>();
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal(SequencerViewKind.PianoRoll, Vm.View);
        Assert.False(Vm.IsMixerView);

        Vm.IsMixerView = true;
        Assert.Equal(SequencerViewKind.Mixer, Vm.View);
        Assert.False(Vm.IsPianoRollView);
        Assert.False(Vm.IsStepView);
        Assert.Contains(nameof(SequencerViewModel.IsMixerView), changed);

        // ほかのラジオボタンが外れても表示は変わらない
        Vm.IsStepView = false;
        Vm.IsPianoRollView = false;
        Assert.True(Vm.IsMixerView);

        // ステップ入力に切り替えた後、ミキサーが外れても変わらない
        Vm.IsStepView = true;
        Vm.IsMixerView = false;
        Assert.True(Vm.IsStepView);

        // 表示中のミキサーを外すとピアノロールに戻る
        Vm.View = SequencerViewKind.Mixer;
        Vm.IsMixerView = false;
        Assert.True(Vm.IsPianoRollView);

        // ピアノロール表示中にピアノロールを外すとステップ入力
        Vm.IsPianoRollView = false;
        Assert.True(Vm.IsStepView);

        // ミキサーからトラックをピアノロールで開く
        Vm.View = SequencerViewKind.Mixer;
        Vm.OpenInPianoRoll(Vm.Tracks[0]);
        Assert.True(Vm.IsPianoRollView);
        changed.Clear();
        Vm.View = SequencerViewKind.PianoRoll; // 同じ値
        Assert.Empty(changed);
    }

    [Fact]
    public void 画面_ミキサーの変更が再生とトラック一覧に反映される()
    {
        var trackChanges = new List<string?>();
        Vm.Tracks[0].PropertyChanged += (_, e) => trackChanges.Add(e.PropertyName);
        Vm.Mixer.Strips[0].Volume = 0.25;
        Assert.Equal(0.25, Vm.Tracks[0].Volume, 5);
        Assert.Contains(string.Empty, trackChanges);
        Assert.Equal(0.25f, Vm.Player.Snapshot.Mixer.Channels[0].Volume);
        Assert.True(Vm.Document.IsDirty);

        // トラック一覧での変更もミキサーに出る
        Vm.Tracks[0].Pan = 0.1;
        Assert.Equal(0.1, Vm.Mixer.Strips[0].Pan, 5);

        // トラックを追加すると帯も増える
        Vm.AddTrackCommand.Execute(null);
        Assert.Equal(2, Vm.Mixer.Strips.Count);
    }

    [Fact]
    public void 画面_メーターはミキサー表示中だけ更新する()
    {
        _ = Vm;
        _env.Factory.Created[0].NoteOn(60, 1f);
        _env.Output.Sources[0].Read(new float[64]);

        // 隠れている間は読まない（ピークは残る）
        Vm.UpdateMixerMeters();
        Assert.Equal(0, Vm.Mixer.Master.Meter);
        Vm.IsMixerView = true;
        Vm.UpdateMixerMeters();
        Assert.True(Vm.Mixer.Master.Meter > 0);
        Assert.True(Vm.Mixer.Strips[0].Meter > 0);
    }
}
