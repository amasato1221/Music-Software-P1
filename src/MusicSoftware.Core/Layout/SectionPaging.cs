namespace MusicSoftware.Core.Layout;

/// <summary>
/// 横に並べる部品（セクション）を、画面の横幅に収まるようにページへ分ける。
/// 横スクロールを使わずに、収まらない分は切替ボタンで表示を切り替えるために使う。
/// </summary>
public static class SectionPaging
{
    /// <summary>幅の比較で丸め誤差を吸収するための余裕（ピクセル）。</summary>
    public const double Tolerance = 0.5;

    /// <summary>
    /// 左から順に、横幅に収まるだけセクションを詰めてページを作る。
    /// 1つで横幅を超えるセクションは、そのセクションだけで1ページにする。
    /// </summary>
    /// <param name="widths">各セクションの本来の幅（0 以上）。</param>
    /// <param name="availableWidth">使える横幅。NaN または +∞ のときは全部を1ページにする。</param>
    /// <returns>ページごとのセクション番号の一覧。セクションが0個のときは空。</returns>
    /// <exception cref="ArgumentNullException">widths が null。</exception>
    /// <exception cref="ArgumentOutOfRangeException">幅に NaN または負の値がある。</exception>
    public static IReadOnlyList<IReadOnlyList<int>> Paginate(IReadOnlyList<double> widths, double availableWidth)
    {
        ArgumentNullException.ThrowIfNull(widths);

        var pages = new List<IReadOnlyList<int>>();
        if (widths.Count == 0)
        {
            return pages;
        }

        bool unlimited = double.IsNaN(availableWidth) || double.IsPositiveInfinity(availableWidth);
        var current = new List<int>();
        double used = 0;
        for (int i = 0; i < widths.Count; i++)
        {
            double w = widths[i];
            if (double.IsNaN(w) || w < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(widths), $"{i} 番目の幅が不正です: {w}");
            }

            // 先に置いたセクションがあり、足すと横幅を超えるときは次のページへ送る
            if (!unlimited && current.Count > 0 && used + w > availableWidth + Tolerance)
            {
                pages.Add(current);
                current = new List<int>();
                used = 0;
            }

            current.Add(i);
            used += w;
        }

        pages.Add(current);
        return pages;
    }

    /// <summary>セクション番号が含まれるページの番号を返す。見つからないときは 0。</summary>
    public static int FindPageOf(IReadOnlyList<IReadOnlyList<int>> pages, int sectionIndex)
    {
        ArgumentNullException.ThrowIfNull(pages);
        for (int p = 0; p < pages.Count; p++)
        {
            if (pages[p].Contains(sectionIndex))
            {
                return p;
            }
        }

        return 0;
    }

    /// <summary>ページ番号を 0～(ページ数-1) に収める。ページ数が 0 以下なら 0。</summary>
    public static int ClampPage(int page, int pageCount)
        => pageCount <= 0 ? 0 : Math.Clamp(page, 0, pageCount - 1);

    /// <summary>2つのページ分けが同じかどうか（切替ボタンを作り直す必要があるかの判定に使う）。</summary>
    public static bool SameLayout(IReadOnlyList<IReadOnlyList<int>>? a, IReadOnlyList<IReadOnlyList<int>>? b)
    {
        if (a is null || b is null)
        {
            return ReferenceEquals(a, b);
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        for (int p = 0; p < a.Count; p++)
        {
            if (!a[p].SequenceEqual(b[p]))
            {
                return false;
            }
        }

        return true;
    }
}
