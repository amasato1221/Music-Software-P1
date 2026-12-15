using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Tests;

/// <summary>PeakHoldMeter（ピーク保持と音割れの印）のテスト。docs/tests/共通基盤_テスト仕様書.md 3.28。</summary>
public class PeakHoldMeterTests
{
    [Fact]
    public void 初期値は下限で印は消えている()
    {
        var m = new PeakHoldMeter();
        Assert.Equal(LevelMeter.FloorDb, m.PeakDb);
        Assert.Equal(0f, m.PeakRatio);
        Assert.False(m.IsClipped);
    }

    [Fact]
    public void 大きい値が来たらピークを上げる()
    {
        var m = new PeakHoldMeter();
        Assert.False(m.Update(-12f, 0.1));
        Assert.Equal(-12f, m.PeakDb);
        Assert.Equal(LevelMeter.ToRatio(-12f), m.PeakRatio);
    }

    [Fact]
    public void 保持の2秒のあいだは下がらない()
    {
        var m = new PeakHoldMeter();
        m.Update(-6f, 0.1);
        m.Update(-30f, 1.0);
        m.Update(-30f, 1.0);   // ちょうど 2 秒（境界）
        Assert.Equal(-6f, m.PeakDb);
    }

    [Fact]
    public void 保持が終わったら1秒に20dB下がる_はみ出した分だけ下げる()
    {
        var m = new PeakHoldMeter();
        m.Update(-6f, 0.1);
        m.Update(-50f, 2.5);   // 保持 2 秒＋0.5 秒 → 10 dB 下がる
        Assert.Equal(-16f, m.PeakDb, 3);
        m.Update(-50f, 0.5);   // 保持はもう 0 → 10 dB
        Assert.Equal(-26f, m.PeakDb, 3);
    }

    [Fact]
    public void 下がっても今の値より下にはならない()
    {
        var m = new PeakHoldMeter();
        m.Update(-6f, 0.1);
        m.Update(-10f, 5.0);   // -6 - 3秒×20 = -66 だが今の値 -10 で止まる
        Assert.Equal(-10f, m.PeakDb);
    }

    [Fact]
    public void 下がっても下限より下にはならない()
    {
        var m = new PeakHoldMeter();
        m.Update(-6f, 0.1);
        m.Update(-100f, 10.0);
        Assert.Equal(LevelMeter.FloorDb, m.PeakDb);
    }

    [Fact]
    public void NaNは下限_負の秒数は0として扱う()
    {
        var m = new PeakHoldMeter();
        m.Update(-6f, 0.1);
        Assert.False(m.Update(float.NaN, -1.0));
        Assert.Equal(-6f, m.PeakDb);
    }

    // ── 音割れの印：ClipDb 以上（境界）・点いたままは false・消すまで残る ──

    [Fact]
    public void ClipDbちょうどで印が点き_点いたままなら次はfalse()
    {
        var m = new PeakHoldMeter();
        Assert.True(m.Update(PeakHoldMeter.ClipDb, 0.1));
        Assert.True(m.IsClipped);
        Assert.False(m.Update(3f, 0.1));
        Assert.True(m.IsClipped);
    }

    [Fact]
    public void ClipDbより少し小さいと印は点かない()
    {
        var m = new PeakHoldMeter();
        Assert.False(m.Update(-0.02f, 0.1));
        Assert.False(m.IsClipped);
    }

    [Fact]
    public void 印は小さい音が続いても消えず_ClearClipで消え_また点く()
    {
        var m = new PeakHoldMeter();
        m.Update(0f, 0.1);
        m.Update(-60f, 10.0);
        Assert.True(m.IsClipped);
        m.ClearClip();
        Assert.False(m.IsClipped);
        Assert.True(m.Update(0f, 0.1));
    }

    [Fact]
    public void ResetPeakはピークだけ戻し印は残す()
    {
        var m = new PeakHoldMeter();
        m.Update(0f, 0.1);
        m.ResetPeak();
        Assert.Equal(LevelMeter.FloorDb, m.PeakDb);
        Assert.True(m.IsClipped);
        m.Update(-40f, 0.1);   // 保持の残りも消えているので、すぐ上がる
        Assert.Equal(-40f, m.PeakDb);
    }
}
