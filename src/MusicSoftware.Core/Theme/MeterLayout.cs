namespace MusicSoftware.Core.Theme;

/// <summary>メーターの中の四角（左上の位置と大きさ。WPF・Avalonia の Rect に直して描く）。</summary>
/// <param name="X">左</param>
/// <param name="Y">上</param>
/// <param name="Width">幅</param>
/// <param name="Height">高さ</param>
public readonly record struct MeterBox(double X, double Y, double Width, double Height);

/// <summary>
/// レベルメーターの部品の配置（WPF 版・Mac 版の LevelMeterView で共用。docs/02_詳細設計書.md 7.8）。
/// 帯の伸びる先の端（横向きは右端、縦向きは上端）に音割れの印（ランプ）を置き、残りを帯にする。
/// ピークの保持は、帯の上に細い線で描く。
/// </summary>
public static class MeterLayout
{
    /// <summary>音割れの印の長さ（帯の向きの長さ）</summary>
    public const double LampLength = 6;

    /// <summary>印と帯のすき間</summary>
    public const double LampGap = 1;

    /// <summary>ピークの線の太さ</summary>
    public const double PeakLineThickness = 2;

    /// <summary>
    /// 印を置けるか。帯の向きの長さが印とすき間の 2 倍以下なら置かない（細すぎて帯が見えなくなるため）。
    /// </summary>
    public static bool HasLamp(double width, double height, bool horizontal)
    {
        double length = horizontal ? width : height;
        return length > (LampLength + LampGap) * 2;
    }

    /// <summary>帯を描く範囲（印を置けるときは、印とすき間の分を除く）。</summary>
    public static MeterBox BarArea(double width, double height, bool horizontal)
    {
        double w = Math.Max(0, width);
        double h = Math.Max(0, height);
        if (!HasLamp(w, h, horizontal))
        {
            return new MeterBox(0, 0, w, h);
        }

        double cut = LampLength + LampGap;
        return horizontal ? new MeterBox(0, 0, w - cut, h) : new MeterBox(0, cut, w, h - cut);
    }

    /// <summary>音割れの印の範囲（置けないときは null）。</summary>
    public static MeterBox? LampArea(double width, double height, bool horizontal)
    {
        double w = Math.Max(0, width);
        double h = Math.Max(0, height);
        if (!HasLamp(w, h, horizontal))
        {
            return null;
        }

        return horizontal ? new MeterBox(w - LampLength, 0, LampLength, h) : new MeterBox(0, 0, w, LampLength);
    }

    /// <summary>色の区間 1 つ分を、帯の範囲の中で塗る四角にする（横向きは左から、縦向きは下から伸びる）。</summary>
    public static MeterBox Segment(MeterBox bar, MeterSegment segment, bool horizontal) =>
        horizontal
            ? new MeterBox(bar.X + bar.Width * segment.Start, bar.Y, bar.Width * (segment.End - segment.Start), bar.Height)
            : new MeterBox(bar.X, bar.Y + bar.Height * (1 - segment.End), bar.Width, bar.Height * (segment.End - segment.Start));

    /// <summary>
    /// ピークの線の四角。ピーク（0～1）が 0 以下・NaN なら null（線を出さない）。1 を超える値は 1 に収める。
    /// 線は帯の中に収まるように、端では内側へ寄せる。
    /// </summary>
    public static MeterBox? PeakLine(MeterBox bar, double peak, bool horizontal)
    {
        if (double.IsNaN(peak) || peak <= 0)
        {
            return null;
        }

        double p = Math.Min(peak, 1);
        double length = horizontal ? bar.Width : bar.Height;
        double thickness = Math.Min(PeakLineThickness, length);
        double offset = Math.Clamp(length * p - thickness, 0, length - thickness);
        return horizontal
            ? new MeterBox(bar.X + offset, bar.Y, thickness, bar.Height)
            : new MeterBox(bar.X, bar.Y + bar.Height - offset - thickness, bar.Width, thickness);
    }

    /// <summary>ピークの線の色の区間（線のある位置の色。0～1 の外は収める）。</summary>
    public static MeterZone ZoneAt(double level)
    {
        double v = double.IsNaN(level) ? 0 : Math.Clamp(level, 0, 1);
        if (v > MeterZones.HighStart)
        {
            return MeterZone.High;
        }

        return v > MeterZones.MidStart ? MeterZone.Mid : MeterZone.Low;
    }
}
