using MusicSoftware.Recorder.Recording;

namespace MusicSoftware.Recorder.Tests;

/// <summary>InputLevelCheck（録音前の入力の大きさの判定）と LevelAccumulator.LastSeconds のテスト。docs/tests/録音_テスト仕様書.md 3.x。</summary>
public class InputLevelCheckTests
{
    [Fact]
    public void はじめは確認中()
        => Assert.Equal(InputLevelVerdict.Checking, new InputLevelCheck().Verdict);

    [Fact]
    public void 秒数が0以下なら加えない()
    {
        var c = new InputLevelCheck();
        Assert.False(c.Add(-10f, 0));
        Assert.False(c.Add(-10f, -1));
        Assert.Equal(InputLevelVerdict.Checking, c.Verdict);
    }

    [Fact]
    public void 三秒たまるまでは確認中_たまったら判定する()
    {
        var c = new InputLevelCheck();
        Assert.False(c.Add(-10f, 2.9));
        Assert.Equal(InputLevelVerdict.Checking, c.Verdict);
        Assert.True(c.Add(-10f, 0.1));   // ちょうど 3 秒（境界）
        Assert.Equal(InputLevelVerdict.Good, c.Verdict);
    }

    // ── 判定の境界：LoudDb(-3) 以上は大きすぎ、QuietDb(-24) 未満は小さすぎ ──

    [Theory]
    [InlineData(-3f, InputLevelVerdict.TooLoud)]
    [InlineData(0f, InputLevelVerdict.TooLoud)]
    [InlineData(-3.01f, InputLevelVerdict.Good)]
    [InlineData(-24f, InputLevelVerdict.Good)]
    [InlineData(-24.01f, InputLevelVerdict.TooQuiet)]
    [InlineData(float.NaN, InputLevelVerdict.TooQuiet)]
    public void 直近のいちばん大きいピークで判定する(float peak, InputLevelVerdict expected)
    {
        var c = new InputLevelCheck();
        c.Add(peak, 3.0);
        Assert.Equal(expected, c.Verdict);
    }

    [Fact]
    public void 古い分は窓から外れる_同じ判定なら変わったと知らせない()
    {
        var c = new InputLevelCheck();
        c.Add(0f, 1.0);          // 大きい音
        c.Add(-40f, 2.0);        // 計 3 秒 → 大きすぎ
        Assert.Equal(InputLevelVerdict.TooLoud, c.Verdict);
        Assert.True(c.Add(-40f, 1.0));    // 最初の 1 秒が外れる → 小さすぎ
        Assert.Equal(InputLevelVerdict.TooQuiet, c.Verdict);
        Assert.False(c.Add(-40f, 1.0));   // 小さすぎのまま
    }

    [Fact]
    public void 一つの長い区間は外さずに残す()
    {
        var c = new InputLevelCheck();
        c.Add(-10f, 5.0);   // 1 つだけなら外さない（Count > 1 の条件）
        Assert.Equal(InputLevelVerdict.Good, c.Verdict);
    }

    [Fact]
    public void Resetで確認中に戻る()
    {
        var c = new InputLevelCheck();
        c.Add(-10f, 3.0);
        c.Reset();
        Assert.Equal(InputLevelVerdict.Checking, c.Verdict);
        Assert.False(c.Add(-10f, 1.0));
    }

    [Theory]
    [InlineData(InputLevelVerdict.Checking, "確認中")]
    [InlineData(InputLevelVerdict.TooQuiet, "小さすぎます")]
    [InlineData(InputLevelVerdict.Good, "ちょうどよい")]
    [InlineData(InputLevelVerdict.TooLoud, "大きすぎます（マイクやオーディオインターフェースの音量を下げてください）")]
    public void 判定の文(InputLevelVerdict verdict, string expected)
        => Assert.Contains(expected, InputLevelCheck.TextOf(verdict));

    [Fact]
    public void LevelAccumulatorは知らせた分の秒数を返す()
    {
        var acc = new LevelAccumulator();
        Assert.Equal(0, acc.LastSeconds);
        Assert.True(acc.Add(new float[4800 * 2], 2, 48000, out _, out _));
        Assert.Equal(0.1, acc.LastSeconds, 6);
    }
}
