using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>ミキサーとオートメーションのつながり（掛け率の傾き、ミキサーのパラメーターの再生・記録・一覧）のテスト。</summary>
public sealed class MixerAutomationLinkTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    private static MixerEngine Engine(SequencerProject p, FakeEffectFactory? factory = null)
    {
        var engine = new MixerEngine(48000, (factory ?? new FakeEffectFactory()).Create);
        engine.Apply(MixerSnapshot.Build(p, p.Tracks.Select(_ => true).ToArray()));
        return engine;
    }

    private static float[] Render(MixerEngine engine, int frames, float value)
    {
        var output = new float[frames * 2];
        engine.Render(output, (_, b) =>
        {
            b.Fill(value);
            return b.Length;
        }, new float[frames * 2]);
        return output;
    }

    [Fact]
    public void 掛け率の傾き_始めから終わりへ直線で変わり_送りにも掛かる()
    {
        var p = new SequencerProject();
        p.Tracks.Add(new SequencerTrack { Volume = 1f });
        p.Mixer.Buses.Add(new MixerBus { Volume = 1f, Pan = 0f }); // バスは左だけ
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 0, Level = 1f }); // フェーダー後
        MixerEngine engine = Engine(p);

        // 右は 0 → 1、左は 0 のまま（直接の音は右だけ、バス経由は左だけ）
        engine.SetGainRamp(0, 0f, 0f, 0f, 1f);
        float[] o = Render(engine, 4, 1f);
        Assert.Equal(new[] { 0f, 0.25f, 0.5f, 0.75f }, new[] { o[1], o[3], o[5], o[7] });
        Assert.All(new[] { o[0], o[2], o[4], o[6] }, v => Assert.Equal(0f, v)); // 左の掛け率は 0 → 送りも 0
        Assert.Equal(0.75f, engine.TakeMeters().Channels[0], 5);

        // 傾きは続く（次の区間も同じ値を入れ直すまで使う）。元に戻すとつまみの値
        engine.ClearGainRamp(0);
        o = Render(engine, 2, 0.5f);
        Assert.Equal(1f, o[0], 5); // 直接 0.5 ＋ バス 0.5
        Assert.Equal(0.5f, o[1], 5);
    }

    [Fact]
    public void 掛け率の傾き_範囲外のトラックは何もしない_一定なら傾けない()
    {
        var p = new SequencerProject();
        p.Tracks.Add(new SequencerTrack { Volume = 1f });
        MixerEngine engine = Engine(p);
        engine.SetGainRamp(-1, 0, 0, 0, 0);
        engine.SetGainRamp(1, 0, 0, 0, 0);
        engine.ClearGainRamp(-1);
        engine.ClearGainRamp(1);
        Assert.Equal(0.5f, Render(engine, 2, 0.5f)[0], 5);

        engine.SetGainRamp(0, 0.5f, 0.5f, 0.5f, 0.5f);
        Assert.Equal(0.25f, Render(engine, 2, 0.5f)[2], 5);
    }

    [Theory]
    [InlineData(1, 0f)] // 1 フレームの区間は傾けない（始めの値）
    [InlineData(0, 0f)]
    public void AddRamped_区間が1フレーム以下(int frames, float expected)
    {
        var target = new float[2];
        MixerEngine.AddRamped(new[] { 1f, 1f }, target, 0f, 0f, 1f, 1f, frames);
        Assert.Equal(expected, target[0]);
    }

    [Fact]
    public void 再生_送りとインサートのレーンはミキサーに入る()
    {
        var factory = new FakeEffectFactory();
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "a", TypeId = "fake" });
        p.Tracks[0].Automation.Add(new AutomationLane("insert.0.gain") { Points = { new AutomationPoint(0, 1) } }); // 正規化 1 = 2倍
        var synth = new FakeSynth { Level = 0.1f };
        synth.NoteOn(60, 1f);
        var player = new SequencePlayer(new TransportClock(), factory.Create) { StopAtEnd = false };
        player.SetSnapshot(PlaybackSnapshot.Build(p, new ISynthesizer[] { synth }));

        var buf = new float[8];
        player.Read(buf);
        Assert.Equal(0.1f, buf[0], 5); // 止まっている間は使わない

        player.Start(0);
        player.Read(buf);
        Assert.Equal(0.2f, buf[0], 5);
        Assert.Equal(2f, factory.Created[0].Parameters[0].Value);
    }

    [Fact]
    public void 画面_ミキサーのつまみはオートメーションの記録に渡る()
    {
        var events = new List<MixerKnobChangedEventArgs>();
        Vm.Mixer.KnobChanged += (_, e) => events.Add(e);
        Vm.Mixer.AddBusCommand.Execute(null);
        MixerStripViewModel strip = Vm.Mixer.Strips[0];
        SequencerTrack track = Vm.Document.Project.Tracks[0];

        strip.Volume = 0.5;
        strip.Pan = 0.25;
        strip.Sends[0].Level = 0.75;
        strip.AddInsertCommand.Execute("reverb");
        InsertParameterViewModel knob = strip.Inserts[0].Parameters[0];
        knob.Value = knob.Max;
        Assert.Equal(
            new[] { ("track.volume", 0.5), ("track.pan", 0.25), ("send.0.level", 0.75), ($"insert.0.{knob.Key}", 1.0) },
            events.Select(e => (e.ParameterId, Math.Round(e.Normalized, 5))));
        Assert.All(events, e => Assert.Same(track, e.Track));

        // バスのつまみ・マスターは知らせない
        events.Clear();
        Vm.Mixer.Strips[1].Volume = 0.1;
        Vm.Mixer.Strips[1].Pan = 0.1;
        Vm.Mixer.Strips[1].AddInsertCommand.Execute("reverb");
        Vm.Mixer.Strips[1].Inserts[0].Parameters[0].Value = 0;
        Vm.Mixer.Master.Volume = 0.3;
        Assert.Empty(events);

        // 再生中で書き込みが有効なら記録が始まる
        Vm.Automation.IsWriteEnabled = true;
        Vm.PlayCommand.Execute(null);
        strip.Volume = 0.2;
        Assert.True(Vm.Automation.IsTouched(track, "track.volume"));
    }

    [Fact]
    public void 画面_範囲が空のつまみは正規化値0()
    {
        var events = new List<MixerKnobChangedEventArgs>();
        var doc = new SequencerDocument();
        var vm = new MixerViewModel(doc, _ => new FlatEffect(), new[] { new MusicSoftware.Audio.Effects.EffectTypeInfo("flat", "平") });
        doc.Changed += (_, _) => vm.Refresh();
        vm.KnobChanged += (_, e) => events.Add(e);
        vm.Strips[0].AddInsertCommand.Execute("flat");
        vm.Strips[0].Inserts[0].Parameters[0].Value = 5; // 範囲が 1～1 なので値は変わらない
        Assert.Empty(events);
        doc.Project.Tracks[0].Inserts[0].Parameters["x"] = 0; // 保存値が範囲外のとき、範囲内（1）に直すと知らせる
        vm.Strips[0].Inserts[0].Parameters[0].Value = 1;
        Assert.Equal(0, Assert.Single(events).Normalized);
    }

    [Fact]
    public void 画面_オートメーションのレーン候補にミキサーのパラメーターが出る()
    {
        Vm.Mixer.AddBusCommand.Execute(null);
        Vm.Mixer.Strips[0].Sends[0].Level = 0.5;
        Vm.Mixer.Strips[0].AddInsertCommand.Execute("reverb");
        SequencerTrack track = Vm.Document.Project.Tracks[0];
        IReadOnlyList<AutomationParameterInfo> list = Vm.Automation.ParametersFor(track);

        Assert.Single(list, x => x.Id == "track.volume"); // 音量・パンは重ねない
        AutomationParameterInfo send = Assert.Single(list, x => x.Id == "send.0.level");
        Assert.Equal("送り：バス 1", send.DisplayName);
        Assert.Equal(0, send.DefaultValue);
        Assert.Equal("0.5", send.Format(0.5));
        Assert.Contains(list, x => x.Id.StartsWith("insert.0.", StringComparison.Ordinal));
    }

    /// <summary>範囲が空（最小＝最大）のつまみを1つ持つエフェクト。</summary>
    private sealed class FlatEffect : MusicSoftware.Audio.Effects.IEffect
    {
        public string TypeId => "flat";

        public string Name => "平";

        public bool Enabled { get; set; } = true;

        public IReadOnlyList<MusicSoftware.Audio.Effects.EffectParameter> Parameters { get; } =
            new[] { new MusicSoftware.Audio.Effects.EffectParameter { Key = "x", Name = "x", Min = 1, Max = 1, Default = 1 } };

        public double TailSeconds => 0;

        public NAudio.Wave.ISampleProvider Attach(NAudio.Wave.ISampleProvider input) => input;

        public void Prepare(int sampleRate, int channels)
        {
        }

        public void Process(Span<float> samples)
        {
        }

        public void Reset()
        {
        }
    }
}
