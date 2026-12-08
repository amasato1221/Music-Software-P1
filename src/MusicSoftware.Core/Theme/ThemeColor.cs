using System.Globalization;

namespace MusicSoftware.Core.Theme;

/// <summary>
/// 画面の色（ARGB 各 0～255）。WPF に依存しないので、色の計算を単体テストできる。
/// WPF の Color への変換は MusicSoftware.Shared.Wpf.Theme.ThemeBrushes で行う。
/// </summary>
/// <param name="A">不透明度（0＝透明、255＝不透明）</param>
/// <param name="R">赤</param>
/// <param name="G">緑</param>
/// <param name="B">青</param>
public readonly record struct ThemeColor(byte A, byte R, byte G, byte B)
{
    /// <summary>白（不透明）</summary>
    public static ThemeColor White { get; } = new(255, 255, 255, 255);

    /// <summary>黒（不透明）</summary>
    public static ThemeColor Black { get; } = new(255, 0, 0, 0);

    /// <summary>不透明の色を作る。</summary>
    public static ThemeColor Rgb(byte r, byte g, byte b) => new(255, r, g, b);

    /// <summary>
    /// "#RRGGBB" または "#AARRGGBB" から作る（先頭の # は省略可、大文字小文字は問わない）。
    /// </summary>
    /// <exception cref="ArgumentNullException">hex が null。</exception>
    /// <exception cref="FormatException">桁数が 6・8 以外、または 16 進数でない文字がある。</exception>
    public static ThemeColor FromHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        string s = hex.StartsWith('#') ? hex[1..] : hex;
        if ((s.Length != 6 && s.Length != 8) || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
        {
            throw new FormatException($"色の書き方が正しくありません: {hex}");
        }

        if (s.Length == 6)
        {
            v |= 0xFF000000;
        }

        return new ThemeColor((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    /// <summary>"#AARRGGBB" の形の文字列にする。</summary>
    public string ToHex() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";

    /// <summary>不透明度だけを変えた色を返す。</summary>
    public ThemeColor WithAlpha(byte alpha) => this with { A = alpha };

    /// <summary>
    /// other へ t の割合だけ近づけた色を返す（t は 0～1 に収める。NaN は 0 とみなす）。不透明度も同じ割合で混ぜる。
    /// </summary>
    public ThemeColor Mix(ThemeColor other, double t)
    {
        double k = double.IsNaN(t) ? 0 : Math.Clamp(t, 0, 1);
        return new ThemeColor(Lerp(A, other.A, k), Lerp(R, other.R, k), Lerp(G, other.G, k), Lerp(B, other.B, k));
    }

    /// <summary>白へ t の割合だけ近づける（不透明度は変えない）。</summary>
    public ThemeColor Lighten(double t) => Mix(White.WithAlpha(A), t);

    /// <summary>黒へ t の割合だけ近づける（不透明度は変えない）。</summary>
    public ThemeColor Darken(double t) => Mix(Black.WithAlpha(A), t);

    /// <summary>相対輝度（WCAG 2 の定義。0＝黒～1＝白。不透明度は考えない）。</summary>
    public double Luminance => (0.2126 * Channel(R)) + (0.7152 * Channel(G)) + (0.0722 * Channel(B));

    /// <summary>2 色のコントラスト比（1～21。WCAG 2 の定義）。</summary>
    public static double ContrastRatio(ThemeColor a, ThemeColor b)
    {
        double la = a.Luminance;
        double lb = b.Luminance;
        double hi = Math.Max(la, lb);
        double lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }

    /// <summary>
    /// この色を背景にしたとき読みやすい文字色（明るい文字か暗い文字のうち、コントラストが高い方。同じなら明るい文字）。
    /// </summary>
    /// <param name="light">明るい文字色</param>
    /// <param name="dark">暗い文字色</param>
    public ThemeColor ReadableText(ThemeColor light, ThemeColor dark)
        => ContrastRatio(this, light) >= ContrastRatio(this, dark) ? light : dark;

    private static byte Lerp(byte from, byte to, double t) => (byte)Math.Round(from + ((to - from) * t), MidpointRounding.AwayFromZero);

    private static double Channel(byte c)
    {
        double s = c / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
