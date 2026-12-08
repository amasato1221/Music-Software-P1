using MusicSoftware.Core.Theme;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// 画面の配色（DAW 風のダークテーマ）の計算のテスト。
/// 複合条件の組み合わせは docs/tests/共通基盤_テスト仕様書.md の「DAW 風の配色」の MCC 表を参照。
/// </summary>
public class ThemeColorTests
{
    // ---- FromHex ----
    [Fact]
    public void FromHex_nullは例外()
        => Assert.Throws<ArgumentNullException>(() => ThemeColor.FromHex(null!));

    [Fact]
    public void FromHex_6桁_不透明になる()
        => Assert.Equal(new ThemeColor(255, 0x12, 0x34, 0x56), ThemeColor.FromHex("#123456"));

    [Fact]
    public void FromHex_8桁_不透明度も読む()
        => Assert.Equal(new ThemeColor(0x80, 0xAB, 0xCD, 0xEF), ThemeColor.FromHex("#80abcdef"));

    [Fact]
    public void FromHex_シャープなしでも読める()
        => Assert.Equal(ThemeColor.Rgb(1, 2, 3), ThemeColor.FromHex("010203"));

    [Theory]
    [InlineData("")]          // 桁数 0
    [InlineData("#12345")]    // 5 桁
    [InlineData("#1234567")]  // 7 桁
    [InlineData("#123456789")] // 9 桁
    public void FromHex_桁数が違うと例外(string hex)
        => Assert.Throws<FormatException>(() => ThemeColor.FromHex(hex));

    [Theory]
    [InlineData("#12345G")]   // 6 桁だが 16 進数でない
    [InlineData("#GG123456")] // 8 桁だが 16 進数でない
    public void FromHex_16進数でないと例外(string hex)
        => Assert.Throws<FormatException>(() => ThemeColor.FromHex(hex));

    [Fact]
    public void ToHex_8桁の大文字()
        => Assert.Equal("#0AFF10A0", new ThemeColor(0x0A, 0xFF, 0x10, 0xA0).ToHex());

    [Fact]
    public void ToHexとFromHexで元に戻る()
    {
        var c = new ThemeColor(0x33, 0x44, 0x55, 0x66);
        Assert.Equal(c, ThemeColor.FromHex(c.ToHex()));
    }

    [Fact]
    public void 白と黒()
    {
        Assert.Equal("#FFFFFFFF", ThemeColor.White.ToHex());
        Assert.Equal("#FF000000", ThemeColor.Black.ToHex());
    }

    [Fact]
    public void WithAlpha_不透明度だけ変わる()
        => Assert.Equal(new ThemeColor(0x40, 1, 2, 3), ThemeColor.Rgb(1, 2, 3).WithAlpha(0x40));

    // ---- Mix ----
    [Fact]
    public void Mix_0は元の色()
        => Assert.Equal(ThemeColor.Rgb(10, 20, 30), ThemeColor.Rgb(10, 20, 30).Mix(ThemeColor.White, 0));

    [Fact]
    public void Mix_1は相手の色()
        => Assert.Equal(ThemeColor.White, ThemeColor.Rgb(10, 20, 30).Mix(ThemeColor.White, 1));

    [Fact]
    public void Mix_半分_四捨五入()
        => Assert.Equal(new ThemeColor(128, 128, 1, 101), new ThemeColor(255, 255, 0, 100).Mix(new ThemeColor(0, 0, 1, 101), 0.5));

    [Fact]
    public void Mix_0未満は0とみなす()
        => Assert.Equal(ThemeColor.Black, ThemeColor.Black.Mix(ThemeColor.White, -1));

    [Fact]
    public void Mix_1より大きいと1とみなす()
        => Assert.Equal(ThemeColor.White, ThemeColor.Black.Mix(ThemeColor.White, 2));

    [Fact]
    public void Mix_NaNは0とみなす()
        => Assert.Equal(ThemeColor.Black, ThemeColor.Black.Mix(ThemeColor.White, double.NaN));

