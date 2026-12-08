using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>MixerGroups（グループの連動）のテスト。</summary>
public class MixerGroupsTests
{
    private static List<SequencerTrack> Tracks(params int[] groups) =>
        groups.Select(g => new SequencerTrack { Group = g, Volume = 0.5f }).ToList();

    [Fact]
    public void Members_引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => MixerGroups.Members(null!, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MixerGroups.Members(Tracks(0), -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MixerGroups.Members(Tracks(0), 1));
    }

    [Fact]
    public void Members_グループなしは自分だけ()
    {
        Assert.Equal(new[] { 1 }, MixerGroups.Members(Tracks(0, 0, 0), 1));
    }

    [Fact]
    public void Members_同じ番号のトラック()
    {
        Assert.Equal(new[] { 0, 2 }, MixerGroups.Members(Tracks(1, 2, 1), 2));
    }

    [Fact]
    public void SetVolume_グループなしは自分だけ変わる()
    {
        var t = Tracks(0, 0);
        Assert.Equal(new[] { 0 }, MixerGroups.SetVolume(t, 0, 0.25f));
        Assert.Equal(0.25f, t[0].Volume);
        Assert.Equal(0.5f, t[1].Volume);
    }

    [Fact]
    public void SetVolume_同じ比率で動き上限で止まる()
    {
        var t = Tracks(1, 1, 1, 2);
        t[1].Volume = 0.2f;
        t[2].Volume = 0.8f;

        // 0.5 → 1.0 （2倍）：0.2 → 0.4、0.8 → 1.6 は 1 に収める。グループ2 は変わらない
        IReadOnlyList<int> changed = MixerGroups.SetVolume(t, 0, 1f);
        Assert.Equal(new[] { 0, 1, 2 }, changed);
        Assert.Equal(1f, t[0].Volume);
        Assert.Equal(0.4f, t[1].Volume, 5);
        Assert.Equal(1f, t[2].Volume);
        Assert.Equal(0.5f, t[3].Volume);
    }

    [Fact]
    public void SetVolume_元が0なら全員同じ値()
    {
        var t = Tracks(3, 3);
        t[0].Volume = 0f;
        t[1].Volume = 0.9f;
        MixerGroups.SetVolume(t, 0, 0.3f);
        Assert.Equal(0.3f, t[0].Volume);
        Assert.Equal(0.3f, t[1].Volume);
    }

    [Fact]
    public void SetVolume_範囲外は収め_変わらなければ空()
    {
        var t = Tracks(0);
        Assert.Equal(new[] { 0 }, MixerGroups.SetVolume(t, 0, 5f));
        Assert.Equal(1f, t[0].Volume);
        Assert.Empty(MixerGroups.SetVolume(t, 0, 1f));
    }

    // 複数条件網羅：i == index（真/偽）× oldValue <= 0（真/偽）
    [Theory]
    [InlineData(0, 0.5f, 0.2f)] // 自分・元>0 → 新しい値
    [InlineData(0, 0f, 0.2f)] // 自分・元=0 → 新しい値
    [InlineData(1, 0.5f, 0.16f)] // 他・元>0 → 比率（0.4 × 0.2/0.5）
    [InlineData(1, 0f, 0.2f)] // 他・元=0 → 新しい値
    public void SetVolume_複数条件(int check, float oldValue, float expected)
    {
        var t = Tracks(1, 1);
        t[0].Volume = oldValue;
        t[1].Volume = 0.4f;
        MixerGroups.SetVolume(t, 0, 0.2f);
        Assert.Equal(expected, t[check].Volume, 5);
    }

    [Fact]
    public void SetMute_グループで揃う()
    {
        var t = Tracks(1, 1, 0);
        t[1].Mute = true;
        Assert.Equal(new[] { 0 }, MixerGroups.SetMute(t, 0, true));
        Assert.True(t[0].Mute);
        Assert.False(t[2].Mute);
        Assert.Equal(new[] { 0, 1 }, MixerGroups.SetMute(t, 1, false));
        Assert.Equal(new[] { 2 }, MixerGroups.SetMute(t, 2, true));
    }

    [Fact]
    public void SetSolo_グループで揃う()
    {
        var t = Tracks(2, 0, 2);
        Assert.Equal(new[] { 0, 2 }, MixerGroups.SetSolo(t, 2, true));
        Assert.True(t[0].Solo);
        Assert.False(t[1].Solo);
        Assert.Empty(MixerGroups.SetSolo(t, 0, true));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(8, 8)]
    [InlineData(9, 8)]
    public void ClampGroup(int group, int expected) => Assert.Equal(expected, MixerGroups.ClampGroup(group));
}
