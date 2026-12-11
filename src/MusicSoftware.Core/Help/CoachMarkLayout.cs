namespace MusicSoftware.Core.Help;

/// <summary>画面上の四角（位置と大きさ。WPF・Avalonia の Rect に当たるもの）。</summary>
public readonly record struct TourRect(double X, double Y, double Width, double Height)
{
    /// <summary>右端</summary>
    public double Right => X + Width;

    /// <summary>下端</summary>
    public double Bottom => Y + Height;
}

/// <summary>コーチマークの吹き出しを置く場所を決める（画面に依存しない計算）。</summary>
public static class CoachMarkLayout
{
    /// <summary>囲みと吹き出しの間・画面の端との間</summary>
    public const double Gap = 12;

    /// <summary>
    /// 囲みを少し広げた四角（部品のふちにぴったり付かないように）。画面の外にははみ出さない。
    /// </summary>
    public static TourRect Inflate(TourRect target, TourRect area, double padding = 4)
    {
        double left = Math.Max(area.X, target.X - padding);
        double top = Math.Max(area.Y, target.Y - padding);
        double right = Math.Min(area.Right, target.Right + padding);
        double bottom = Math.Min(area.Bottom, target.Bottom + padding);
        return new TourRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    /// <summary>
    /// 吹き出しの左上の位置。囲みがなければ画面の中央。囲みがあれば、下に入るなら下、入らず上に入るなら上、
    /// どちらにも入らなければ画面の中央（縦）に置く。横は囲みの左端にそろえ、画面からはみ出さないように寄せる。
    /// </summary>
    /// <param name="area">画面（重ねる面）の四角</param>
    /// <param name="target">囲む四角（ないときは null）</param>
    /// <param name="bubbleWidth">吹き出しの幅</param>
    /// <param name="bubbleHeight">吹き出しの高さ</param>
    public static (double X, double Y) PlaceBubble(TourRect area, TourRect? target, double bubbleWidth, double bubbleHeight)
    {
        double centerX = area.X + ((area.Width - bubbleWidth) / 2);
        double centerY = area.Y + ((area.Height - bubbleHeight) / 2);
        if (target is not { } t)
        {
            return (Math.Max(area.X, centerX), Math.Max(area.Y, centerY));
        }

        double y;
        if (t.Bottom + Gap + bubbleHeight <= area.Bottom - Gap)
        {
            y = t.Bottom + Gap;
        }
        else if (t.Y - Gap - bubbleHeight >= area.Y + Gap)
        {
            y = t.Y - Gap - bubbleHeight;
        }
        else
        {
            y = Math.Max(area.Y, centerY);
        }

        double maxX = area.Right - Gap - bubbleWidth;
        double x = Math.Max(area.X + Gap, Math.Min(t.X, maxX));
        return (x, y);
    }
}
