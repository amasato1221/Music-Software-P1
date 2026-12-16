using System.Globalization;
using MusicSoftware.Core.Platform;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>使えない理由のツールチップのコンバーター（Issue #124）のテスト。</summary>
public class UnavailableTipTests
{
    /// <summary>値が「true か」の判定：true（使える）・false（使えない）・bool 以外（null・文字列は使えない扱い）</summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "理由")]
    [InlineData(null, "理由")]
    [InlineData("true", "理由")]
    public void 使えないときだけ理由を返す(object? value, string? expected)
    {
        object? tip = UnavailableTip.For("理由").Convert(value, typeof(object), null, CultureInfo.InvariantCulture);
        Assert.Equal(expected, tip);
    }

    [Fact]
    public void 用意したコンバーターは各機能の理由を返す()
    {
        Assert.Equal(PlatformLimitNotice.Vst3, UnavailableTip.Vst3.Convert(false, typeof(object), null, CultureInfo.InvariantCulture));
        Assert.Equal(PlatformLimitNotice.Mp3Convert, UnavailableTip.Mp3Convert.Convert(false, typeof(object), null, CultureInfo.InvariantCulture));
        Assert.Null(UnavailableTip.Vst3.Convert(true, typeof(object), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void 理由がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => UnavailableTip.For(null!));
    }
}
