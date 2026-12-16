using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests.TimeChanges;

/// <summary>テンポの変化点の換算 TempoMap のテスト（Issue #164、U-TC-01〜）。</summary>
public sealed class TempoMapTests
{
    private const int Ppq = SequencerProject.Ppq;

    // 120 BPM → 960 tick/秒、240 BPM → 1920 tick/秒
    private static TempoMap TwoTempos() => new(120, new[] { new TempoChange(1920, 240) });

    [Fact]
    public void U_TC_01_変化点なしは一定のテンポ()
    {
        var map = new TempoMap(120);
        Assert.False(map.HasChanges);
        Assert.Equal(120, map.InitialTempo);
        Assert.Equal(1.0, map.SecondsAt(960), 9);
        Assert.Equal(960, map.TickAt(1.0), 9);
        Assert.Equal(double.PositiveInfinity, map.NextChangeAfter(0));
        Assert.Equal(new[] { (0L, 120.0) }, map.Points);
    }

    [Fact]
    public void U_TC_02_変化点の前後で秒の進み方が変わる()
    {
        TempoMap map = TwoTempos();
        Assert.True(map.HasChanges);
        Assert.Equal(120, map.TempoAt(1919));
        Assert.Equal(240, map.TempoAt(1920));
        Assert.Equal(2.0, map.SecondsAt(1920), 9);
        Assert.Equal(2.5, map.SecondsAt(1920 + 960), 9);
        Assert.Equal(1920 + 960, map.TickAt(2.5), 9);
        Assert.Equal(1920, map.TickAt(2.0), 9); // ちょうど変化点
        Assert.Equal(1.5, map.SecondsBetween(960, 2880), 9);
        Assert.Equal(-1.5, map.SecondsBetween(2880, 960), 9);
        Assert.Equal(2880, map.TickAfter(960, 1.5), 9);
        Assert.Equal(1920, map.NextChangeAfter(0));
        Assert.Equal(double.PositiveInfinity, map.NextChangeAfter(1920));
        Assert.Equal(1920 * 1.0 / 60 * 240 / 1920 * Ppq / 1, map.TicksPerSecondAt(2000), 9);
    }

    [Fact]
    public void U_TC_03_0より前は最初のテンポで延ばす()
    {
        TempoMap map = TwoTempos();
        Assert.Equal(120, map.TempoAt(-480));
        Assert.Equal(-0.5, map.SecondsAt(-480), 9);
        Assert.Equal(-480, map.TickAt(-0.5), 9);
    }

    [Fact]
    public void U_TC_04_位置0以下の変化点は最初のテンポを置き換え_同じ位置は後のものを使い_範囲外は丸める()
    {
        var map = new TempoMap(1000, new[]
        {
            new TempoChange(960, 60),
            new TempoChange(-5, 100),
            new TempoChange(960, 90),
            new TempoChange(480, 5),
        });
        Assert.Equal(100, map.InitialTempo);
        Assert.Equal(new[] { (0L, 100.0), (480L, SequencerProject.MinTempo), (960L, 90.0) }, map.Points);
        Assert.Equal(SequencerProject.MaxTempo, new TempoMap(1000, null).InitialTempo);
    }

    [Fact]
    public void U_TC_05_プロジェクトから作る_nullは例外()
    {
        var p = new SequencerProject { Tempo = 90 };
        p.TempoChanges.Add(new TempoChange(1920, 180));
        TempoMap map = TempoMap.For(p);
        Assert.Equal(90, map.InitialTempo);
        Assert.Equal(180, map.TempoAt(5000));
        Assert.Equal(180, p.BuildTempoMap().TempoAt(5000));
        Assert.Throws<ArgumentNullException>(() => TempoMap.For(null!));
    }

    [Fact]
    public void U_TC_06_3つ以上の区間でも往復で同じ値になる()
    {
        var map = new TempoMap(60, new[] { new TempoChange(480, 120), new TempoChange(1440, 30) });
        foreach (double tick in new[] { 0.0, 100, 480, 1000, 1440, 5000 })
        {
            Assert.Equal(tick, map.TickAt(map.SecondsAt(tick)), 6);
        }

        // 60 BPM で 480 ティック＝1 秒、120 BPM で 960 ティック＝1 秒、30 BPM で 240 ティック＝1 秒
        Assert.Equal(3.0, map.SecondsAt(1440 + 240), 9);
    }
}
