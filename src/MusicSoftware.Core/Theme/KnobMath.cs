namespace MusicSoftware.Core.Theme;

/// <summary>つまみ（ノブ）の描画の計算。WPF に依存しない。</summary>
public static class KnobMath
{
    /// <summary>
    /// 値の割合（0～1）。最大が最小以下、または値・範囲に NaN があるときは 0。範囲外の値は 0～1 に収める。
    /// </summary>
    public static double Ratio(double value, double minimum, double maximum)
    {
        if (double.IsNaN(value) || double.IsNaN(minimum) || double.IsNaN(maximum) || maximum <= minimum)
        {
            return 0;
        }

        return Math.Clamp((value - minimum) / (maximum - minimum), 0, 1);
    }

    /// <summary>
    /// 円周上の点（角度は真上を 0 度として時計回り）。
    /// </summary>
    /// <returns>(X, Y)。Y は下向きが正（画面の座標）。</returns>
    public static (double X, double Y) PointOnCircle(double centerX, double centerY, double radius, double angleDegrees)
    {
        double rad = angleDegrees * Math.PI / 180;
        return (centerX + (Math.Sin(rad) * radius), centerY - (Math.Cos(rad) * radius));
    }

    /// <summary>弧が 180 度より大きいか（WPF の ArcSegment の IsLargeArc に使う）。</summary>
    public static bool IsLargeArc(double sweepDegrees) => Math.Abs(sweepDegrees) > 180;
}
