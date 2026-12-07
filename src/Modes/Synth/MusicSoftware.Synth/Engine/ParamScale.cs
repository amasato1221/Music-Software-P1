namespace MusicSoftware.Synth.Engine;

/// <summary>
/// つまみの位置（0～1）と値の変換。周波数や時間のように広い範囲の値は対数で割り当てる。
/// </summary>
public static class ParamScale
{
    /// <summary>つまみの位置（0～1）→ 値（min～max の対数目盛）。</summary>
    public static double FromKnob(double position, double min, double max)
    {
        double p = double.IsNaN(position) ? 0 : Math.Clamp(position, 0, 1);
        return min * Math.Pow(max / min, p);
    }

    /// <summary>値 → つまみの位置（0～1）。</summary>
    public static double ToKnob(double value, double min, double max)
    {
        if (double.IsNaN(value) || value <= min)
        {
            return 0;
        }

        return value >= max ? 1 : Math.Log(value / min) / Math.Log(max / min);
    }
}
