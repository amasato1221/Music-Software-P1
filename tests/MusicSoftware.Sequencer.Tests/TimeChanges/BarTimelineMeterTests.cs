using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests.TimeChanges;

/// <summary>拍子の変化点を含む小節の換算 BarTimeline のテスト（Issue #164、U-TC-10〜）。</summary>
public sealed class BarTimelineMeterTests
{
    // 4/4（1920）を 2 小節 → 3 小節目から 3/4（1440）→ 5 小節目から 6/8（1440、拍 240）
    private static BarTimeline Mixed() => new(4, 4, new[] { new MeterChange(4, 6, 8), new MeterChange(2, 3, 4) });

    [Fact]
    public void U_TC_10_変化点ごとに小節の長さを変えて数える()
    {
        BarTimeline t = Mixed();
        Assert.True(t.HasChanges);
        Assert.Equal(1920, t.TicksPerBar);
        Assert.Equal(new[] { 0L, 1920, 3840, 5280, 6720, 8160 }, Enumerable.Range(0, 6).Select(i => t.BarStart(i)));
        Assert.Equal(new[] { 1920L, 1920, 1440, 1440, 1440 }, Enumerable.Range(0, 5).Select(i => t.BarLength(i)));
        Assert.Equal(0, t.BarIndexAt(-10));
        Assert.Equal(1, t.BarIndexAt(3839));
        Assert.Equal(2, t.BarIndexAt(3840));
        Assert.Equal(3, t.BarIndexAt(6719));
        Assert.Equal(4, t.BarIndexAt(6720));
        Assert.Equal(5, t.BarIndexAt(8160));
        Assert.Equal(0, t.BarStart(-3));
        Assert.Equal(3840, t.FloorToBar(4000));
        Assert.Equal(5280, t.CeilingToBar(4000));
        Assert.Equal(5280, t.CeilingToBar(5280));
        Assert.Equal(0, t.CeilingToBar(-5));
        Assert.Equal(new[] { (0L, 0L, 4, 4), (2L, 3840L, 3, 4), (4L, 6720L, 6, 8) }, t.Meters);
    }

    [Fact]
    public void U_TC_11_位置と小節の拍子_拍の長さ()
    {
        BarTimeline t = Mixed();
        Assert.Equal((4, 4), t.MeterAt(-1));
        Assert.Equal((4, 4), t.MeterAt(3839));
        Assert.Equal((3, 4), t.MeterAt(3840));
        Assert.Equal((6, 8), t.MeterAt(99999));
        Assert.Equal((4, 4), t.MeterOfBar(-1));
        Assert.Equal((3, 4), t.MeterOfBar(3));
        Assert.Equal((6, 8), t.MeterOfBar(10));
        Assert.Equal(480, t.BeatTicksAt(4000));
        Assert.Equal(240, t.BeatTicksAt(7000));
    }

    [Fact]
    public void U_TC_12_次の拍の頭と小節の頭()
    {
        BarTimeline t = Mixed();
        Assert.Equal((0.0, true), t.NextBeat(0));
        Assert.Equal((480.0, false), t.NextBeat(1));
        Assert.Equal((1920.0, true), t.NextBeat(1441));
        Assert.Equal((3840.0, true), t.NextBeat(3841 - 480)); // 4/4 の 4 拍目の次は 3/4 の頭
        Assert.Equal((4320.0, false), t.NextBeat(3841));
        Assert.Equal((5280.0, true), t.NextBeat(4801));
        Assert.Equal((6720.0, true), t.NextBeat(6241)); // 3/4 の最後の拍の後は 6/8 の頭
        Assert.Equal((6960.0, false), t.NextBeat(6721)); // 6/8 は 8 分音符が 1 拍

        // 0 より前（カウントイン）は最初の拍子で数える
        Assert.Equal((-1920.0, true), t.NextBeat(-1920));
        Assert.Equal((-1440.0, false), t.NextBeat(-1919));
    }

    [Fact]
    public void U_TC_13_範囲の拍の頭()
    {
        BarTimeline t = Mixed();
        Assert.Equal(new[] { (3840L, true), (4320L, false), (4800L, false), (5280L, true) }, t.BeatsBetween(3500, 5280));
        Assert.Equal(new[] { (0L, true) }, t.BeatsBetween(-100, 0));
    }

