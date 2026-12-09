using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// OwnerActivationRule（小さい窓を閉じるときに親の窓を前に出すか）のテスト。
/// 5つの条件の全32通り（複数条件網羅）。MCC 表は docs/tests/共通基盤_テスト仕様書.md の「小さい窓を閉じたときの親の窓」を参照。
/// </summary>
public class OwnerActivationRuleTests
{
    /// <summary>全組み合わせ（親あり・親表示中・親最小化・モーダル・取り消し）と期待値。</summary>
    public static TheoryData<bool, bool, bool, bool, bool, bool> AllCombinations()
    {
        var data = new TheoryData<bool, bool, bool, bool, bool, bool>();
        for (int bits = 0; bits < 32; bits++)
        {
            bool hasOwner = (bits & 16) != 0;
            bool visible = (bits & 8) != 0;
            bool minimized = (bits & 4) != 0;
            bool modal = (bits & 2) != 0;
            bool cancelled = (bits & 1) != 0;

            // 前に出すのは 親あり・表示中・最小化でない・モーダルでない・取り消しなし の1通りだけ
            bool expected = bits == 0b11000;
            data.Add(hasOwner, visible, minimized, modal, cancelled, expected);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void 全組み合わせ_条件がすべてそろったときだけ親を前に出す(
        bool hasOwner, bool visible, bool minimized, bool modal, bool cancelled, bool expected)
        => Assert.Equal(expected, OwnerActivationRule.ShouldActivateOwner(hasOwner, visible, minimized, modal, cancelled));

    [Fact]
    public void 親のある窓を普通に閉じる_親を前に出す()
        => Assert.True(OwnerActivationRule.ShouldActivateOwner(hasOwner: true, ownerVisible: true, ownerMinimized: false, modal: false, cancelled: false));

    [Fact]
    public void 親がない窓_何もしない()
        => Assert.False(OwnerActivationRule.ShouldActivateOwner(hasOwner: false, ownerVisible: true, ownerMinimized: false, modal: false, cancelled: false));

    [Fact]
    public void 親を最小化している_戻さない()
        => Assert.False(OwnerActivationRule.ShouldActivateOwner(hasOwner: true, ownerVisible: true, ownerMinimized: true, modal: false, cancelled: false));
}
