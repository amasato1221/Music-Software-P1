using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MusicSoftware.Core.Theme;

/// <summary>つまみのキー操作の種類。</summary>
public enum KnobKey
{
    /// <summary>つまみでは扱わないキー</summary>
    None,

    /// <summary>少し上げる（↑・→）</summary>
    Increase,

    /// <summary>少し下げる（↓・←）</summary>
    Decrease,

    /// <summary>大きく上げる（PageUp）</summary>
    PageIncrease,

    /// <summary>大きく下げる（PageDown）</summary>
    PageDecrease,

    /// <summary>初期値に戻す（Home）</summary>
    Reset,

    /// <summary>数値の入力欄を出す（Enter・F2）</summary>
    BeginInput,
}

/// <summary>
/// つまみのキーボード操作と数値入力の計算（Issue #127）。WPF・Avalonia に依存しない。
/// </summary>
public static partial class KnobInput
{
    /// <summary>Shift を押しているときの細かさ（通常の 10 分の 1）</summary>
    public const double FineScale = 0.1;

    /// <summary>PageUp・PageDown で動く量（範囲に対する割合）</summary>
    public const double PageRatio = 0.1;

    /// <summary>
    /// キーの名前（WPF・Avalonia の Key の名前）から、つまみの操作を求める。
    /// Ctrl・Alt を押しているときはショートカットに回すため扱わない。数値入力が使えないつまみでは Enter・F2 を扱わない。
    /// </summary>
    public static KnobKey FromKeyName(string keyName, bool control, bool alt, bool inputEnabled)
    {
        if (control || alt)
        {
            return KnobKey.None;
        }

        return keyName switch
        {
            "Up" or "Right" => KnobKey.Increase,
            "Down" or "Left" => KnobKey.Decrease,
            "PageUp" or "Prior" => KnobKey.PageIncrease,
            "PageDown" or "Next" => KnobKey.PageDecrease,
            "Home" => KnobKey.Reset,
            "Enter" or "Return" or "F2" when inputEnabled => KnobKey.BeginInput,
            _ => KnobKey.None,
        };
    }

    /// <summary>
    /// キー操作後の値。少し動かす量は SmallChange（範囲に対する割合、ホイールと同じ）で、Shift なら 10 分の 1。
    /// 大きく動かす量は範囲の 10%。Reset は既定値。結果は範囲に収める（最大が最小より小さいときは収めない）。
    /// </summary>
    public static double ValueForKey(KnobKey key, bool fine, double value, double minimum, double maximum, double smallChange, double defaultValue)
    {
        double range = maximum - minimum;
        double step = smallChange * range * (fine ? FineScale : 1);
        double next = key switch
        {
            KnobKey.Increase => value + step,
            KnobKey.Decrease => value - step,
            KnobKey.PageIncrease => value + (range * PageRatio),
            KnobKey.PageDecrease => value - (range * PageRatio),
            KnobKey.Reset => defaultValue,
            _ => value,
        };
        return Clamp(next, minimum, maximum);
    }

    /// <summary>入力欄に最初に出す文字（小数は 3 桁まで、末尾の 0 は省く）。</summary>
    public static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// 入力された文字から値を読む。全角の数字・記号も受け付け、「-6 dB」のように単位が付いていても先頭の数字を読む。
    /// 読めたら範囲に収めて true。空・数字で始まらないときは false。
    /// </summary>
    public static bool TryParse(string? text, double minimum, double maximum, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        // 全角（－６．５）を半角に、数学のマイナス記号（−）をハイフンにそろえる
        string normalized = text.Normalize(NormalizationForm.FormKC).Replace('−', '-').Trim();
        Match match = LeadingNumber().Match(normalized);
        if (!match.Success)
        {
            return false;
        }

        value = Clamp(double.Parse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture), minimum, maximum);
        return true;
    }

    // 範囲に収める。最大が最小より小さい（設定の途中など）ときは Math.Clamp が例外になるので収めない。
    private static double Clamp(double value, double minimum, double maximum)
        => maximum < minimum ? value : Math.Clamp(value, minimum, maximum);

    [GeneratedRegex(@"^[+-]?(\d+(\.\d*)?|\.\d+)")]
    private static partial Regex LeadingNumber();
}