    [Fact]
    public void Lighten_白に近づき不透明度は変わらない()
    {
        ThemeColor c = new ThemeColor(0x80, 0, 0, 0).Lighten(0.5);
        Assert.Equal(new ThemeColor(0x80, 128, 128, 128), c);
    }

    [Fact]
    public void Darken_黒に近づき不透明度は変わらない()
    {
        ThemeColor c = new ThemeColor(0x80, 200, 100, 50).Darken(0.5);
        Assert.Equal(new ThemeColor(0x80, 100, 50, 25), c);
    }

    // ---- 輝度・コントラスト ----
    [Fact]
    public void Luminance_黒は0_白は1()
    {
        Assert.Equal(0, ThemeColor.Black.Luminance, 6);
        Assert.Equal(1, ThemeColor.White.Luminance, 6);
    }

    [Fact]
    public void Luminance_暗い値は直線の式を使う()
    {
        // 10/255 = 0.03922 ≤ 0.03928 なので直線（境目の内側）、11/255 = 0.04314 > 0.03928 なので曲線
        double dark = ThemeColor.Rgb(10, 10, 10).Luminance;
        Assert.Equal(10 / 255.0 / 12.92, dark, 9);
        double light = ThemeColor.Rgb(11, 11, 11).Luminance;
        Assert.Equal(Math.Pow(((11 / 255.0) + 0.055) / 1.055, 2.4), light, 9);
    }

    [Fact]
    public void ContrastRatio_白と黒は21_順番によらない()
    {
        Assert.Equal(21, ThemeColor.ContrastRatio(ThemeColor.White, ThemeColor.Black), 6);
        Assert.Equal(21, ThemeColor.ContrastRatio(ThemeColor.Black, ThemeColor.White), 6);
    }

    [Fact]
    public void ContrastRatio_同じ色は1()
        => Assert.Equal(1, ThemeColor.ContrastRatio(ThemeColor.Rgb(80, 90, 100), ThemeColor.Rgb(80, 90, 100)), 6);

    [Fact]
    public void ReadableText_暗い地は明るい文字()
        => Assert.Equal(ThemeColor.White, ThemeColor.Rgb(20, 20, 20).ReadableText(ThemeColor.White, ThemeColor.Black));

    [Fact]
    public void ReadableText_明るい地は暗い文字()
        => Assert.Equal(ThemeColor.Black, ThemeColor.Rgb(240, 240, 240).ReadableText(ThemeColor.White, ThemeColor.Black));

    [Fact]
    public void ReadableText_同じコントラストなら明るい文字()
    {
        // 明るい文字と暗い文字が同じ色なら比は等しい
        ThemeColor same = ThemeColor.Rgb(128, 128, 128);
        ThemeColor light = new(255, 128, 128, 128);
        Assert.Equal(light, ThemeColor.Rgb(0, 0, 0).ReadableText(light, same));
    }
}

