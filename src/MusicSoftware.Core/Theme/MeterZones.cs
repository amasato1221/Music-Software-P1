namespace MusicSoftware.Core.Theme;

/// <summary>レベルメーターの色の区間。</summary>
public enum MeterZone
{
    /// <summary>低い（緑）</summary>
    Low,

    /// <summary>やや高い（黄）</summary>
    Mid,

    /// <summary>危ない（赤）</summary>
    High,
}

/// <summary>メーターの帯のうち、ひとつの色で塗る区間（0～1 の割合）。</summary>
/// <param name="Start">始まり</param>
/// <param name="End">終わり</param>
/// <param name="Zone">色</param>
public readonly record struct MeterSegment(double Start, double End, MeterZone Zone);

/// <summary>
/// レベルメーターの塗り分け（DAW 風に、位置で色を決める：0～0.7 緑、0.7～0.9 黄、0.9～1 赤）。
/// レベルまでの部分を区間に分けて返す。
/// </summary>
public static class MeterZones
{
    /// <summary>黄色になり始める位置</summary>
    public const double MidStart = 0.7;

    /// <summary>赤になり始める位置</summary>
    public const double HighStart = 0.9;

    /// <summary>
    /// レベル（0～1。範囲外は収める。NaN は 0）までを色の区間に分ける。0 のときは空。
    /// </summary>
    public static IReadOnlyList<MeterSegment> Split(double level)
    {
        double v = double.IsNaN(level) ? 0 : Math.Clamp(level, 0, 1);
        var list = new List<MeterSegment>(3);
        if (v <= 0)
        {
            return list;
        }

        list.Add(new MeterSegment(0, Math.Min(v, MidStart), MeterZone.Low));
        if (v > MidStart)
        {
            list.Add(new MeterSegment(MidStart, Math.Min(v, HighStart), MeterZone.Mid));
        }

        if (v > HighStart)
        {
            list.Add(new MeterSegment(HighStart, v, MeterZone.High));
        }

        return list;
    }

    /// <summary>区間の色。</summary>
    public static ThemeColor ColorOf(MeterZone zone) => zone switch
    {
        MeterZone.High => DawPalette.MeterHigh,
        MeterZone.Mid => DawPalette.MeterMid,
        _ => DawPalette.MeterLow,
    };
}
