using MusicSoftware.Sequencer.Automation;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>AutomationCurve（点の並びの計算）のテスト。複合条件はテスト仕様書の MCC 表 A-MCC-1～3 に対応。</summary>
public class AutomationCurveTests
{
    private static AutomationPoint P(long tick, double value) => new(tick, value);

    private static readonly AutomationPoint[] Ramp = { P(100, 0.0), P(200, 1.0), P(300, 0.5) };

    // ───── ValueAt ─────

    [Fact]
    public void 値_引数の確認と点なし()
    {
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.ValueAt(null!, 0));
        Assert.Null(AutomationCurve.ValueAt(Array.Empty<AutomationPoint>(), 0));
    }

    [Theory]
    [InlineData(0, 0.0)] // 最初の点より前は最初の値
    [InlineData(100, 0.0)] // 点ちょうど
    [InlineData(150, 0.5)] // 間は直線
    [InlineData(200, 1.0)]
    [InlineData(250, 0.75)]
    [InlineData(300, 0.5)] // 最後の点ちょうど
    [InlineData(1000, 0.5)] // 最後の点より後は最後の値
    [InlineData(-50, 0.0)] // カウントイン中（負の位置）
    public void 値_直線でつなぐ(double tick, double expected)
    {
        Assert.Equal(expected, AutomationCurve.ValueAt(Ramp, tick)!.Value, 6);
    }

    [Fact]
    public void 値_1点だけなら常にその値()
    {
        var one = new[] { P(480, 0.3) };
        Assert.Equal(0.3, AutomationCurve.ValueAt(one, 0)!.Value, 6);
        Assert.Equal(0.3, AutomationCurve.ValueAt(one, 9999)!.Value, 6);
    }

    [Fact]
    public void 値_同じ位置の2点は段差_後の点の値()
    {
        var step = new[] { P(0, 0.2), P(100, 0.2), P(100, 0.9), P(200, 0.9) };
        Assert.Equal(0.2, AutomationCurve.ValueAt(step, 99.9)!.Value, 6);
        Assert.Equal(0.9, AutomationCurve.ValueAt(step, 100)!.Value, 6);
    }

    [Fact]
    public void 上界_位置より後ろの最初の点()
    {
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.UpperBound(null!, 0));
        Assert.Equal(0, AutomationCurve.UpperBound(Ramp, 99));
        Assert.Equal(1, AutomationCurve.UpperBound(Ramp, 100));
        Assert.Equal(3, AutomationCurve.UpperBound(Ramp, 300));
        Assert.Equal(0, AutomationCurve.UpperBound(Array.Empty<AutomationPoint>(), 0));
    }

    // ───── Normalize・ClampValue ─────

    [Fact]
    public void 正規化_nullは空_範囲外を直して並べる()
    {
        Assert.Empty(AutomationCurve.Normalize(null));
        List<AutomationPoint> result = AutomationCurve.Normalize(new[] { P(300, 2), P(-10, -1), P(100, 0.5), P(100, double.NaN) });
        Assert.Equal(new[] { P(0, 0), P(100, 0.5), P(100, 0), P(300, 1) }, result);
    }

    [Theory]
    [InlineData(-0.1, 0)]
    [InlineData(0.4, 0.4)]
    [InlineData(1.5, 1)]
    [InlineData(double.NaN, 0)]
    public void 値を収める(double value, double expected)
    {
        Assert.Equal(expected, AutomationCurve.ClampValue(value));
    }

    // ───── Add・RemoveAt・Move ─────

    [Fact]
    public void 追加_位置の順に入る_同じ位置は置き換え()
    {
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.Add(null!, 0, 0));
        (List<AutomationPoint> a, int ia) = AutomationCurve.Add(Ramp, 150, 0.4);
        Assert.Equal(1, ia);
        Assert.Equal(new[] { P(100, 0), P(150, 0.4), P(200, 1), P(300, 0.5) }, a);

        (List<AutomationPoint> b, int ib) = AutomationCurve.Add(Ramp, 200, 0.1);
        Assert.Equal(1, ib);
        Assert.Equal(new[] { P(100, 0), P(200, 0.1), P(300, 0.5) }, b);

        (List<AutomationPoint> c, int ic) = AutomationCurve.Add(Array.Empty<AutomationPoint>(), -5, 3);
        Assert.Equal(0, ic);
        Assert.Equal(new[] { P(0, 1) }, c);

        // 元の並びは変えない
        Assert.Equal(3, Ramp.Length);
    }

    [Theory]
    [InlineData(-1, 3)]
    [InlineData(0, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    public void 削除_範囲外は何もしない(int index, int expectedCount)
    {
        Assert.Equal(expectedCount, AutomationCurve.RemoveAt(Ramp, index).Count);
    }

    [Fact]
    public void 削除_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.RemoveAt(null!, 0));
    }

    // MCC：前の点の有無（index > 0）× 後の点の有無（index < Count-1）（A-MCC-2）
    [Theory]
    [InlineData(0, -50, 0.3, 0, 0.3)] // 前なし・後あり：0 より前には行かない
    [InlineData(0, 500, 0.3, 200, 0.3)] // 前なし・後あり：後の点を越えない
    [InlineData(1, 50, 2.0, 100, 1.0)] // 前あり・後あり：前の点より前に行かない、値は 1 まで
    [InlineData(1, 250, -1.0, 250, 0.0)] // 前あり・後あり：間ならそのまま
    [InlineData(2, 100, 0.2, 200, 0.2)] // 前あり・後なし：前の点より前に行かない
    [InlineData(2, 9000, 0.2, 9000, 0.2)] // 前あり・後なし：後ろはいくらでも
    public void 移動_前後の点の間に収める(int index, long tick, double value, long expectedTick, double expectedValue)
    {
        List<AutomationPoint> result = AutomationCurve.Move(Ramp, index, tick, value);
        Assert.Equal(P(expectedTick, expectedValue), result[index]);
    }

    [Fact]
    public void 移動_1点だけ_範囲外の番号_null()
    {
        Assert.Equal(new[] { P(0, 0.5) }, AutomationCurve.Move(new[] { P(10, 0.1) }, 0, -3, 0.5));
        Assert.Equal(Ramp, AutomationCurve.Move(Ramp, -1, 0, 0));
        Assert.Equal(Ramp, AutomationCurve.Move(Ramp, 3, 0, 0));
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.Move(null!, 0, 0, 0));
    }

    // ───── ReplaceRange ─────

    [Fact]
    public void 範囲の置き換え_範囲の中だけ入れ替える()
    {
        List<AutomationPoint> result = AutomationCurve.ReplaceRange(Ramp, 150, 300, new[] { P(250, 2), P(160, 0.1) });
        Assert.Equal(new[] { P(100, 0), P(160, 0.1), P(250, 1) }, result);
    }

    [Fact]
    public void 範囲の置き換え_逆向きの範囲_空の点_引数の確認()
    {
        Assert.Equal(new[] { P(300, 0.5) }, AutomationCurve.ReplaceRange(Ramp, 250, 0, Array.Empty<AutomationPoint>()));
        Assert.Equal(new[] { P(0, 0.2), P(100, 0), P(200, 1), P(300, 0.5) }, AutomationCurve.ReplaceRange(Ramp, 0, 0, new[] { P(-3, 0.2) }));
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.ReplaceRange(null!, 0, 1, Array.Empty<AutomationPoint>()));
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.ReplaceRange(Ramp, 0, 1, null!));
    }

    // ───── Thin ─────

    [Fact]
    public void 間引き_引数の確認_2点以下はそのまま()
    {
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.Thin(null!, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AutomationCurve.Thin(Ramp, -0.1));
        Assert.Equal(new[] { P(0, 0), P(10, 1) }, AutomationCurve.Thin(new[] { P(0, 0), P(10, 1) }, 0.1));
        Assert.Empty(AutomationCurve.Thin(Array.Empty<AutomationPoint>(), 0.1));
    }

    [Fact]
    public void 間引き_直線上の点は消し_曲がり角は残す()
    {
        var points = new[] { P(0, 0), P(10, 0.1), P(20, 0.2), P(30, 0.3), P(40, 0.1) };
        Assert.Equal(new[] { P(0, 0), P(30, 0.3), P(40, 0.1) }, AutomationCurve.Thin(points, 0.001));
    }

    // MCC：cur.Tick == prev.Tick || cur.Tick == next.Tick || |ずれ| > 許容差（A-MCC-3）
    [Theory]
    [InlineData(10, 0.5, 20, false)] // F F F → 消す（直線上）
    [InlineData(10, 0.9, 20, true)] // F F T → 残す（直線から離れている）
    [InlineData(10, 0.5, 10, true)] // F T F → 残す（次の点と同じ位置＝段差）
    [InlineData(0, 0.5, 20, true)] // T F F → 残す（前の点と同じ位置＝段差）
    public void 間引き_残す条件(long curTick, double curValue, long nextTick, bool kept)
    {
        // 前 = (0, 0.5)、cur、次 = (nextTick, 0.5)、最後 = (100, 0.5)
        AutomationPoint cur = P(curTick, curValue);
        var points = new[] { P(0, 0.5), cur, P(nextTick, 0.5), P(100, 0.5) };
        List<AutomationPoint> result = AutomationCurve.Thin(points, 0.01);
        Assert.Equal(kept, result[1] == cur);
    }

    [Fact]
    public void 間引き_前と次が同じ位置なら前の値で比べる()
    {
        // prev(0,0.5)、cur(0,…) は位置が同じなので残る。そのあと prev=cur、next も同じ位置
        var points = new[] { P(0, 0.5), P(0, 0.6), P(0, 0.7) };
        Assert.Equal(points, AutomationCurve.Thin(points, 1));
    }

    // ───── HitTest ─────

    // MCC：位置の差 <= 許容差 && 値の差 <= 許容差（A-MCC-1）
    [Theory]
    [InlineData(105, 0.02, 0)] // T T → 当たり
    [InlineData(150, 0.02, -1)] // F T
    [InlineData(105, 0.5, -1)] // T F
    [InlineData(150, 0.5, -1)] // F F
    public void 当たり判定_位置と値の両方が近いこと(double tick, double value, int expected)
    {
        Assert.Equal(expected, AutomationCurve.HitTest(Ramp, tick, value, 10, 0.05));
    }

    [Fact]
    public void 当たり判定_いちばん近い点_許容差0_null()
    {
        var points = new[] { P(100, 0.5), P(104, 0.5), P(110, 0.5) };
        Assert.Equal(1, AutomationCurve.HitTest(points, 105, 0.5, 10, 0.1));
        Assert.Equal(0, AutomationCurve.HitTest(points, 100, 0.5, 0, 0));
        Assert.Equal(-1, AutomationCurve.HitTest(points, 101, 0.5, 0, 0));
        Assert.Throws<ArgumentNullException>(() => AutomationCurve.HitTest(null!, 0, 0, 1, 1));
    }
}
