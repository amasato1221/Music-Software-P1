using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>TransportClock（ティック⇔秒⇔サンプル、位置の表示）のテスト。</summary>
public class TransportClockTests
{
    [Fact]
    public void 作成_サンプリング周波数が0以下_例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TransportClock(0));
    }

    [Fact]
    public void 換算_テンポ120で4分音符は0点5秒()
    {
        var c = new TransportClock(48000) { Tempo = 120 };
        Assert.Equal(0.5, c.TicksToSeconds(480), 9);
        Assert.Equal(480, c.SecondsToTicks(0.5), 9);
        Assert.Equal(24000, c.TicksToSamples(480));
        Assert.Equal(480, c.SamplesToTicks(24000), 9);
        Assert.Equal(0.02, c.TicksPerSample, 9);
        Assert.Equal(480, c.Ppq);
        Assert.Equal(48000, c.SampleRate);
    }

    [Fact]
    public void テンポ_範囲外は丸める()
    {
        var c = new TransportClock { Tempo = 5 };
        Assert.Equal(20, c.Tempo);
        c.Tempo = 999;
        Assert.Equal(300, c.Tempo);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5, 5)]
    [InlineData(40, 32)]
    public void 拍子の分子_範囲に丸める(int input, int expected)
    {
        var c = new TransportClock { Numerator = input };
        Assert.Equal(expected, c.Numerator);
    }

    [Theory]
    [InlineData(8, 8)]
    [InlineData(3, 4)]
    public void 拍子の分母_不正なら4(int input, int expected)
    {
        var c = new TransportClock { Denominator = input };
        Assert.Equal(expected, c.Denominator);
    }

    [Fact]
    public void プロジェクトの取り込み()
    {
        var c = new TransportClock();
        c.Apply(new SequencerProject { Tempo = 90, Numerator = 6, Denominator = 8 });
        Assert.Equal(90, c.Tempo);
        Assert.Equal(240, c.TicksPerBeat);
        Assert.Equal(1440, c.TicksPerBar);
    }

    [Theory]
    [InlineData(0, "1:1:000")]
    [InlineData(479, "1:1:479")]
    [InlineData(480, "1:2:000")]
    [InlineData(1920 + 960 + 5, "2:3:005")]
    [InlineData(-1920, "0:1:000")]
    [InlineData(-480, "0:4:000")]
    public void 位置の表示_4分の4(long tick, string expected)
    {
        Assert.Equal(expected, new TransportClock().FormatPosition(tick));
    }

    [Theory]
    [InlineData(7, 2, 3)]
    [InlineData(-7, 2, -4)]
    [InlineData(-8, 2, -4)]
    [InlineData(7, -2, -4)]
    [InlineData(-7, -2, 3)]
    [InlineData(0, 5, 0)]
    public void 切り捨ての割り算(long a, long b, long expected)
    {
        Assert.Equal(expected, TransportClock.FloorDiv(a, b));
    }
}
