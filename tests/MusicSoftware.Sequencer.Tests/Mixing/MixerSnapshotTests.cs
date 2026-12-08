using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>MixerSnapshot のテスト。</summary>
public class MixerSnapshotTests
{
    [Fact]
    public void 空の写し()
    {
        Assert.Empty(MixerSnapshot.Empty.Channels);
        Assert.Empty(MixerSnapshot.Empty.Buses);
        Assert.Equal(1f, MixerSnapshot.Empty.MasterVolume);
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => MixerSnapshot.Build(null!, Array.Empty<bool>()));
        SequencerProject p = SequencerProject.CreateDefault();
        Assert.Throws<ArgumentNullException>(() => MixerSnapshot.Build(p, null!));
        Assert.Throws<ArgumentException>(() => MixerSnapshot.Build(p, Array.Empty<bool>()));
    }

    [Fact]
    public void プロジェクトの値を写し範囲外は収める()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Mixer.MasterVolume = 3f;
        p.Mixer.Buses.Add(new MixerBus { Name = "リバーブ", Volume = -1f, Pan = 2f, Mute = true });
        p.Mixer.Buses.Add(new MixerBus { Name = null!, Inserts = null! });
        SequencerTrack t = p.Tracks[0];
        t.Volume = 2f;
        t.Pan = -1f;
        t.Inserts.Add(new InsertSlot { Id = "a", TypeId = "fake", Enabled = false, Parameters = { ["gain"] = 2f } });
        t.Inserts.Add(new InsertSlot { Id = "b", TypeId = "" }); // 種類が空は除く
        t.Inserts.Add(null!);
        t.Sends.Add(new TrackSend { Bus = 0, Level = 2f, PreFader = true });
        t.Sends.Add(new TrackSend { Bus = 1, Level = 0f }); // 量 0 は除く
        t.Sends.Add(new TrackSend { Bus = 5, Level = 0.5f }); // ないバスは除く
        t.Sends.Add(new TrackSend { Bus = -1, Level = 0.5f });
        t.Sends.Add(null!);

        MixerSnapshot s = MixerSnapshot.Build(p, new[] { false });
        Assert.Equal(1f, s.MasterVolume);
        ChannelState c = Assert.Single(s.Channels);
        Assert.Equal(1f, c.Volume);
        Assert.Equal(0f, c.Pan);
        Assert.False(c.Audible);
        InsertState insert = Assert.Single(c.Inserts);
        Assert.Equal(("a", "fake", false, 2f), (insert.Id, insert.TypeId, insert.Enabled, insert.Parameters["gain"]));
        Assert.Equal(new SendState(0, 1f, true), Assert.Single(c.Sends));
        Assert.Equal(2, s.Buses.Count);
        Assert.Equal(("リバーブ", 0f, 1f, true), (s.Buses[0].Name, s.Buses[0].Volume, s.Buses[0].Pan, s.Buses[0].Mute));
        Assert.Equal("", s.Buses[1].Name);
        Assert.Empty(s.Buses[1].Inserts);
    }

    [Fact]
    public void ミキサーやリストがnullでも作れる_上限を超えた分は使わない()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Sends = null!;
        p.Tracks[0].Inserts = null!;
        p.Mixer = null!;
        MixerSnapshot s = MixerSnapshot.Build(p, new[] { true });
        Assert.Empty(s.Buses);
        Assert.Empty(s.Channels[0].Inserts);
        Assert.Empty(s.Channels[0].Sends);

        p.Mixer = new MixerSettings { Buses = null! };
        Assert.Empty(MixerSnapshot.Build(p, new[] { true }).Buses);

        p.Mixer = new MixerSettings();
        for (int i = 0; i < 6; i++)
        {
            p.Mixer.Buses.Add(new MixerBus());
        }

        p.Tracks[0].Inserts = Enumerable.Range(0, 6).Select(i => new InsertSlot { Id = null!, TypeId = "fake", Parameters = null! }).ToList();
        p.Tracks[0].Sends = new List<TrackSend> { new() { Bus = 4, Level = 1 } };
        s = MixerSnapshot.Build(p, new[] { true });
        Assert.Equal(MixerSettings.MaxBuses, s.Buses.Count);
        Assert.Equal(InsertSlot.MaxPerChannel, s.Channels[0].Inserts.Count);
        Assert.Equal("", s.Channels[0].Inserts[0].Id);
        Assert.Empty(s.Channels[0].Inserts[0].Parameters);
        Assert.Empty(s.Channels[0].Sends); // バス4（5本目）は使わない
    }

    [Fact]
    public void 写しは元の変更の影響を受けない()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Inserts.Add(new InsertSlot { TypeId = "fake", Parameters = { ["gain"] = 1.5f } });
        MixerSnapshot s = MixerSnapshot.Build(p, new[] { true });
        p.Tracks[0].Inserts[0].Parameters["gain"] = 0f;
        Assert.Equal(1.5f, s.Channels[0].Inserts[0].Parameters["gain"]);
    }
}
