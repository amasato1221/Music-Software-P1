using MusicSoftware.Audio.Dsp;
using MusicSoftware.AudioEdit.Timing;

namespace MusicSoftware.AudioEdit.Tests.Timing;

/// <summary>TimingMarker・BeatGrid・TimingMath（印の計算）のテスト。</summary>
public sealed class TimingMathTests
{
    private const int Rate = 48000;
    private const int Gap = TimingMath.MinGapFrames;

    [Fact]
    public void 印は動かしたかを持つ()
    {
        Assert.False(new TimingMarker(10, 10).IsMoved);
        Assert.True(new TimingMarker(10, 11).IsMoved);
    }

    [Theory]
    [InlineData(GridDivision.Quarter, false, 0.5)]
    [InlineData(GridDivision.Eighth, false, 0.25)]
    [InlineData(GridDivision.Sixteenth, false, 0.125)]
    [InlineData(GridDivision.ThirtySecond, false, 0.0625)]
    [InlineData(GridDivision.Eighth, true, 0.25 * 2 / 3)]
    public void グリッドの幅(GridDivision division, bool triplet, double expected)
    {
        var grid = new BeatGrid(120, 0.1);
        Assert.Equal(0.5, grid.BeatSeconds, 9);
        Assert.Equal(expected, grid.StepSeconds(division, triplet), 9);
    }

    [Fact]
    public void 一番近いグリッド()
    {
        var grid = new BeatGrid(120, 0.1);
        Assert.Equal(0.6, grid.Nearest(0.62, GridDivision.Quarter, false), 9);
        Assert.Equal(0.1, grid.Nearest(0.0, GridDivision.Quarter, false), 9);
        Assert.Equal(0.35, grid.Nearest(0.33, GridDivision.Eighth, false), 9);
    }

    [Fact]
    public void 動かす先は前後の印と端から間隔を空ける()
    {
        var markers = new[] { new TimingMarker(10000, 10000), new TimingMarker(20000, 20000), new TimingMarker(30000, 30000) };

        // 先頭の印：前は先頭（0）
        Assert.Equal(Gap, TimingMath.ClampTarget(markers, 0, 0, 40000));

        // 真ん中：前後の印
        Assert.Equal(10000 + Gap, TimingMath.ClampTarget(markers, 1, 5000, 40000));
        Assert.Equal(30000 - Gap, TimingMath.ClampTarget(markers, 1, 35000, 40000));
        Assert.Equal(22000, TimingMath.ClampTarget(markers, 1, 22000, 40000));

        // 最後の印：後ろは末尾
        Assert.Equal(40000 - Gap, TimingMath.ClampTarget(markers, 2, 50000, 40000));

        // 前後が詰まっているときは今の位置のまま
        var cramped = new[] { new TimingMarker(1000, 1000), new TimingMarker(1400, 1400), new TimingMarker(1800, 1800) };
        Assert.Equal(1400, TimingMath.ClampTarget(cramped, 1, 5000, 40000));
        Assert.Throws<ArgumentNullException>(() => TimingMath.ClampTarget(null!, 0, 0, 1));
    }

    [Fact]
    public void クオンタイズ_全部_強さ100と50と0()
    {
        // 120 BPM、1/4 → 0.5 秒ごと。0.52 秒と 1.03 秒の打点
        var markers = new[] { new TimingMarker(24960, 24960), new TimingMarker(49440, 49440) };
        var grid = new BeatGrid(120, 0);
        TimingMarker[] full = TimingMath.Quantize(markers, grid, GridDivision.Quarter, false, 1, null, Rate * 2, Rate);
        Assert.Equal(new[] { 24000, 48000 }, full.Select(m => m.TargetFrame));
        Assert.Equal(new[] { 24960, 49440 }, full.Select(m => m.SourceFrame));

        TimingMarker[] half = TimingMath.Quantize(markers, grid, GridDivision.Quarter, false, 0.5, null, Rate * 2, Rate);
        Assert.Equal(new[] { 24480, 48720 }, half.Select(m => m.TargetFrame));

        TimingMarker[] none = TimingMath.Quantize(markers, grid, GridDivision.Quarter, false, -1, null, Rate * 2, Rate);
        Assert.Equal(new[] { 24960, 49440 }, none.Select(m => m.TargetFrame));
        TimingMarker[] over = TimingMath.Quantize(markers, grid, GridDivision.Quarter, false, 5, null, Rate * 2, Rate);
        Assert.Equal(full, over);
        Assert.Throws<ArgumentNullException>(() => TimingMath.Quantize(null!, grid, GridDivision.Quarter, false, 1, null, 1, Rate));
    }

    [Fact]
    public void クオンタイズ_選んだ印だけ_対象外は動かした先のまま()
    {
        var markers = new[] { new TimingMarker(24960, 25500), new TimingMarker(49440, 49440) };
        TimingMarker[] result = TimingMath.Quantize(markers, new BeatGrid(120, 0), GridDivision.Quarter, false, 1, i => i == 1, Rate * 2, Rate);
        Assert.Equal(new[] { 25500, 48000 }, result.Select(m => m.TargetFrame));
    }

    [Fact]
    public void クオンタイズ_同じグリッドに寄る印は後ろへずらし_末尾にも間隔を残す()
    {
        // 0.49 秒と 0.51 秒は両方 0.5 秒へ寄る → 2つ目は間隔を空けて後ろへ
        var markers = new[] { new TimingMarker(23520, 23520), new TimingMarker(24480, 24480) };
        TimingMarker[] result = TimingMath.Quantize(markers, new BeatGrid(120, 0), GridDivision.Quarter, false, 1, null, Rate, Rate);
        Assert.Equal(new[] { 24000, 24000 + Gap }, result.Select(m => m.TargetFrame));

        // 末尾近くの打点は末尾のグリッドへ寄せても、末尾から間隔を残す
        var tail = new[] { new TimingMarker(47800, 47800) };
        TimingMarker[] r2 = TimingMath.Quantize(tail, new BeatGrid(120, 0), GridDivision.Quarter, false, 1, null, Rate, Rate);
        Assert.Equal(Rate - Gap, r2[0].TargetFrame);

        // 先頭近くの打点は先頭（0）のグリッドへ寄せても、先頭から間隔を空ける
        var head = new[] { new TimingMarker(300, 300) };
        Assert.Equal(Gap, TimingMath.Quantize(head, new BeatGrid(120, 0), GridDivision.Quarter, false, 1, null, Rate, Rate)[0].TargetFrame);
    }

    [Fact]
    public void 対応を作る_両端の印は使わず_倍率をかける()
    {
        var markers = new[] { new TimingMarker(0, 0), new TimingMarker(1000, 1500), new TimingMarker(4000, 4000) };
        TimeMap map = TimingMath.BuildMap(markers, 4000, 2);
        Assert.Equal(3, map.Count);
        Assert.Equal(3000, map.ToTarget(1000));
        Assert.Equal(8000, map.TargetLength);

        TimeMap plain = TimingMath.BuildMap(Array.Empty<TimingMarker>(), 4000, 1);
        Assert.True(plain.IsIdentity);

        Assert.Throws<ArgumentNullException>(() => TimingMath.BuildMap(null!, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TimingMath.BuildMap(markers, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TimingMath.BuildMap(markers, 4000, 0));
    }
}
