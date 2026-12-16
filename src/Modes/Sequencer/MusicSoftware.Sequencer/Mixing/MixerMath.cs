namespace MusicSoftware.Sequencer.Mixing;

/// <summary>ミキサーの計算（音量の dB 変換、パンの左右の掛け率、表示用の文字）。</summary>
public static class MixerMath
{
    /// <summary>フェーダーの一番下の dB（これより下は無音）</summary>
    public const double MinDb = -60;

    /// <summary>音量（0～1）を dB にする。0 以下は負の無限大。</summary>
    public static double VolumeToDb(double volume) => volume <= 0 ? double.NegativeInfinity : 20 * Math.Log10(volume);

    /// <summary>dB を音量（0～1）にする。<see cref="MinDb"/> 以下は 0、0dB より上は 1。</summary>
    public static double DbToVolume(double db)
    {
        if (double.IsNaN(db) || db <= MinDb)
        {
            return 0;
        }

        return Math.Min(1, Math.Pow(10, db / 20));
    }

    /// <summary>
    /// フェーダーの位置（0～1）を音量にする。位置は dB に比例させ、0 は無音、1 は 0dB。
    /// </summary>
    public static double FaderToVolume(double position) => position <= 0 ? 0 : DbToVolume(MinDb * (1 - Math.Min(1, position)));

    /// <summary>音量をフェーダーの位置（0～1）にする。<see cref="FaderToVolume"/> の逆。</summary>
    public static double VolumeToFader(double volume)
    {
        double db = VolumeToDb(volume);
        if (db <= MinDb)
        {
            return 0;
        }

        return Math.Min(1, 1 - (db / MinDb));
    }

    /// <summary>パン（0=左、0.5=中央、1=右）から左右の掛け率を求める（中央で左右とも 1 のバランス型）。</summary>
    public static (float Left, float Right) PanGains(float pan)
    {
        float p = Math.Clamp(pan, 0f, 1f);
        return (Math.Min(1f, 2f * (1f - p)), Math.Min(1f, 2f * p));
    }

    /// <summary>音量を「-6.0 dB」の形にする。無音は「-∞ dB」。</summary>
    public static string FormatDb(double volume)
    {
        double db = VolumeToDb(volume);
        return db <= MinDb ? "-∞ dB" : $"{db:0.0} dB";
    }

    /// <summary>
    /// 入力した音量の数値（dB）を読む。「-6」「-6.5」「-6 dB」「－６．５ｄＢ」「−6」（全角・記号のマイナス）、
    /// 「-∞」「-inf」（無音）を読める。0 dB より大きい値は 0、<see cref="MinDb"/> 以下は無音（負の無限大）にする。読めなければ false。
    /// </summary>
    public static bool TryParseDb(string? text, out double db)
    {
        db = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string s = text.Normalize(System.Text.NormalizationForm.FormKC).Trim()
            .Replace('−', '-').Replace("dB", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (s is "-∞" or "∞" || s.Equals("-inf", StringComparison.OrdinalIgnoreCase))
        {
            db = double.NegativeInfinity;
            return true;
        }

        if (!double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value)
            || !double.IsFinite(value))
        {
            return false;
        }

        db = value <= MinDb ? double.NegativeInfinity : Math.Min(0, value);
        return true;
    }

    /// <summary>パンを「L30」「C」「R100」の形にする。</summary>
    public static string FormatPan(double pan)
    {
        int value = (int)Math.Round((Math.Clamp(pan, 0, 1) - 0.5) * 200);
        if (value == 0)
        {
            return "C";
        }

        return value < 0 ? $"L{-value}" : $"R{value}";
    }
}
