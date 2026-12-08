using MusicSoftware.Sequencer.Mixing;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>MixerParameterIds と AutomatableParameter のテスト。</summary>
public class MixerParameterIdsTests
{
    [Fact]
    public void IDを作る()
    {
        Assert.Equal("track.volume", MixerParameterIds.TrackVolume);
        Assert.Equal("track.pan", MixerParameterIds.TrackPan);
        Assert.Equal("send.2.level", MixerParameterIds.SendLevel(2));
        Assert.Equal("insert.0.low.gain", MixerParameterIds.Insert(0, "low.gain"));
    }

    // 条件：部品が3つ／先頭が send／末尾が level／番号が読める
    [Theory]
    [InlineData("send.1.level", true, 1)]
    [InlineData("send.1", false, -1)] // 部品が2つ
    [InlineData("sendx.1.level", false, -1)] // 先頭が違う
    [InlineData("send.1.gain", false, -1)] // 末尾が違う
    [InlineData("send.a.level", false, -1)] // 番号でない
    [InlineData("send.-1.level", false, -1)] // 符号は許さない
    public void TryParseSend(string id, bool ok, int bus)
    {
        Assert.Equal(ok, MixerParameterIds.TryParseSend(id, out int b));
        if (ok)
        {
            Assert.Equal(bus, b);
        }
    }

    // 条件：部品が3つ／先頭が insert／キーが空でない／番号が読める
    [Theory]
    [InlineData("insert.3.mix", true, 3, "mix")]
    [InlineData("insert.0.low.gain", true, 0, "low.gain")]
    [InlineData("insert.3", false, -1, "")] // 部品が足りない
    [InlineData("insertx.3.mix", false, -1, "")] // 先頭が違う
    [InlineData("insert.3.", false, -1, "")] // キーが空
    [InlineData("insert.x.mix", false, -1, "")] // 番号でない
    public void TryParseInsert(string id, bool ok, int slot, string key)
    {
        Assert.Equal(ok, MixerParameterIds.TryParseInsert(id, out int s, out string k));
        Assert.Equal(key, k);
        if (ok)
        {
            Assert.Equal(slot, s);
        }
    }

    [Fact]
    public void 正規化の変換()
    {
        var p = new AutomatableParameter("x", "x", -10, 10, 0);
        Assert.Equal(0.5, p.ToNormalized(0));
        Assert.Equal(0, p.ToNormalized(-20));
        Assert.Equal(1, p.ToNormalized(20));
        Assert.Equal(10, p.FromNormalized(1));
        Assert.Equal(-10, p.FromNormalized(-1));
        Assert.Equal(-10, p.FromNormalized(-0.5));
        Assert.Equal(10, p.FromNormalized(1.5));
        Assert.Equal(5, p.FromNormalized(0.75));
    }

    [Fact]
    public void 範囲が空なら正規化値は0()
    {
        var p = new AutomatableParameter("x", "x", 1, 1, 1);
        Assert.Equal(0, p.ToNormalized(1));
    }
}
