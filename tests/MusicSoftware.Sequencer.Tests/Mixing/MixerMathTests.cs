using MusicSoftware.Sequencer.Mixing;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>MixerMath のテスト。</summary>
public class MixerMathTests
{
    [Theory]
    [InlineData(1.0, 0.0)]
    [InlineData(0.5, -6.0206)]
    public void VolumeToDb_正の値(double volume, double db) => Assert.Equal(db, MixerMath.VolumeToDb(volume), 3);

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void VolumeToDb_0以下は負の無限大(double volume) => Assert.Equal(double.NegativeInfinity, MixerMath.VolumeToDb(volume));

    [Theory]
    [InlineData(double.NaN, 0.0)] // NaN（条件1が真）
    [InlineData(-60.0, 0.0)] // 下限ちょうど（条件2が真）
    [InlineData(-70.0, 0.0)]
    [InlineData(0.0, 1.0)] // 両方偽
    [InlineData(6.0, 1.0)] // 0dB より上は 1
    [InlineData(-6.0206, 0.5)]
    public void DbToVolume(double db, double expected) => Assert.Equal(expected, MixerMath.DbToVolume(db), 3);

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(-0.5, 0.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(2.0, 1.0)]
    [InlineData(0.9, 0.5011872)] // -6dB
    public void FaderToVolume(double position, double expected) => Assert.Equal(expected, MixerMath.FaderToVolume(position), 5);

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.0005, 0.0)] // -66dB は下限より下
    [InlineData(1.0, 1.0)]
    [InlineData(0.5011872, 0.9)]
    public void VolumeToFader(double volume, double expected) => Assert.Equal(expected, MixerMath.VolumeToFader(volume), 5);

    [Fact]
    public void フェーダーと音量は往復で戻る()
    {
        for (double p = 0.05; p <= 1.0; p += 0.05)
        {
            Assert.Equal(p, MixerMath.VolumeToFader(MixerMath.FaderToVolume(p)), 6);
        }
    }

    [Theory]
    [InlineData(0.5f, 1f, 1f)]
    [InlineData(0f, 1f, 0f)]
    [InlineData(1f, 0f, 1f)]
    [InlineData(0.25f, 1f, 0.5f)]
    [InlineData(-1f, 1f, 0f)]
    [InlineData(2f, 0f, 1f)]
    public void PanGains(float pan, float left, float right)
    {
        (float l, float r) = MixerMath.PanGains(pan);
        Assert.Equal(left, l, 5);
        Assert.Equal(right, r, 5);
    }

    [Theory]
    [InlineData(0.0, "-∞ dB")]
    [InlineData(0.0005, "-∞ dB")]
    [InlineData(1.0, "0.0 dB")]
    [InlineData(0.5, "-6.0 dB")]
    public void FormatDb(double volume, string text) => Assert.Equal(text, MixerMath.FormatDb(volume));

    [Theory]
    [InlineData(0.5, "C")]
    [InlineData(0.0, "L100")]
    [InlineData(0.35, "L30")]
    [InlineData(1.0, "R100")]
    [InlineData(0.75, "R50")]
    [InlineData(5.0, "R100")]
    public void FormatPan(double pan, string text) => Assert.Equal(text, MixerMath.FormatPan(pan));
}

/// <summary>MixerMath.TryParseDb（音量の数値入力、Issue #189）のテスト。docs/tests/シーケンサー_テスト仕様書.md 3.24。</summary>
public class MixerMathParseDbTests
{
    [Theory]
    [InlineData("-6", -6.0)]
    [InlineData(" -6.5 dB ", -6.5)]
    [InlineData("－６．５ｄＢ", -6.5)]     // 全角
    [InlineData("−12", -12.0)]             // 記号のマイナス（U+2212）
    [InlineData("0", 0.0)]
    [InlineData("3", 0.0)]                 // 0 dB より上は 0
    [InlineData("-59.9", -59.9)]
    public void 読める(string text, double expected)
    {
        Assert.True(MixerMath.TryParseDb(text, out double db));
        Assert.Equal(expected, db, 6);
    }

    [Theory]
    [InlineData("-60")]                    // 下限ちょうどは無音（境界）
    [InlineData("-100")]
    [InlineData("-∞")]
    [InlineData("∞")]
    [InlineData("-INF")]
    public void 無音は負の無限大(string text)
    {
        Assert.True(MixerMath.TryParseDb(text, out double db));
        Assert.Equal(double.NegativeInfinity, db);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1e999")]                  // 無限大になる数は読まない
    [InlineData("NaN")]
    public void 読めない(string? text)
    {
        Assert.False(MixerMath.TryParseDb(text, out double db));
        Assert.Equal(0, db);
    }
}
