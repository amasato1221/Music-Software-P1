using MusicSoftware.Sampler.Engine;

namespace MusicSoftware.Sampler.Tests.Engine;

/// <summary>SampleRegion（切り出し範囲）のテスト。Normalize の複合条件は仕様書 3.1 を参照。</summary>
public class SampleRegionTests
{
    private const double Gap = SampleRegion.MinGap;

    [Fact]
    public void 正しい範囲はそのまま()
    {
        var r = new SampleRegion(0.1, 0.9, 0.2, 0.8, true);
        Assert.Equal(r, r.Normalize());
    }

    [Fact]
    public void 範囲外とNaNは0から1に収める()
    {
        SampleRegion r = new SampleRegion(double.NaN, 5, -1, 2, false).Normalize();
        Assert.Equal(0, r.Start);
        Assert.Equal(1, r.End);
        Assert.Equal(0, r.LoopStart);
        Assert.Equal(1, r.LoopEnd);
    }

    [Fact]
    public void 終了が開始より前_後ろに余裕があれば終了をずらす()
    {
        SampleRegion r = new SampleRegion(0.5, 0.2, 0, 1, false).Normalize();
        Assert.Equal(0.5, r.Start);
        Assert.Equal(0.5 + Gap, r.End, 9);
    }

    [Fact]
    public void 終了が開始より前_後ろに余裕がなければ開始を戻す()
    {
        SampleRegion r = new SampleRegion(1, 1, 0, 1, false).Normalize();
        Assert.Equal(1 - Gap, r.Start, 9);
        Assert.Equal(1, r.End);
    }

    [Fact]
    public void ループは鳴らす範囲の内側に収める()
    {
        SampleRegion r = new SampleRegion(0.2, 0.6, 0.1, 0.9, true).Normalize();
        Assert.Equal(0.2, r.LoopStart);
        Assert.Equal(0.6, r.LoopEnd);
    }

    [Fact]
    public void ループの終わりが始まりより前_余裕があれば終わりをずらす()
    {
        SampleRegion r = new SampleRegion(0, 1, 0.5, 0.3, true).Normalize();
        Assert.Equal(0.5, r.LoopStart);
        Assert.Equal(0.5 + Gap, r.LoopEnd, 9);
    }

    [Fact]
    public void ループの終わりが始まりより前_余裕がなければ始まりを戻す()
    {
        SampleRegion r = new SampleRegion(0, 0.5, 0.5, 0.5, true).Normalize();
        Assert.Equal(0.5 - Gap, r.LoopStart, 9);
        Assert.Equal(0.5, r.LoopEnd);
    }

    [Theory]
    [InlineData(0.5, 100, 50)]
    [InlineData(2, 100, 100)]
    [InlineData(-1, 100, 0)]
    public void 割合をフレームにする(double ratio, int frames, int expected)
    {
        Assert.Equal(expected, SampleRegion.ToFrame(ratio, frames));
    }

    [Fact]
    public void 全体()
    {
        Assert.Equal(new SampleRegion(0, 1, 0, 1, false), SampleRegion.Full);
    }
}