/// <summary>配色の値が読みやすさの目安を満たすことのテスト。</summary>
public class DawPaletteTests
{
    [Fact]
    public void 文字は地に対して十分なコントラスト()
    {
        // WCAG の目安：本文 4.5 以上
        Assert.True(ThemeColor.ContrastRatio(DawPalette.Text, DawPalette.Background) >= 7);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.Text, DawPalette.Surface) >= 7);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.Text, DawPalette.Control) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.TextDim, DawPalette.Surface) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.Error, DawPalette.Surface) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.Warning, DawPalette.Surface) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.LcdText, DawPalette.LcdBackground) >= 7);
    }

    [Fact]
    public void アクセントやボタンの色の上の暗い文字は読める()
    {
        Assert.True(ThemeColor.ContrastRatio(DawPalette.TextOnLight, DawPalette.Accent) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.TextOnLight, DawPalette.Mute) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.TextOnLight, DawPalette.Solo) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.TextOnLight, DawPalette.Bus) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(DawPalette.TextOnLight, DawPalette.Master) >= 4.5);
    }

    [Fact]
    public void 押せない文字は普通の文字より暗い()
        => Assert.True(DawPalette.TextDisabled.Luminance < DawPalette.TextDim.Luminance
                       && DawPalette.TextDim.Luminance < DawPalette.Text.Luminance);

    [Fact]
    public void 面は奥ほど暗い()
    {
        Assert.True(DawPalette.Input.Luminance < DawPalette.Background.Luminance);
        Assert.True(DawPalette.Background.Luminance < DawPalette.Surface.Luminance);
        Assert.True(DawPalette.Surface.Luminance < DawPalette.SurfaceRaised.Luminance);
        Assert.True(DawPalette.SurfaceRaised.Luminance < DawPalette.Control.Luminance);
        Assert.True(DawPalette.Control.Luminance < DawPalette.ControlHover.Luminance);
        Assert.True(DawPalette.ControlPressed.Luminance < DawPalette.Control.Luminance);
        Assert.True(DawPalette.BandBottom.Luminance < DawPalette.BandTop.Luminance);
        Assert.True(DawPalette.Border.Luminance < DawPalette.BorderLight.Luminance);
    }

    [Fact]
    public void 再生位置とメーターの色は不透明()
    {
        foreach (ThemeColor c in new[] { DawPalette.Playhead, DawPalette.MeterLow, DawPalette.MeterMid, DawPalette.MeterHigh, DawPalette.Record, DawPalette.Success, DawPalette.Accent2 })
        {
            Assert.Equal(255, c.A);
        }
    }
}

/// <summary>トラックの色のテスト。</summary>
public class TrackColorsTests
{
    [Fact]
    public void 色は12色ですべて違う()
    {
        Assert.Equal(12, TrackColors.Count);
        Assert.Equal(TrackColors.Count, TrackColors.All.Distinct().Count());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 5)]
    [InlineData(11, 11)]
    [InlineData(12, 0)]   // 色の数で一周
    [InlineData(25, 1)]
    [InlineData(-1, 11)]  // 負の数は後ろから
    [InlineData(-12, 0)]  // 負で割り切れる
    [InlineData(-13, 11)]
    public void ForIndex_余りで選ぶ(int index, int expected)
        => Assert.Equal(TrackColors.All[expected], TrackColors.ForIndex(index));

    [Fact]
    public void ForNumber_1からの番号()
    {
        Assert.Equal(TrackColors.All[0], TrackColors.ForNumber(1));
        Assert.Equal(TrackColors.All[11], TrackColors.ForNumber(12));
        Assert.Equal(TrackColors.All[0], TrackColors.ForNumber(13));
    }

    [Fact]
    public void Strip_とBodyは元より暗く_Bodyの方が暗い()
    {
        foreach (ThemeColor c in TrackColors.All)
        {
            Assert.True(TrackColors.Strip(c).Luminance < c.Luminance);
            Assert.True(TrackColors.Body(c).Luminance < TrackColors.Strip(c).Luminance);
        }
    }

    [Fact]
    public void TextOn_名前の帯の文字は読める()
    {
        foreach (ThemeColor c in TrackColors.All)
        {
            ThemeColor strip = TrackColors.Strip(c);
            ThemeColor text = TrackColors.TextOn(strip);
            Assert.True(text == DawPalette.Text || text == DawPalette.TextOnLight);
            Assert.True(ThemeColor.ContrastRatio(text, strip) >= 3);
        }
    }

    [Fact]
    public void トラック色の上の暗い文字は読める()
    {
        foreach (ThemeColor c in TrackColors.All)
        {
            Assert.True(ThemeColor.ContrastRatio(DawPalette.TextOnLight, c) >= 4.5, c.ToHex());
        }
    }

    [Fact]
    public void Note_最大の強さは元の色()
        => Assert.Equal(TrackColors.All[2], TrackColors.Note(TrackColors.All[2], 127));

    [Fact]
    public void Note_弱いほど暗い()
    {
        ThemeColor c = TrackColors.All[0];
        Assert.True(TrackColors.Note(c, 0).Luminance < TrackColors.Note(c, 64).Luminance);
        Assert.True(TrackColors.Note(c, 64).Luminance < TrackColors.Note(c, 127).Luminance);
    }

    [Fact]
    public void Note_範囲外は収める()
    {
        ThemeColor c = TrackColors.All[4];
        Assert.Equal(TrackColors.Note(c, 0), TrackColors.Note(c, -5));
        Assert.Equal(TrackColors.Note(c, 127), TrackColors.Note(c, 200));
    }
}

