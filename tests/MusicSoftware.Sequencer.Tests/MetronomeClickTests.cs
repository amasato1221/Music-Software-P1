using MusicSoftware.Sequencer.Engine;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>メトロノームのクリック音のテスト。</summary>
public class MetronomeClickTests
{
    [Fact]
    public void 鳴らす前は無音()
    {
        var c = new MetronomeClick(48000);
        var buf = new float[20];
        c.MixInto(buf);
        Assert.All(buf, v => Assert.Equal(0, v));
        Assert.False(c.IsSounding);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 鳴らすと決まった長さで減衰して止まる(bool accent)
    {
        var c = new MetronomeClick(48000) { Volume = 1 };
        c.Trigger(accent);
        Assert.True(c.IsSounding);
        int length = (int)(MetronomeClick.LengthSeconds * 48000);
        var buf = new float[(length + 10) * 2];
        c.MixInto(buf);
        Assert.False(c.IsSounding);
        Assert.Contains(buf, v => v != 0);
        Assert.Equal(buf[2], buf[3]);
        Assert.Equal(0, buf[^1]);
    }

    [Fact]
    public void 小節の頭は強く鳴る()
    {
        float Peak(bool accent)
        {
            var c = new MetronomeClick(48000) { Volume = 1 };
            c.Trigger(accent);
            var buf = new float[400];
            c.MixInto(buf);
            return buf.Max(Math.Abs);
        }

        Assert.True(Peak(true) > Peak(false));
    }

    [Fact]
    public void 止める()
    {
        var c = new MetronomeClick(48000);
        c.Trigger(true);
        c.Reset();
        Assert.False(c.IsSounding);
    }
}
