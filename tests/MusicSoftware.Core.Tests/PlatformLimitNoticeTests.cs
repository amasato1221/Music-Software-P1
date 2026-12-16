using MusicSoftware.Core.Platform;

namespace MusicSoftware.Core.Tests;

/// <summary>Mac 版で使えない機能の説明文（Issue #124）のテスト。</summary>
public class PlatformLimitNoticeTests
{
    /// <summary>判定「使えるか」の真・偽（判定条件網羅・条件網羅。条件は1つなので複数条件網羅も同じ2通り）</summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "理由")]
    public void 使えないときだけ理由を返す(bool isAvailable, string? expected)
    {
        Assert.Equal(expected, PlatformLimitNotice.ReasonIfUnavailable(isAvailable, "理由"));
    }

    [Fact]
    public void 理由がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => PlatformLimitNotice.ReasonIfUnavailable(false, null!));
    }

    [Fact]
    public void 説明文は理由と代わりの方法を含む()
    {
        Assert.Contains("Mac 版", PlatformLimitNotice.Vst3);
        Assert.Contains("内蔵", PlatformLimitNotice.Vst3);
        Assert.Contains("VST3", PlatformLimitNotice.Vst3MenuHeader);
        Assert.Contains("Mac 版", PlatformLimitNotice.ShortNote);
        Assert.Contains("WAV", PlatformLimitNotice.Mp3Export);
        Assert.Contains("AIFF", PlatformLimitNotice.Mp3Export);
        Assert.Contains("WAV", PlatformLimitNotice.Mp3Convert);
    }
}