/// <summary>レベルメーターの塗り分けのテスト。</summary>
public class MeterZonesTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    public void Split_0以下とNaNは空(double level)
        => Assert.Empty(MeterZones.Split(level));

    [Fact]
    public void Split_緑の範囲だけ()
        => Assert.Equal(new[] { new MeterSegment(0, 0.5, MeterZone.Low) }, MeterZones.Split(0.5));

    [Fact]
    public void Split_境目ちょうどは緑だけ()
        => Assert.Equal(new[] { new MeterSegment(0, 0.7, MeterZone.Low) }, MeterZones.Split(0.7));

    [Fact]
    public void Split_黄まで()
        => Assert.Equal(
            new[] { new MeterSegment(0, 0.7, MeterZone.Low), new MeterSegment(0.7, 0.8, MeterZone.Mid) },
            MeterZones.Split(0.8));

    [Fact]
    public void Split_赤の境目ちょうどは黄まで()
        => Assert.Equal(
            new[] { new MeterSegment(0, 0.7, MeterZone.Low), new MeterSegment(0.7, 0.9, MeterZone.Mid) },
            MeterZones.Split(0.9));

    [Fact]
    public void Split_赤まで()
        => Assert.Equal(
            new[] { new MeterSegment(0, 0.7, MeterZone.Low), new MeterSegment(0.7, 0.9, MeterZone.Mid), new MeterSegment(0.9, 0.95, MeterZone.High) },
            MeterZones.Split(0.95));

    [Fact]
    public void Split_1より大きいと1に収める()
        => Assert.Equal(1, MeterZones.Split(3).Last().End);

    [Fact]
    public void ColorOf_区間ごとの色()
    {
        Assert.Equal(DawPalette.MeterLow, MeterZones.ColorOf(MeterZone.Low));
        Assert.Equal(DawPalette.MeterMid, MeterZones.ColorOf(MeterZone.Mid));
        Assert.Equal(DawPalette.MeterHigh, MeterZones.ColorOf(MeterZone.High));
    }
}

/// <summary>つまみの描画の計算のテスト。</summary>
public class KnobMathTests
{
    [Theory]
    [InlineData(5, 0, 10, 0.5)]   // 普通
    [InlineData(-1, 0, 10, 0)]    // 下にはみ出す
    [InlineData(11, 0, 10, 1)]    // 上にはみ出す
    [InlineData(5, 10, 10, 0)]    // 最大＝最小
    [InlineData(5, 10, 0, 0)]     // 最大＜最小
    public void Ratio_割合(double value, double min, double max, double expected)
        => Assert.Equal(expected, KnobMath.Ratio(value, min, max), 9);

    [Theory]
    [InlineData(double.NaN, 0, 1)]
    [InlineData(0.5, double.NaN, 1)]
    [InlineData(0.5, 0, double.NaN)]
    public void Ratio_NaNは0(double value, double min, double max)
        => Assert.Equal(0, KnobMath.Ratio(value, min, max));

    [Theory]
    [InlineData(0, 10, 0)]     // 真上
    [InlineData(90, 20, 10)]   // 右
    [InlineData(180, 10, 20)]  // 真下
    [InlineData(-90, 0, 10)]   // 左
    public void PointOnCircle_真上が0度で時計回り(double angle, double x, double y)
    {
        (double px, double py) = KnobMath.PointOnCircle(10, 10, 10, angle);
        Assert.Equal(x, px, 9);
        Assert.Equal(y, py, 9);
    }

    [Theory]
    [InlineData(270, true)]
    [InlineData(180.5, true)]
    [InlineData(180, false)]
    [InlineData(90, false)]
    [InlineData(-270, true)]
    public void IsLargeArc_180度より大きいか(double sweep, bool expected)
        => Assert.Equal(expected, KnobMath.IsLargeArc(sweep));
}