    [Theory]
    [InlineData(120, 0.1, 1, 3)] // グリッド 120 × 0.1 = 12px ≧ 5 → グリッドの線（1 小節＝小節 1 本＋拍 3 本＋グリッド 12 本のうち範囲内）
    [InlineData(120, 0.02, 1, 3)] // グリッド 2.4px は狭い → 拍 9.6px の線
    [InlineData(120, 0.005, 1, 0)] // 拍も 2.4px で狭い → 小節の線だけ
    [InlineData(0, 0.1, 1, 3)] // グリッドなし → 拍の線まで
    public void U_TC_14_グリッドの線は狭ければ粗くする(long grid, double ppt, int bars, int beats)
    {
        BarTimeline t = new(4, 4);
        var lines = t.GridLines(0, 1919, grid, ppt).ToList();
        Assert.Equal(bars, lines.Count(l => l.Kind == GridLineKind.Bar));
        Assert.Equal(beats, lines.Count(l => l.Kind == GridLineKind.Beat));
        int expectedGrid = grid > 0 && grid * ppt >= 5 ? 12 : 0;
        Assert.Equal(expectedGrid, lines.Count(l => l.Kind == GridLineKind.Grid));
    }

    [Fact]
    public void U_TC_15_グリッドの線は拍子の変化点でずれない_範囲の途中から数える()
    {
        BarTimeline t = Mixed();
        var lines = t.GridLines(3000, 6720, 0, 1).ToList();
        Assert.DoesNotContain(lines, l => l.Tick < 3000);
        Assert.Contains((3360L, GridLineKind.Beat), lines); // 4/4 の 4 拍目
        Assert.Contains((3840L, GridLineKind.Bar), lines);
        Assert.Contains((5280L, GridLineKind.Bar), lines);
        Assert.Contains((6720L, GridLineKind.Bar), lines);
        Assert.DoesNotContain(lines, l => l.Tick == 5760 && l.Kind == GridLineKind.Bar);
    }

    [Theory]
    [InlineData(0, "1:1:000")]
    [InlineData(-480, "0:4:000")]
    [InlineData(-1921, "-1:4:479")]
    [InlineData(3840, "3:1:000")]
    [InlineData(5280 + 500, "4:2:020")]
    [InlineData(6720 + 250, "5:2:010")]
    public void U_TC_16_位置の表示は拍子の変化点から数える(long tick, string expected)
    {
        Assert.Equal(expected, Mixed().FormatPosition(tick));
    }

    [Fact]
    public void U_TC_17_使えない拍子は丸め_0以下の番号は最初の拍子を置き換える_同じ番号は後のもの()
    {
        var t = new BarTimeline(99, 3, new[] { new MeterChange(0, 2, 4), new MeterChange(3, 5, 8), new MeterChange(3, 7, 8), new MeterChange(-1, 3, 4) });
        Assert.Equal((3, 4), t.MeterOfBar(0));
        Assert.Equal((7, 8), t.MeterOfBar(3));
        Assert.Equal((32, 4), new BarTimeline(99, 3).MeterOfBar(0));
        Assert.Equal((1, 4), new BarTimeline(0, 4).MeterOfBar(0));
    }

    [Fact]
    public void U_TC_18_4分音符のティック数はプロジェクトに合わせる_1未満は1()
    {
        Assert.Equal(16, new BarTimeline(4, 4, null, 4).TicksPerBar);
        Assert.Equal(4, new BarTimeline(4, 4, null, 0).TicksPerBar);
        Assert.Equal(1, new BarTimeline(1, 16, null, 1).TicksPerBar); // 1×4/16 は 0 → 1
        var p = new SequencerProject { Numerator = 3, Denominator = 4 };
        p.MeterChanges.Add(new MeterChange(1, 2, 4));
        Assert.Equal(1440 + 960, BarTimeline.For(p).BarStart(2));
        Assert.Equal(1440 + 960, p.BuildTimeline().BarStart(2));
    }
}
