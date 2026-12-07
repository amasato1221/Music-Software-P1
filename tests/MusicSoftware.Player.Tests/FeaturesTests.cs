using MusicSoftware.Player.Features;
using MusicSoftware.Player.Services;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>ABRepeat・SleepTimer・WaveformPeakBuilder のテスト。</summary>
public class FeaturesTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    // ── A-B リピート ──

    [Fact]
    public void AB_押すたびにA_B_解除()
    {
        var ab = new ABRepeat();
        Assert.True(ab.Press(S(10)));
        Assert.Equal(ABRepeatState.PointASet, ab.State);
        Assert.Equal(S(10), ab.PointA);
        Assert.True(ab.Press(S(20)));
        Assert.Equal(ABRepeatState.Active, ab.State);
        Assert.Equal(S(20), ab.PointB);
        Assert.True(ab.Press(S(30)));
        Assert.Equal(ABRepeatState.Off, ab.State);
        Assert.Equal(TimeSpan.Zero, ab.PointA);
    }

    [Theory]
    [InlineData(10)]   // 同じ位置
    [InlineData(5)]    // 前の位置
    public void AB_BがA以前_受け付けない(double b)
    {
        var ab = new ABRepeat();
        ab.Press(S(10));
        Assert.False(ab.Press(S(b)));
        Assert.Equal(ABRepeatState.PointASet, ab.State);
    }

    /// <summary>条件 A=State==Active、B=position&gt;=PointB の複数条件網羅。</summary>
    [Theory]
    [InlineData(true, 20, 10.0)]     // 真・真（B ちょうど）→ A へ
    [InlineData(true, 25, 10.0)]     // 真・真（B を超えた）→ A へ
    [InlineData(true, 19, null)]     // 真・偽 → 戻らない
    [InlineData(false, 25, null)]    // 偽・（評価されない）→ 戻らない
    public void AB_CheckJump_複数条件網羅(bool active, double position, double? expected)
    {
        var ab = new ABRepeat();
        ab.Press(S(10));
        if (active)
        {
            ab.Press(S(20));
        }

        Assert.Equal(expected is null ? null : S(expected.Value), ab.CheckJump(S(position)));
    }

    // ── スリープタイマー ──

    [Fact]
    public void スリープ_作成null_例外() => Assert.Throws<ArgumentNullException>(() => new SleepTimer(null!));

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(120)]
    public void スリープ_選択肢以外_例外(int minutes) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SleepTimer(new FakeTimeProvider()).Start(minutes));

    [Fact]
    public void スリープ_選択肢() => Assert.Equal([15, 30, 45, 60, 90], SleepTimer.Choices);

    [Fact]
    public void スリープ_動いていない_倍率1で残り0()
    {
        var timer = new SleepTimer(new FakeTimeProvider());
        Assert.False(timer.IsRunning);
        Assert.Equal(TimeSpan.Zero, timer.Remaining);
        Assert.Equal(new SleepTimerTick(1f, false), timer.Update());
    }

    [Fact]
    public void スリープ_時間前_フェード中_終了()
    {
        var time = new FakeTimeProvider();
        var timer = new SleepTimer(time);
        timer.Start(15);
        Assert.True(timer.IsRunning);
        Assert.Equal(TimeSpan.FromMinutes(15), timer.Remaining);

        time.Advance(TimeSpan.FromMinutes(15) - S(1));
        Assert.Equal(new SleepTimerTick(1f, false), timer.Update());
        Assert.Equal(S(1), timer.Remaining);

        time.Advance(S(1));            // ちょうど時間 → フェード開始（倍率1）
        Assert.Equal(new SleepTimerTick(1f, false), timer.Update());
        Assert.Equal(TimeSpan.Zero, timer.Remaining);

        time.Advance(S(2));            // 5秒中2秒 → 0.6
        SleepTimerTick fading = timer.Update();
        Assert.Equal(0.6f, fading.VolumeFactor, 4);
        Assert.False(fading.Expired);

        time.Advance(S(3));            // 5秒経過 → 停止
        Assert.Equal(new SleepTimerTick(0f, true), timer.Update());
        Assert.False(timer.IsRunning);
    }

    [Fact]
    public void スリープ_取り消し()
    {
        var timer = new SleepTimer(new FakeTimeProvider());
        timer.Start(30);
        timer.Cancel();
        Assert.False(timer.IsRunning);
        Assert.Equal(new SleepTimerTick(1f, false), timer.Update());
    }

    // ── 波形 ──

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    public void 波形_引数が不正_例外(long frames, int points) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new WaveformPeakBuilder(frames, points));

    [Fact]
    public void 波形_チャンネル数が不正_例外() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new WaveformPeakBuilder(4, 2).Add(new float[4], 0));

    [Fact]
    public void 波形_区間ごとの最大振幅_負の値と1超え()
    {
        var builder = new WaveformPeakBuilder(4, 2);
        // ステレオ 4 フレーム。区間0=フレーム0,1、区間1=フレーム2,3
        builder.Add([0.1f, -0.3f, 0.2f, 0.0f], 2);
        builder.Add([-0.5f, 0.4f, 2.0f, 0.0f, 0.9f], 2);   // 最後の半端な1サンプルは無視
        Assert.Equal([0.3f, 1.0f], builder.Build());
    }

    [Fact]
    public void 波形_長さより多く来ても最後の区間に入る()
    {
        var builder = new WaveformPeakBuilder(2, 2);
        builder.Add([0.1f, 0.2f, 0.7f], 1);
        Assert.Equal([0.1f, 0.7f], builder.Build());
    }
}
