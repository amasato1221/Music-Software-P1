using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>MixerEditing のテスト。</summary>
public class MixerEditingTests
{
    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => MixerEditing.AddBus(null!));
        Assert.Throws<ArgumentNullException>(() => MixerEditing.RemoveBus(null!, 0));
        Assert.Throws<ArgumentNullException>(() => MixerEditing.FindSend(null!, 0));
        Assert.Throws<ArgumentNullException>(() => MixerEditing.SetSendLevel(null!, 0, 0));
        Assert.Throws<ArgumentNullException>(() => MixerEditing.SetSendPreFader(null!, 0, false));
        Assert.Throws<ArgumentNullException>(() => MixerEditing.AddInsert(null!, "fake"));
        Assert.Throws<ArgumentNullException>(() => MixerEditing.MoveInsert(null!, 0, 1));
        Assert.Throws<ArgumentNullException>(() => MixerEditing.Normalize(null!));
    }

    [Fact]
    public void AddBus_上限まで追加できる()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        for (int i = 0; i < MixerSettings.MaxBuses; i++)
        {
            Assert.Equal(i, MixerEditing.AddBus(p));
        }

        Assert.Equal("バス 1", p.Mixer.Buses[0].Name);
        Assert.Equal(-1, MixerEditing.AddBus(p));
        Assert.Equal(MixerSettings.MaxBuses, p.Mixer.Buses.Count);
    }

    [Fact]
    public void RemoveBus_送りを消し後ろの番号を詰める()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        MixerEditing.AddBus(p);
        MixerEditing.AddBus(p);
        MixerEditing.AddBus(p);
        SequencerTrack t = p.Tracks[0];
        t.Sends.Add(new TrackSend { Bus = 0, Level = 0.1f });
        t.Sends.Add(new TrackSend { Bus = 1, Level = 0.2f });
        t.Sends.Add(new TrackSend { Bus = 2, Level = 0.3f });

        Assert.True(MixerEditing.RemoveBus(p, 1));
        Assert.Equal(new[] { "バス 1", "バス 3" }, p.Mixer.Buses.Select(b => b.Name));
        Assert.Equal(new[] { (0, 0.1f), (1, 0.3f) }, t.Sends.Select(s => (s.Bus, s.Level)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void RemoveBus_範囲外はfalse(int index)
    {
        SequencerProject p = SequencerProject.CreateDefault();
        MixerEditing.AddBus(p);
        Assert.False(MixerEditing.RemoveBus(p, index));
        Assert.Single(p.Mixer.Buses);
    }

    [Fact]
    public void SetSendLevel_作成_変更_同じ値()
    {
        var t = new SequencerTrack();
        Assert.False(MixerEditing.SetSendLevel(t, 0, 0f)); // ない・量0 → 作らない
        Assert.Null(MixerEditing.FindSend(t, 0));
        Assert.True(MixerEditing.SetSendLevel(t, 0, 2f)); // ない・量>0 → 作る（1に収める）
        Assert.Equal(1f, MixerEditing.FindSend(t, 0)!.Level);
        Assert.False(MixerEditing.SetSendLevel(t, 0, 1f)); // 同じ値
        Assert.True(MixerEditing.SetSendLevel(t, 0, 0f)); // 0 にしても送りは残す
        Assert.Equal(0f, MixerEditing.FindSend(t, 0)!.Level);
    }

    [Fact]
    public void SetSendPreFader_作成_変更_同じ値()
    {
        var t = new SequencerTrack();
        Assert.True(MixerEditing.SetSendPreFader(t, 1, true));
        TrackSend send = MixerEditing.FindSend(t, 1)!;
        Assert.Equal((1, 0f, true), (send.Bus, send.Level, send.PreFader));
        Assert.False(MixerEditing.SetSendPreFader(t, 1, true));
        Assert.True(MixerEditing.SetSendPreFader(t, 1, false));
        Assert.False(send.PreFader);
    }

    [Fact]
    public void AddInsert_上限と空の種類()
    {
        var list = new List<InsertSlot>();
        Assert.Null(MixerEditing.AddInsert(list, ""));
        for (int i = 0; i < InsertSlot.MaxPerChannel; i++)
        {
            InsertSlot? slot = MixerEditing.AddInsert(list, "fake");
            Assert.NotNull(slot);
            Assert.Equal("fake", slot.TypeId);
            Assert.True(slot.Enabled);
        }

        Assert.Null(MixerEditing.AddInsert(list, "fake"));
        Assert.Equal(InsertSlot.MaxPerChannel, list.Select(s => s.Id).Distinct().Count());
    }

    [Theory]
    [InlineData(0, 2, true, "BCA")]
    [InlineData(2, 0, true, "CAB")]
    [InlineData(1, 1, false, "ABC")] // 同じ位置
    [InlineData(-1, 0, false, "ABC")] // from が範囲外（下）
    [InlineData(3, 0, false, "ABC")] // from が範囲外（上）
    [InlineData(0, -1, false, "ABC")] // to が範囲外（下）
    [InlineData(0, 3, false, "ABC")] // to が範囲外（上）
    public void MoveInsert(int from, int to, bool ok, string order)
    {
        var list = "ABC".Select(c => new InsertSlot { TypeId = c.ToString() }).ToList();
        Assert.Equal(ok, MixerEditing.MoveInsert(list, from, to));
        Assert.Equal(order, string.Concat(list.Select(s => s.TypeId)));
    }

    [Fact]
    public void Clone_識別子は新しく値は写す()
    {
        var slot = new InsertSlot { TypeId = "fake", Enabled = false, Parameters = { ["gain"] = 2f } };
        InsertSlot copy = slot.Clone();
        Assert.NotEqual(slot.Id, copy.Id);
        Assert.Equal(("fake", false, 2f), (copy.TypeId, copy.Enabled, copy.Parameters["gain"]));
        copy.Parameters["gain"] = 0f;
        Assert.Equal(2f, slot.Parameters["gain"]);
    }

    [Fact]
    public void Normalize_nullや範囲外を直す()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Mixer = null!;
        MixerEditing.Normalize(p);
        Assert.NotNull(p.Mixer);
        Assert.Empty(p.Mixer.Buses);

        p.Mixer.MasterVolume = float.NaN;
        p.Mixer.Buses = null!;
        p.Tracks[0].Sends = null!;
        MixerEditing.Normalize(p);
        Assert.Equal(1f, p.Mixer.MasterVolume);
        Assert.Empty(p.Mixer.Buses);

        p.Mixer.MasterVolume = 5f;
        p.Mixer.Buses = new List<MixerBus> { null!, new() { Name = null!, Volume = 3f, Pan = -2f, Inserts = null! } };
        for (int i = 0; i < 5; i++)
        {
            p.Mixer.Buses.Add(new MixerBus());
        }

        SequencerTrack t = p.Tracks[0];
        t.Group = 99;
        t.Inserts = new List<InsertSlot>
        {
            null!,
            new() { Id = "", TypeId = "fake" },
            new() { Id = "dup", TypeId = "fake", Parameters = null! },
            new() { Id = "dup", TypeId = "fake" },
            new() { Id = "x", TypeId = "" },
            new() { Id = "y", TypeId = "fake" },
            new() { Id = "z", TypeId = "fake" },
        };
        t.Sends = new List<TrackSend>
        {
            null!,
            new() { Bus = 0, Level = 3f },
            new() { Bus = 0, Level = 0.5f }, // 同じバスは最初の1つだけ
            new() { Bus = -1, Level = 0.5f },
            new() { Bus = 4, Level = 0.5f }, // 上限を超えたバス
            new() { Bus = 3, Level = -1f },
        };

        MixerEditing.Normalize(p);
        Assert.Equal(1f, p.Mixer.MasterVolume);
        Assert.Equal(MixerSettings.MaxBuses, p.Mixer.Buses.Count);
        MixerBus bus = p.Mixer.Buses[0];
        Assert.Equal(("バス", 1f, 0f), (bus.Name, bus.Volume, bus.Pan));
        Assert.Empty(bus.Inserts);
        Assert.Equal(SequencerTrack.MaxGroup, t.Group);
        Assert.Equal(InsertSlot.MaxPerChannel, t.Inserts.Count);
        Assert.Equal(4, t.Inserts.Select(s => s.Id).Distinct().Count());
        Assert.All(t.Inserts, s => Assert.False(string.IsNullOrEmpty(s.Id)));
        Assert.All(t.Inserts, s => Assert.NotNull(s.Parameters));
        Assert.Equal("dup", t.Inserts[1].Id);
        Assert.NotEqual("dup", t.Inserts[2].Id);
        Assert.Equal(new[] { (0, 1f), (3, 0f) }, t.Sends.Select(s => (s.Bus, s.Level)));
    }

    [Fact]
    public void Normalize_トラックとバスの間でも識別子の重複を直す()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Mixer.Buses.Add(new MixerBus { Inserts = { new InsertSlot { Id = "same", TypeId = "fake" } } });
        p.Tracks[0].Inserts.Add(new InsertSlot { Id = "same", TypeId = "fake" });
        MixerEditing.Normalize(p);
        Assert.Equal("same", p.Mixer.Buses[0].Inserts[0].Id);
        Assert.NotEqual("same", p.Tracks[0].Inserts[0].Id);
    }
}
