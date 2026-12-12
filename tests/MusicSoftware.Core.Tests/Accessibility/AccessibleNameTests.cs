using MusicSoftware.Core.Accessibility;

namespace MusicSoftware.Core.Tests.Accessibility;

/// <summary>
/// 読み上げ用の名前の決まり（Issue #126）のテスト。
/// 判定条件 string.IsNullOrWhiteSpace(name) の真・偽と、真になる3通り（null・空・空白だけ）を確かめる。
/// </summary>
public class AccessibleNameTests
{
    [Theory]
    [InlineData(null)] // 指定なし
    [InlineData("")] // 空
    [InlineData("  ")] // 空白だけ
    public void 名前の指定がなければ既定の名前(string? name) =>
        Assert.Equal(AccessibleName.Knob, AccessibleName.OrDefault(name, AccessibleName.Knob));

    [Fact]
    public void 名前の指定があればそれを使う() =>
        Assert.Equal("音量", AccessibleName.OrDefault("音量", AccessibleName.Knob));

    [Fact]
    public void 既定の名前() =>
        Assert.Equal(("つまみ", "ピアノロール"), (AccessibleName.Knob, AccessibleName.PianoRoll));
}
