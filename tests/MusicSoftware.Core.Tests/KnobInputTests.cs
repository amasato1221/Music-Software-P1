using MusicSoftware.Core.Theme;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// つまみのキー操作と数値入力の計算（KnobInput、Issue #127）のテスト。
/// 条件の組み合わせ（MCC）は docs/tests/共通基盤_テスト仕様書.md の 3.23 を参照。
/// </summary>
public class KnobInputTests
{
    [Theory]
    [InlineData("Up", KnobKey.Increase)]
    [InlineData("Right", KnobKey.Increase)]
    [InlineData("Down", KnobKey.Decrease)]
    [InlineData("Left", KnobKey.Decrease)]
    [InlineData("PageUp", KnobKey.PageIncrease)]
    [InlineData("Prior", KnobKey.PageIncrease)] // PageUp の別名
    [InlineData("PageDown", KnobKey.PageDecrease)]
    [InlineData("Next", KnobKey.PageDecrease)] // PageDown の別名
    [InlineData("Home", KnobKey.Reset)]
    [InlineData("Enter", KnobKey.BeginInput)]
    [InlineData("Return", KnobKey.BeginInput)] // Enter の別名
    [InlineData("F2", KnobKey.BeginInput)]
    [InlineData("A", KnobKey.None)]
    [InlineData("End", KnobKey.None)]
    public void キーの名前から操作を求める(string key, KnobKey expected)
        => Assert.Equal(expected, KnobInput.FromKeyName(key, control: false, alt: false, inputEnabled: true));

    // Ctrl・Alt の組み合わせ（複数条件網羅）：どちらか一方でも押していればショートカットに回す
    [Theory]
    [InlineData(false, false, KnobKey.Increase)]
    [InlineData(true, false, KnobKey.None)]
    [InlineData(false, true, KnobKey.None)]
    [InlineData(true, true, KnobKey.None)]
    public void CtrlかAltを押しているときは扱わない(bool control, bool alt, KnobKey expected)
        => Assert.Equal(expected, KnobInput.FromKeyName("Up", control, alt, inputEnabled: true));

    // 「入力キーである」×「入力が使える」の組み合わせ（複数条件網羅）
    [Theory]
    [InlineData("Enter", true, KnobKey.BeginInput)]
    [InlineData("Enter", false, KnobKey.None)]
    [InlineData("F2", false, KnobKey.None)]
    [InlineData("Up", false, KnobKey.Increase)] // 入力が使えなくても矢印は使える
    public void 数値入力が使えないつまみではEnterを扱わない(string key, bool inputEnabled, KnobKey expected)
        => Assert.Equal(expected, KnobInput.FromKeyName(key, control: false, alt: false, inputEnabled));

    [Theory]
    [InlineData(KnobKey.Increase, false, 0.5, 0.6)] // SmallChange 0.1 × 範囲 1
    [InlineData(KnobKey.Increase, true, 0.5, 0.51)] // Shift は 10 分の 1
    [InlineData(KnobKey.Decrease, false, 0.5, 0.4)]
    [InlineData(KnobKey.Decrease, true, 0.5, 0.49)]
    [InlineData(KnobKey.PageIncrease, false, 0.5, 0.6)]
    [InlineData(KnobKey.PageDecrease, false, 0.5, 0.4)]
    [InlineData(KnobKey.Reset, false, 0.9, 0.25)]
    [InlineData(KnobKey.None, false, 0.7, 0.7)] // 扱わない操作は値を変えない
    [InlineData(KnobKey.BeginInput, false, 0.7, 0.7)]
    [InlineData(KnobKey.Increase, false, 0.95, 1.0)] // 上限で止まる
    [InlineData(KnobKey.Decrease, false, 0.05, 0.0)] // 下限で止まる
    public void キー操作後の値(KnobKey key, bool fine, double value, double expected)
        => Assert.Equal(expected, KnobInput.ValueForKey(key, fine, value, 0, 1, 0.1, 0.25), 9);

    [Fact]
    public void 範囲の大きさに合わせて動く()
    {
        // ディストーションの出力（-24〜6 dB、SmallChange 0.1）なら ↑ で 3 dB、PageUp も 3 dB
        Assert.Equal(-3, KnobInput.ValueForKey(KnobKey.Increase, false, -6, -24, 6, 0.1, 0), 9);
        Assert.Equal(-9, KnobInput.ValueForKey(KnobKey.PageDecrease, false, -6, -24, 6, 0.1, 0), 9);
        Assert.Equal(-5.7, KnobInput.ValueForKey(KnobKey.Increase, true, -6, -24, 6, 0.1, 0), 9);
    }

    [Fact]
    public void 最大が最小より小さいときは範囲に収めない()
        => Assert.Equal(4.9, KnobInput.ValueForKey(KnobKey.Increase, false, 5, 1, 0, 0.1, 0), 9); // 範囲が負なので刻みも負になるが、例外にならない

    [Theory]
    [InlineData(-6.0, "-6")]
    [InlineData(0.5, "0.5")]
    [InlineData(1.23456, "1.235")]
    [InlineData(20.0, "20")]
    public void 入力欄に出す文字(double value, string expected) => Assert.Equal(expected, KnobInput.Format(value));

    [Theory]
    [InlineData("-6", -6.0)]
    [InlineData("-6 dB", -6.0)] // 単位付き
    [InlineData("  3.5ms", 3.5)] // 前の空白・単位が詰まっている
    [InlineData("+2", 2.0)]
    [InlineData(".5", 0.5)] // 先頭の 0 を省いた
    [InlineData("5.", 5.0)] // 末尾の小数点
    [InlineData("－６．５", -6.5)] // 全角
    [InlineData("−6", -6.0)] // 数学のマイナス記号
    [InlineData("100", 40.0)] // 上限に収める
    [InlineData("-100", -24.0)] // 下限に収める
    public void 入力された文字から値を読む(string text, double expected)
    {
        Assert.True(KnobInput.TryParse(text, -24, 40, out double value));
        Assert.Equal(expected, value, 9);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("dB")]
    [InlineData("-")]
    [InlineData("abc 5")]
    public void 数字で始まらないときは読めない(string? text)
    {
        Assert.False(KnobInput.TryParse(text, 0, 1, out double value));
        Assert.Equal(0, value);
    }

    [Fact]
    public void 最大が最小より小さいときは入力も範囲に収めない()
    {
        Assert.True(KnobInput.TryParse("7", 1, 0, out double value));
        Assert.Equal(7, value);
    }
}
