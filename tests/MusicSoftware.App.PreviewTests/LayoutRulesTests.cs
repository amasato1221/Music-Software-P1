namespace MusicSoftware.App.PreviewTests;

/// <summary>
/// <see cref="LayoutRules"/> のテスト。条件の組み合わせをすべて試す（複数条件網羅）。
/// 表は docs/tests/共通基盤_テスト仕様書.md の 3.24 を参照。
/// </summary>
public class LayoutRulesTests
{
    // 横スクロール: 見えている × バーが出ている × 例外の場所 の 8 通り（LR-01〜08）
    [Theory]
    [InlineData(true, true, false, true)] // LR-01 見えていて出ていて例外でない → 違反
    [InlineData(true, true, true, false)] // LR-02 例外の場所なら違反でない
    [InlineData(true, false, false, false)] // LR-03 バーが出ていない
    [InlineData(true, false, true, false)] // LR-04
    [InlineData(false, true, false, false)] // LR-05 見えていない（隠れたページなど）
    [InlineData(false, true, true, false)] // LR-06
    [InlineData(false, false, false, false)] // LR-07
    [InlineData(false, false, true, false)] // LR-08
    public void 横スクロールバーの違反を判定する(bool isVisible, bool shown, bool allowed, bool expected)
    {
        Assert.Equal(expected, LayoutRules.IsHorizontalScrollViolation(isVisible, shown, allowed));
    }

    // はみ出し: 見えている × 時間軸の中 × 左に出る × 右に出る の 16 通り（LC-01〜16）。見える範囲は 0〜800
    [Theory]
    [InlineData(true, false, -10, 900, true)] // LC-01 左右とも出る
    [InlineData(true, false, -10, 100, true)] // LC-02 左だけ出る
    [InlineData(true, false, 10, 900, true)] // LC-03 右だけ出る
    [InlineData(true, false, 10, 100, false)] // LC-04 収まっている
    [InlineData(true, true, -10, 900, false)] // LC-05 時間軸の中なら出てもよい
    [InlineData(true, true, -10, 100, false)] // LC-06
    [InlineData(true, true, 10, 900, false)] // LC-07
    [InlineData(true, true, 10, 100, false)] // LC-08
    [InlineData(false, false, -10, 900, false)] // LC-09 見えていなければ調べない
    [InlineData(false, false, -10, 100, false)] // LC-10
    [InlineData(false, false, 10, 900, false)] // LC-11
    [InlineData(false, false, 10, 100, false)] // LC-12
    [InlineData(false, true, -10, 900, false)] // LC-13
    [InlineData(false, true, -10, 100, false)] // LC-14
    [InlineData(false, true, 10, 900, false)] // LC-15
    [InlineData(false, true, 10, 100, false)] // LC-16
    public void はみ出しを判定する(bool isVisible, bool inTimeline, double left, double right, bool expected)
    {
        Assert.Equal(expected, LayoutRules.IsCutOff(isVisible, inTimeline, left, right, 0, 800));
    }

    // 境界値: 誤差 1 ピクセルまでは許す（LB-01〜04）
    [Theory]
    [InlineData(-1.0, 100, false)] // LB-01 左にちょうど誤差ぶん
    [InlineData(-1.5, 100, true)] // LB-02 左に誤差を超える
    [InlineData(10, 801.0, false)] // LB-03 右にちょうど誤差ぶん
    [InlineData(10, 801.5, true)] // LB-04 右に誤差を超える
    public void 誤差の境界を判定する(double left, double right, bool expected)
    {
        Assert.Equal(expected, LayoutRules.IsCutOff(true, false, left, right, 0, 800));
    }
}
