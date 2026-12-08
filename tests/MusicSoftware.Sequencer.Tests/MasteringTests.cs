using MusicSoftware.Sequencer.Export;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>MasteringPlanner（マスタリング補助の調整内容）のテスト。</summary>
public class MasteringTests
{
    private static AudioAnalysis Analysis(double lufs = -20, double low = 1, double high = -10) => new(lufs, -6, low, high);

    [Fact]
    public void nullは例外()
    {
        var options = new MasteringOptions(MasteringCharacter.Balanced, 1, -14);
        Assert.Throws<ArgumentNullException>(() => MasteringPlanner.Plan(null!, options));
        Assert.Throws<ArgumentNullException>(() => MasteringPlanner.Plan(Analysis(), null!));
    }

    [Fact]
    public void 無音なら何もしない()
    {
        MasteringPlan plan = MasteringPlanner.Plan(new AudioAnalysis(double.NegativeInfinity, double.NegativeInfinity, 0, 0), new MasteringOptions(MasteringCharacter.Punch, 1, -9));
        Assert.Equal(0, plan.LowShelfDb);
        Assert.Equal(0, plan.HighShelfDb);
        Assert.Equal(1, plan.CompRatio);
        Assert.True(double.IsNegativeInfinity(plan.GoalLufs));
        Assert.Equal(-1, plan.CeilingDb);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.5)]
    public void かかり具合0以下なら何も変えない(double amount)
    {
        MasteringPlan plan = MasteringPlanner.Plan(Analysis(-20, -5, -20), new MasteringOptions(MasteringCharacter.Warm, amount, -14));
        Assert.Equal(0, plan.LowShelfDb);
        Assert.Equal(0, plan.HighShelfDb);
        Assert.Equal(1, plan.CompRatio);
        Assert.Equal(-20, plan.GoalLufs);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void かかり具合1以上なら目標どおり(double amount)
    {
        // バランス：目標 低域 +1、高域 -10。測定 低域 0、高域 -12 → +1、+2
        MasteringPlan plan = MasteringPlanner.Plan(Analysis(-20, 0, -12), new MasteringOptions(MasteringCharacter.Balanced, amount, -14));
        Assert.Equal(1, plan.LowShelfDb);
        Assert.Equal(2, plan.HighShelfDb);
        Assert.Equal(2, plan.CompRatio);
        Assert.Equal(-14, plan.CompThresholdDb);
        Assert.Equal(-14, plan.GoalLufs);
    }

    [Fact]
    public void かかり具合は比例する_EQは上限4dB()
    {
        // 測定 低域 -10、高域 +10 → 差は +11 / -20 だが ±4 に収め、半分にする
        MasteringPlan plan = MasteringPlanner.Plan(Analysis(-24, -10, 10), new MasteringOptions(MasteringCharacter.Balanced, 0.5, -14));
        Assert.Equal(2, plan.LowShelfDb);
        Assert.Equal(-2, plan.HighShelfDb);
        Assert.Equal(1.5, plan.CompRatio);
        Assert.Equal(-19, plan.GoalLufs);
    }

    [Theory]
    [InlineData(MasteringCharacter.Balanced, 1, -10, 2, 6)]
    [InlineData(MasteringCharacter.Clear, -1, -7, 1.5, 8)]
    [InlineData(MasteringCharacter.Warm, 3, -13, 2, 6)]
    [InlineData(MasteringCharacter.Punch, 3, -9, 3, 4)]
    public void キャラクターごとの目標(MasteringCharacter character, double low, double high, double ratio, double offset)
    {
        CharacterProfile p = MasteringPlanner.ProfileOf(character);
        Assert.Equal(new CharacterProfile(low, high, ratio, offset), p);
        MasteringPlan plan = MasteringPlanner.Plan(Analysis(-20, low, high), new MasteringOptions(character, 1, -11));
        Assert.Equal(0, plan.LowShelfDb);
        Assert.Equal(0, plan.HighShelfDb);
        Assert.Equal(ratio, plan.CompRatio);
        Assert.Equal(-20 + offset, plan.CompThresholdDb);
        Assert.Equal(-11, plan.GoalLufs);
    }

    [Fact]
    public void EQ_差を上限で収める()
    {
        Assert.Equal(4, MasteringPlanner.EqGain(10, 0));
        Assert.Equal(-4, MasteringPlanner.EqGain(-10, 0));
        Assert.Equal(1.5, MasteringPlanner.EqGain(1, -0.5));
    }

    [Fact]
    public void 目標の一覧()
    {
        Assert.Equal(new[] { -14.0, -11.0, -9.0 }, MasteringPlanner.Targets);
    }

    // 複数条件網羅：目標が -∞ か × 測定が -∞ か
    [Theory]
    [InlineData(double.NegativeInfinity, double.NegativeInfinity, 0)]
    [InlineData(double.NegativeInfinity, -20.0, 0)]
    [InlineData(-14.0, double.NegativeInfinity, 0)]
    [InlineData(-14.0, -20.0, 6)]
    [InlineData(-14.0, -60.0, 24)]
    [InlineData(-40.0, -10.0, -20)]
    public void 音量の増減_無音なら0_範囲に収める(double goal, double measured, double expected)
    {
        Assert.Equal(expected, MasteringPlanner.MakeupGainDb(goal, measured), 6);
    }
}
