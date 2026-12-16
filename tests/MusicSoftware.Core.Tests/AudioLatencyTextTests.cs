using MusicSoftware.Core.Settings;

namespace MusicSoftware.Core.Tests;

/// <summary>出力の方式の選択肢と、音の遅れの表示・お知らせの文面（Issue #118）。</summary>
public class AudioLatencyTextTests
{
    [Fact]
    public void 選択肢_標準と低遅延とASIOの3つ_表示名()
    {
        Assert.Equal(new[] { AudioOutputMode.Shared, AudioOutputMode.Exclusive, AudioOutputMode.Asio }, AudioOutputModeChoice.All.Select(c => c.Value));
        Assert.Equal("標準（共有モード）", AudioOutputModeChoice.All[0].ToString());
        Assert.Equal("低遅延（排他モード）", AudioOutputModeChoice.All[1].ToString());
        Assert.Equal("ASIO（オーディオインターフェース）", AudioOutputModeChoice.All[2].ToString());
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 2)]    // ASIO ドライバーがなければ ASIO を出さない
    public void 選択肢_ASIOドライバーの有無で変わる(bool hasAsio, int count)
    {
        IReadOnlyList<AudioOutputModeChoice> list = AudioOutputModeChoice.Available(hasAsio);
        Assert.Equal(count, list.Count);
        Assert.Equal(hasAsio, list.Any(c => c.Value == AudioOutputMode.Asio));
    }

    [Theory]
    [InlineData(AudioOutputMode.Shared, AudioOutputMode.Shared)]
    [InlineData(AudioOutputMode.Exclusive, AudioOutputMode.Exclusive)]
    [InlineData(AudioOutputMode.Asio, AudioOutputMode.Asio)]
    [InlineData((AudioOutputMode)99, AudioOutputMode.Shared)]    // 定義にない値は標準
    public void 選択肢_探す(AudioOutputMode value, AudioOutputMode expected)
    {
        Assert.Equal(expected, AudioOutputModeChoice.Find(value).Value);
    }

    /// <summary>判定「入力の遅れがある」×方式（3通り）の組み合わせ。</summary>
    [Theory]
    [InlineData(52.4, 10.6, AudioOutputMode.Shared, "出力 52ms ＋ 入力 11ms ＝ 合計 63ms（共有モード）")]
    [InlineData(3.0, 10.0, AudioOutputMode.Exclusive, "出力 3ms ＋ 入力 10ms ＝ 合計 13ms（排他モード）")]
    [InlineData(5.3, 4.0, AudioOutputMode.Asio, "出力 5ms ＋ 入力 4ms ＝ 合計 9ms（ASIO）")]
    [InlineData(50.0, null, AudioOutputMode.Shared, "出力 50ms（共有モード）。入力の遅れは録音中に表示されます")]
    [InlineData(2.5, null, AudioOutputMode.Exclusive, "出力 3ms（排他モード）。入力の遅れは録音中に表示されます")]
    [InlineData(6.0, null, AudioOutputMode.Asio, "出力 6ms（ASIO）。入力の遅れは録音中に表示されます")]
    public void 今の遅れの表示(double output, double? input, AudioOutputMode mode, string expected)
    {
        Assert.Equal(expected, AudioLatencyText.Describe(output, input, mode));
    }

    [Fact]
    public void 今の遅れの表示_負の値は0()
    {
        Assert.Equal("出力 0ms ＋ 入力 0ms ＝ 合計 0ms（共有モード）", AudioLatencyText.Describe(-1, -3, AudioOutputMode.Shared));
    }

    /// <summary>
    /// 判定「選んだ方式が標準 || 選んだ方式で開けた」の複数条件網羅と、知らせるときの文面の分岐（ASIO か排他か）。
    /// </summary>
    [Theory]
    [InlineData(AudioOutputMode.Shared, AudioOutputMode.Shared, null)]              // 真・―
    [InlineData(AudioOutputMode.Shared, AudioOutputMode.Exclusive, null)]           // 真・―（標準を選んでいれば知らせない）
    [InlineData(AudioOutputMode.Exclusive, AudioOutputMode.Exclusive, null)]        // 偽・真
    [InlineData(AudioOutputMode.Asio, AudioOutputMode.Asio, null)]                  // 偽・真
    [InlineData(AudioOutputMode.Exclusive, AudioOutputMode.Shared, "低遅延（排他モード）で")]   // 偽・偽（排他の文面）
    [InlineData(AudioOutputMode.Asio, AudioOutputMode.Shared, "ASIO で開けなかった")]          // 偽・偽（ASIO の文面）
    public void 選んだ方式で開けなかったお知らせ(AudioOutputMode requested, AudioOutputMode active, string? expected)
    {
        string? message = AudioLatencyText.FallbackMessage(requested, active);
        if (expected is null)
        {
            Assert.Null(message);
        }
        else
        {
            Assert.StartsWith(expected, message);
            Assert.Contains("標準（共有モード）で鳴らしています", message);
        }
    }
}
