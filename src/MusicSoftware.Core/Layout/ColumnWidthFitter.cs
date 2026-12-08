namespace MusicSoftware.Core.Layout;

/// <summary>
/// 一覧（表）の列幅を、横幅に収まるように決める。
/// 重みが 0 以下の列は幅を変えず、重みが正の列で残りの幅を重みの比で分け合う。
/// </summary>
public static class ColumnWidthFitter
{
    /// <summary>重みつきの列に割り当てる最小の幅（ピクセル）の既定値。</summary>
    public const double DefaultMinWidth = 40;

    /// <summary>列幅を計算する。</summary>
    /// <param name="widths">今の列幅。重みが正の列の値は使わない。</param>
    /// <param name="weights">列の重み。0 以下は固定幅の列。</param>
    /// <param name="availableWidth">使える横幅。0 以下・NaN・∞ のときは今の幅をそのまま返す。</param>
    /// <param name="minWidth">重みつきの列の最小幅。</param>
    /// <returns>新しい列幅（列の数は入力と同じ）。</returns>
    /// <exception cref="ArgumentNullException">widths または weights が null。</exception>
    /// <exception cref="ArgumentException">widths と weights の数が違う。</exception>
    public static double[] Fit(IReadOnlyList<double> widths, IReadOnlyList<double> weights, double availableWidth, double minWidth = DefaultMinWidth)
    {
        ArgumentNullException.ThrowIfNull(widths);
        ArgumentNullException.ThrowIfNull(weights);
        if (widths.Count != weights.Count)
        {
            throw new ArgumentException("列幅と重みの数が違います。", nameof(weights));
        }

        double[] result = widths.ToArray();
        if (double.IsNaN(availableWidth) || double.IsInfinity(availableWidth) || availableWidth <= 0)
        {
            return result;
        }

        double fixedSum = 0;
        double weightSum = 0;
        for (int i = 0; i < weights.Count; i++)
        {
            if (weights[i] > 0)
            {
                weightSum += weights[i];
            }
            else
            {
                fixedSum += widths[i];
            }
        }

        if (weightSum <= 0)
        {
            return result;
        }

        double remaining = Math.Max(0, availableWidth - fixedSum);
        for (int i = 0; i < weights.Count; i++)
        {
            if (weights[i] > 0)
            {
                result[i] = Math.Max(minWidth, Math.Floor(remaining * weights[i] / weightSum));
            }
        }

        return result;
    }
}
