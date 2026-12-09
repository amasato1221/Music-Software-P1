namespace MusicSoftware.App.Avalonia.Docking;

/// <summary>パネルの大きさ（ピクセル）を、ドッキング部品が使う割合（0～1）にする。</summary>
public static class DockProportions
{
    /// <summary>初期配置で想定するウィンドウの幅（WPF 版の初期の大きさと同じ）</summary>
    public const double ReferenceWidth = 1200;

    /// <summary>初期配置で想定するウィンドウの高さ</summary>
    public const double ReferenceHeight = 800;

    /// <summary>パネルの割合の下限</summary>
    public const double Min = 0.1;

    /// <summary>パネルの割合の上限（モード画面の場所を残す）</summary>
    public const double Max = 0.5;

    /// <summary>
    /// 大きさを割合にする（Min～Max に収める）。基準の大きさが 0 以下・NaN のときや、大きさが NaN のときは Min。
    /// </summary>
    public static double FromSize(double size, double reference)
    {
        if (double.IsNaN(size) || double.IsNaN(reference) || reference <= 0)
        {
            return Min;
        }

        return Math.Clamp(size / reference, Min, Max);
    }

    /// <summary>保存した割合を使えるか（0 より大きく 1 以下）。使えないときは均等（NaN）にする。</summary>
    public static double Sanitize(double proportion) =>
        proportion > 0 && proportion <= 1 ? proportion : double.NaN;
}
