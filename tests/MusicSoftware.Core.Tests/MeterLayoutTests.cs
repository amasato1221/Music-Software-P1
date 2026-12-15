using MusicSoftware.Core.Theme;

namespace MusicSoftware.Core.Tests;

/// <summary>MeterLayout（メーターの帯・音割れの印・ピークの線の配置）のテスト。docs/tests/共通基盤_テスト仕様書.md 3.28。</summary>
public class MeterLayoutTests
{
    // ── HasLamp：長さ > (6+1)*2 = 14 の境界（判定条件） ──

    [Theory]
    [InlineData(15, 10, true, true)]    // 横・長さ15 > 14
    [InlineData(14, 10, true, false)]   // 横・ちょうど14（境界）
    [InlineData(10, 15, false, true)]   // 縦は高さで見る
    [InlineData(100, 14, false, false)] // 縦・幅が広くても高さ14なら置かない
    public void 印は長さが14より長いときだけ置く(double w, double h, bool horizontal, bool expected)
        => Assert.Equal(expected, MeterLayout.HasLamp(w, h, horizontal));

    [Fact]
    public void 帯の範囲_横は右端の印とすき間を除く()
        => Assert.Equal(new MeterBox(0, 0, 93, 10), MeterLayout.BarArea(100, 10, true));

    [Fact]
    public void 帯の範囲_縦は上端の印とすき間を除く()
        => Assert.Equal(new MeterBox(0, 7, 10, 93), MeterLayout.BarArea(10, 100, false));

    [Fact]
    public void 帯の範囲_印を置けないときは全体_負の大きさは0()
    {
        Assert.Equal(new MeterBox(0, 0, 10, 4), MeterLayout.BarArea(10, 4, true));
        Assert.Equal(new MeterBox(0, 0, 0, 0), MeterLayout.BarArea(-5, -1, true));
    }

    [Fact]
    public void 印の範囲_横は右端_縦は上端_置けないときはnull()
    {
        Assert.Equal(new MeterBox(94, 0, 6, 10), MeterLayout.LampArea(100, 10, true));
        Assert.Equal(new MeterBox(0, 0, 10, 6), MeterLayout.LampArea(10, 100, false));
        Assert.Null(MeterLayout.LampArea(14, 10, true));
        Assert.Null(MeterLayout.LampArea(-1, -1, false));
    }

    [Fact]
    public void 区間_横は左から_縦は下から帯の中に伸びる()
    {
        var seg = new MeterSegment(0.2, 0.6, MeterZone.Low);
        Assert.Equal(new MeterBox(20, 0, 40, 10), MeterLayout.Segment(new MeterBox(0, 0, 100, 10), seg, true));
        Assert.Equal(new MeterBox(0, 47, 10, 40), MeterLayout.Segment(new MeterBox(0, 7, 10, 100), seg, false));
    }

    // ── PeakLine：NaN／0 以下／途中／端（1 超を収める）／帯が細い ──

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(0.0)]
    [InlineData(-0.5)]
    public void ピークの線_NaNと0以下は出さない(double peak)
        => Assert.Null(MeterLayout.PeakLine(new MeterBox(0, 0, 100, 10), peak, true));

    [Fact]
    public void ピークの線_横は位置の手前に太さ2で引く()
        => Assert.Equal(new MeterBox(48, 0, 2, 10), MeterLayout.PeakLine(new MeterBox(0, 0, 100, 10), 0.5, true));

    [Fact]
    public void ピークの線_縦は下からの位置に引く()
        => Assert.Equal(new MeterBox(0, 57, 10, 2), MeterLayout.PeakLine(new MeterBox(0, 7, 10, 100), 0.5, false));

    [Fact]
    public void ピークの線_1を超えたら端に収め_始まりでは内側に寄せる()
    {
        Assert.Equal(new MeterBox(98, 0, 2, 10), MeterLayout.PeakLine(new MeterBox(0, 0, 100, 10), 1.5, true));
        Assert.Equal(new MeterBox(0, 0, 2, 10), MeterLayout.PeakLine(new MeterBox(0, 0, 100, 10), 0.01, true));
    }

    [Fact]
    public void ピークの線_帯が太さより短いときは帯の長さに合わせる()
        => Assert.Equal(new MeterBox(0, 0, 1, 10), MeterLayout.PeakLine(new MeterBox(0, 0, 1, 10), 0.5, true));

    // ── ZoneAt：0.7・0.9 の境界、NaN と範囲外 ──

    [Theory]
    [InlineData(double.NaN, MeterZone.Low)]
    [InlineData(-1.0, MeterZone.Low)]
    [InlineData(0.7, MeterZone.Low)]
    [InlineData(0.71, MeterZone.Mid)]
    [InlineData(0.9, MeterZone.Mid)]
    [InlineData(0.91, MeterZone.High)]
    [InlineData(2.0, MeterZone.High)]
    public void 線の色は位置の区間(double level, MeterZone expected)
        => Assert.Equal(expected, MeterLayout.ZoneAt(level));
}
