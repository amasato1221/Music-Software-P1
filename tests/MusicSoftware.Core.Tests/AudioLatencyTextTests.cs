using MusicSoftware.Core.Settings;

namespace MusicSoftware.Core.Tests;

/// <summary>出力の方式の選択肢と、音の遅れの表示・お知らせの文面（Issue #118）。</summary>
public class AudioLatencyTextTests
{
    [Fact]
    public void 選択肢_標準と低遅延の2つ_表示名()
    {
        Assert.Equal(new[] { AudioOutputMode.Shared, AudioOutputMode.Exclusive }, AudioOutputModeChoice.All.Select(c => c.Value));
        Assert.Equal("標準（共有モード）", AudioOutputModeChoice.All[0].ToString());
        Assert.Equal("低遅延（排他モード）", AudioOutputModeChoice.All[1].ToString());
    }

    [Theory]
    [InlineData(AudioOutputMode.Shared, AudioOutputMode.Shared)]
    [InlineData(AudioOutputMode.Exclusive, AudioOutputMode.Exclusive)]
    [InlineData((AudioOutputMode)99, AudioOutputMode.Shared)]    // 定義にない値は標準
    public void 選択肢_探す(AudioOutputMode value, AudioOutputMode expected)
    {
        Assert.Equal(expected, AudioOutputModeChoice.Find(value).Value);
    }

    /// <summary>判定「入力の遅れがある」×「排他モード」の組み合わせ（4通り）。</summary>
    [Theory]
    [InlineData(52.4, 10.6, false, "出力 52ms ＋ 入力 11ms ＝ 合計 63ms（共有モード）")]
    [InlineData(3.0, 10.0, true, "出力 3ms ＋ 入力 10ms ＝ 合計 13ms（排他モード）")]
    [InlineData(50.0, null, false, "出力 50ms（共有モード）。入力の遅れは録音中に表示されます")]
    [InlineData(2.5, null, true, "出力 3ms（排他モード）。入力の遅れは録音中に表示されます")]
    public void 今の遅れの表示(double output, double? input, bool exclusive, string expected)
    {
        Assert.Equal(expected, AudioLatencyText.Describe(output, input, exclusive));
    }

    [Fact]
    public void 今の遅れの表示_負の値は0()
    {
        Assert.Equal("出力 0ms ＋ 入力 0ms ＝ 合計 0ms（共有モード）", AudioLatencyText.Describe(-1, -3, false));
    }

    /// <summary>判定「排他モードを選んだ && 排他モードで開けていない」の複数条件網羅（4通り）。</summary>
    [Theory]
    [InlineData(AudioOutputMode.Exclusive, false, true)]    // 真・真 → 知らせる
    [InlineData(AudioOutputMode.Exclusive, true, false)]    // 真・偽
    [InlineData(AudioOutputMode.Shared, false, false)]      // 偽・真
    [InlineData(AudioOutputMode.Shared, true, false)]       // 偽・偽
    public void 排他モードで開けなかったお知らせ(AudioOutputMode requested, bool active, bool expected)
    {
        string? message = AudioLatencyText.FallbackMessage(requested, active);
        Assert.Equal(expected, message is not null);
        if (expected)
        {
            Assert.Contains("標準（共有モード）で鳴らしています", message);
        }
    }
}
