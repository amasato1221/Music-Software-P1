using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>MixerEngine（ミキサーの音の処理）のテスト。トラック i の音は左右とも values[i] の一定値にする。</summary>
public class MixerEngineTests
{
    private readonly FakeEffectFactory _factory = new();

    private MixerEngine Create(SequencerProject project, bool[]? audible = null)
    {
        var engine = new MixerEngine(48000, _factory.Create);
        engine.Apply(MixerSnapshot.Build(project, audible ?? project.Tracks.Select(_ => true).ToArray()));
        return engine;
    }

    private static SequencerProject Project(int tracks)
    {
        var p = new SequencerProject();
        for (int i = 0; i < tracks; i++)
        {
            p.Tracks.Add(new SequencerTrack { Volume = 1f });
        }

        return p;
    }

    private static float[] Render(MixerEngine engine, params float[] values)
    {
        var output = new float[8];
        var temp = new float[8];
        engine.Render(output, (i, buffer) =>
        {
            buffer.Fill(values[i]);
            return buffer.Length;
        }, temp);
        return output;
    }

    [Fact]
    public void 作成の引数()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MixerEngine(0));
        var engine = new MixerEngine(48000);
        Assert.Same(MixerSnapshot.Empty, engine.Snapshot);
        Assert.Throws<ArgumentNullException>(() => engine.Apply(null!));
    }

    [Fact]
    public void 既定の工場は内蔵エフェクトを使う()
    {
        SequencerProject p = Project(1);
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "a", TypeId = "unknown-type" });
        var engine = new MixerEngine(48000);
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.Null(engine.FindEffect("a"));
    }

    [Fact]
    public void 音量とパンとマスターを掛けて混ぜる()
    {
        SequencerProject p = Project(2);
        p.Tracks[0].Volume = 0.5f;
        p.Tracks[0].Pan = 0f; // 左だけ
        p.Tracks[1].Pan = 0.75f; // 左 0.5、右 1
        p.Mixer.MasterVolume = 0.5f;
        float[] o = Render(Create(p), 0.4f, 0.2f);

        // 左 = (0.4×0.5×1 + 0.2×1×0.5) × 0.5 = 0.15、右 = (0 + 0.2×1×1) × 0.5 = 0.1
        Assert.Equal(0.15f, o[0], 5);
        Assert.Equal(0.1f, o[1], 5);
    }

    [Fact]
    public void 鳴らさないトラックは混ぜない()
    {
        SequencerProject p = Project(2);
        float[] o = Render(Create(p, new[] { false, true }), 0.4f, 0.2f);
        Assert.Equal(0.2f, o[0], 5);
    }

    [Fact]
    public void 読んだ分だけ混ぜる()
    {
        SequencerProject p = Project(1);
        MixerEngine engine = Create(p);
        var output = new float[8];
        engine.Render(output, (_, buffer) =>
        {
            buffer.Fill(0.5f);
            return 4;
        }, new float[8]);
        Assert.Equal(new[] { 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 0f, 0f }, output);
    }

    [Fact]
    public void 送り_フェーダー後とフェーダー前()
    {
        SequencerProject p = Project(2);
        MixerEditing.AddBus(p);
        p.Mixer.Buses[0].Volume = 1f;
        p.Tracks[0].Volume = 0.5f;
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 0, Level = 0.5f }); // 後：0.4×0.5×0.5 = 0.1
        p.Tracks[1].Volume = 0f;
        p.Tracks[1].Sends.Add(new TrackSend { Bus = 0, Level = 0.5f, PreFader = true }); // 前：0.2×0.5 = 0.1（音量0でも送る）

        float[] o = Render(Create(p), 0.4f, 0.2f);

        // 直接 0.4×0.5 = 0.2 ＋ バス 0.2
        Assert.Equal(0.4f, o[0], 5);
        Assert.Equal(0.4f, o[1], 5);
    }

    [Fact]
    public void バス_ミュートとパンと音量()
    {
        SequencerProject p = Project(1);
        p.Tracks[0].Volume = 0f;
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 0, Level = 1f, PreFader = true });
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 1, Level = 1f, PreFader = true });
        p.Mixer.Buses.Add(new MixerBus { Volume = 0.5f, Pan = 1f });
        p.Mixer.Buses.Add(new MixerBus { Volume = 1f, Mute = true });
        float[] o = Render(Create(p), 0.4f);
        Assert.Equal(0f, o[0], 5);
        Assert.Equal(0.2f, o[1], 5);
    }

    [Fact]
    public void インサートを上から順にかけ_オフは素通し()
    {
        SequencerProject p = Project(1);
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "a", TypeId = "fake", Parameters = { ["gain"] = 2f } });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "b", TypeId = "fake", Parameters = { ["offset"] = 0.1f } });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "c", TypeId = "fake", Enabled = false, Parameters = { ["gain"] = 0f } });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "d", TypeId = "unknown" }); // 作れない種類は素通し
        MixerEngine engine = Create(p);
        Assert.Equal(3, _factory.Created.Count);
        Assert.All(_factory.Created, e => Assert.Equal((48000, 2), e.Prepared));
        Assert.Null(engine.FindEffect("d"));

        // (0.2×2)+0.1 = 0.5
        Assert.Equal(0.5f, Render(engine, 0.2f)[0], 5);

        // 順番を入れ替えると (0.2+0.1)×2 = 0.6
        MixerEditing.MoveInsert(p.Tracks[0].Inserts, 1, 0);
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.Equal(0.6f, Render(engine, 0.2f)[0], 5);
        Assert.Equal(3, _factory.Created.Count); // 作り直さない
    }

    [Fact]
    public void バスのインサート()
    {
        SequencerProject p = Project(1);
        p.Tracks[0].Volume = 0f;
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 0, Level = 1f, PreFader = true });
        p.Mixer.Buses.Add(new MixerBus { Volume = 1f, Inserts = { new InsertSlot { Id = "r", TypeId = "fake", Parameters = { ["gain"] = 0.5f } } } });
        Assert.Equal(0.1f, Render(Create(p), 0.2f)[0], 5);
    }

    [Fact]
    public void Apply_同じ識別子は使い回し_種類が変われば作り直し_消えたら捨てる()
    {
        SequencerProject p = Project(1);
        InsertSlot slot = new() { Id = "a", TypeId = "fake", Parameters = { ["gain"] = 1.5f } };
        p.Tracks[0].Inserts.Add(slot);
        MixerEngine engine = Create(p);
        FakeEffect first = _factory.Created[0];
        Assert.Equal(1.5f, first.Parameters[0].Value);

        // 値を変える：同じインスタンス。保存されていないキーは初期値に戻る
        first.Parameters[1].Value = 0.7f;
        slot.Parameters["gain"] = 0.5f;
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.Same(first, engine.FindEffect("a"));
        Assert.Equal(0.5f, first.Parameters[0].Value);
        Assert.Equal(0f, first.Parameters[1].Value);

        // 種類を変える：作り直す
        slot.TypeId = "fake2";
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.NotSame(first, engine.FindEffect("a"));
        Assert.Equal("fake2", engine.FindEffect("a")!.TypeId);

        // 知らない種類にする：なくなる
        slot.TypeId = "unknown";
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.Null(engine.FindEffect("a"));

        // 外す
        slot.TypeId = "fake";
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.NotNull(engine.FindEffect("a"));
        p.Tracks[0].Inserts.Clear();
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.Null(engine.FindEffect("a"));
    }

    [Fact]
    public void Apply_残すものと捨てるものが混ざっている()
    {
        SequencerProject p = Project(1);
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "keep", TypeId = "fake" });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "drop", TypeId = "fake" });
        MixerEngine engine = Create(p);
        p.Tracks[0].Inserts.RemoveAt(1);
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.NotNull(engine.FindEffect("keep"));
        Assert.Null(engine.FindEffect("drop"));
    }

    [Fact]
    public void Apply_同じ識別子が2つあっても1つ目だけ作る()
    {
        SequencerProject p = Project(2);
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "same", TypeId = "fake" });
        p.Tracks[1].Inserts.Add(new InsertSlot { Id = "same", TypeId = "fake" });
        Create(p);
        Assert.Single(_factory.Created);
    }

    [Fact]
    public void Apply_バスの数が変わったら作業領域を作り直す()
    {
        SequencerProject p = Project(1);
        p.Tracks[0].Volume = 0f;
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 0, Level = 1f, PreFader = true });
        MixerEngine engine = Create(p);
        Assert.Equal(0f, Render(engine, 0.2f)[0]); // バスがないので送りもない
        p.Mixer.Buses.Add(new MixerBus { Volume = 1f });
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        Assert.Equal(0.2f, Render(engine, 0.2f)[0], 5);
        engine.Apply(MixerSnapshot.Build(p, new[] { true })); // 同じ数なら作り直さない
        Assert.Equal(0.2f, Render(engine, 0.2f)[0], 5);
    }

    [Fact]
    public void メーターはピークを返して0に戻る()
    {
        SequencerProject p = Project(2);
        p.Tracks[0].Volume = 0.5f;
        p.Tracks[1].Sends.Add(new TrackSend { Bus = 0, Level = 1f });
        p.Mixer.Buses.Add(new MixerBus { Volume = 1f });
        MixerEngine engine = Create(p, new[] { true, true });
        Render(engine, -0.8f, 0.1f);
        MixerMeters m = engine.TakeMeters();
        Assert.Equal(0.4f, m.Channels[0], 5);
        Assert.Equal(0.1f, m.Channels[1], 5);
        Assert.Equal(0.1f, m.Buses[0], 5);
        Assert.Equal(0.2f, m.Master, 5); // -0.4 + 0.1 + 0.1
        MixerMeters zero = engine.TakeMeters();
        Assert.All(zero.Channels, v => Assert.Equal(0f, v));
        Assert.Equal(0f, zero.Master);
    }

    [Fact]
    public void Reset_すべてのエフェクトの状態を消す()
    {
        SequencerProject p = Project(1);
        p.Tracks[0].Inserts.Add(new InsertSlot { TypeId = "fake" });
        p.Mixer.Buses.Add(new MixerBus { Inserts = { new InsertSlot { TypeId = "fake" } } });
        MixerEngine engine = Create(p);
        engine.Reset();
        Assert.All(_factory.Created, e => Assert.Equal(1, e.ResetCount));
    }

    [Fact]
    public void AddScaled_奇数の長さは最後のサンプルを使わない()
    {
        var target = new float[3];
        float peak = MixerEngine.AddScaled(new[] { 1f, -2f, 3f }, target, 0.5f, 1f);
        Assert.Equal(new[] { 0.5f, -2f, 0f }, target);
        Assert.Equal(2f, peak);
    }

    [Fact]
    public void オートメーション_一覧()
    {
        SequencerProject p = Project(1);
        p.Mixer.Buses.Add(new MixerBus { Name = "リバーブ" });
        p.Mixer.Buses.Add(new MixerBus { Name = "ディレイ" });
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 1, Level = 0.5f });
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 0, Level = 0.5f });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "a", TypeId = "fake" });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "b", TypeId = "unknown" });
        MixerEngine engine = Create(p);

        Assert.Empty(engine.GetAutomatableParameters(-1));
        Assert.Empty(engine.GetAutomatableParameters(1));
        IReadOnlyList<AutomatableParameter> list = engine.GetAutomatableParameters(0);
        Assert.Equal(
            new[] { "track.volume", "track.pan", "send.0.level", "send.1.level", "insert.0.gain", "insert.0.offset", "insert.0.mode" },
            list.Select(x => x.Id));
        Assert.Equal("送り：リバーブ", list[2].Name);
        AutomatableParameter gain = list[4];
        Assert.Equal(("1. 偽エフェクト：倍率", 0d, 2d, 1d), (gain.Name, gain.Min, gain.Max, gain.Default));
    }

    [Fact]
    public void オートメーション_設定()
    {
        SequencerProject p = Project(1);
        p.Mixer.Buses.Add(new MixerBus { Volume = 1f });
        p.Tracks[0].Sends.Add(new TrackSend { Bus = 0, Level = 1f, PreFader = true });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "a", TypeId = "fake" });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "b", TypeId = "unknown" });
        MixerEngine engine = Create(p);

        // 見つからないもの
        Assert.False(engine.SetNormalized(-1, "track.volume", 1));
        Assert.False(engine.SetNormalized(1, "track.volume", 1));
        Assert.False(engine.SetNormalized(0, null!, 1));
        Assert.False(engine.SetNormalized(0, "send.1.level", 1)); // 送っていないバス
        Assert.False(engine.SetNormalized(0, "insert.5.gain", 1)); // スロットがない
        Assert.False(engine.SetNormalized(0, "insert.1.gain", 1)); // 作れなかったエフェクト
        Assert.False(engine.SetNormalized(0, "insert.0.nothing", 1)); // キーがない
        Assert.False(engine.SetNormalized(0, "unknown", 1));

        // 音量 0.5・パン右・送り 0・インサートの倍率 2倍（正規化 1）
        Assert.True(engine.SetNormalized(0, "track.volume", 0.5));
        Assert.True(engine.SetNormalized(0, "track.pan", 2)); // 範囲外は 1 に
        Assert.True(engine.SetNormalized(0, "send.0.level", double.NaN)); // NaN は 0
        Assert.True(engine.SetNormalized(0, "insert.0.gain", 1));
        Assert.Equal(2f, engine.FindEffect("a")!.Parameters[0].Value);

        float[] o = Render(engine, 0.1f);
        Assert.Equal(0f, o[0], 5); // パン右
        Assert.Equal(0.1f, o[1], 5); // 0.1×2×0.5

        // 設定を作り直すと元に戻る
        engine.Apply(MixerSnapshot.Build(p, new[] { true }));
        o = Render(engine, 0.1f);
        Assert.Equal(0.2f, o[0], 5); // 直接 0.1 ＋ 送り 0.1
    }
}
