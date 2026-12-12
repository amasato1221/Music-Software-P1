using MusicSoftware.Core.Layout;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// SectionPaging（横幅に収まるようにページへ分ける）のテスト。
/// 複合条件の組み合わせは docs/tests/共通基盤_テスト仕様書.md の MCC 表を参照。
/// </summary>
public class SectionPagingTests
{
    private static int[][] ToArrays(IReadOnlyList<IReadOnlyList<int>> pages)
        => pages.Select(p => p.ToArray()).ToArray();

    [Fact]
    public void Paginate_nullは例外()
        => Assert.Throws<ArgumentNullException>(() => SectionPaging.Paginate(null!, 100));

    [Fact]
    public void Paginate_セクションなし_空()
        => Assert.Empty(SectionPaging.Paginate(Array.Empty<double>(), 100));

    [Fact]
    public void Paginate_全部収まる_1ページ()
    {
        var pages = SectionPaging.Paginate(new double[] { 100, 200, 300 }, 600);
        Assert.Equal(new[] { new[] { 0, 1, 2 } }, ToArrays(pages));
    }

    [Fact]
    public void Paginate_収まらない_詰めて次のページへ()
    {
        var pages = SectionPaging.Paginate(new double[] { 300, 300, 300, 100, 250 }, 650);
        Assert.Equal(new[] { new[] { 0, 1 }, new[] { 2, 3, 4 } }, ToArrays(pages));
    }

    [Fact]
    public void Paginate_丸め誤差の範囲は収まる扱い()
    {
        var pages = SectionPaging.Paginate(new double[] { 300, 300.4 }, 600);
        Assert.Single(pages);
    }

    [Fact]
    public void Paginate_誤差を超えると次のページ()
    {
        var pages = SectionPaging.Paginate(new double[] { 300, 300.6 }, 600);
        Assert.Equal(2, pages.Count);
    }

    [Fact]
    public void Paginate_1つで横幅を超えるセクション_単独で1ページ()
    {
        var pages = SectionPaging.Paginate(new double[] { 900, 100, 1000 }, 500);
        Assert.Equal(new[] { new[] { 0 }, new[] { 1 }, new[] { 2 } }, ToArrays(pages));
    }

    [Fact]
    public void Paginate_幅が0以下_1つずつのページ()
    {
        var pages = SectionPaging.Paginate(new double[] { 10, 10 }, 0);
        Assert.Equal(new[] { new[] { 0 }, new[] { 1 } }, ToArrays(pages));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Paginate_横幅に制限なし_1ページ(double available)
    {
        var pages = SectionPaging.Paginate(new double[] { 5000, 5000 }, available);
        Assert.Equal(new[] { new[] { 0, 1 } }, ToArrays(pages));
    }

    [Fact]
    public void Paginate_幅0のセクション_同じページに入る()
    {
        var pages = SectionPaging.Paginate(new double[] { 100, 0 }, 100);
        Assert.Single(pages);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(-1)]
    public void Paginate_不正な幅は例外(double bad)
        => Assert.Throws<ArgumentOutOfRangeException>(() => SectionPaging.Paginate(new[] { 10, bad }, 100));

    [Fact]
    public void FindPageOf_含まれるページを返す()
    {
        var pages = SectionPaging.Paginate(new double[] { 300, 300, 300 }, 650);
        Assert.Equal(0, SectionPaging.FindPageOf(pages, 1));
        Assert.Equal(1, SectionPaging.FindPageOf(pages, 2));
    }

    [Fact]
    public void FindPageOf_見つからない_0()
    {
        var pages = SectionPaging.Paginate(new double[] { 300 }, 650);
        Assert.Equal(0, SectionPaging.FindPageOf(pages, 5));
        Assert.Equal(0, SectionPaging.FindPageOf(Array.Empty<IReadOnlyList<int>>(), 0));
    }

    [Fact]
    public void FindPageOf_nullは例外()
        => Assert.Throws<ArgumentNullException>(() => SectionPaging.FindPageOf(null!, 0));

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(3, -1, 0)]
    [InlineData(-1, 3, 0)]
    [InlineData(1, 3, 1)]
    [InlineData(5, 3, 2)]
    public void ClampPage_範囲に収める(int page, int count, int expected)
        => Assert.Equal(expected, SectionPaging.ClampPage(page, count));

    [Fact]
    public void SameLayout_比較()
    {
        var a = SectionPaging.Paginate(new double[] { 300, 300, 300 }, 650);
        var same = SectionPaging.Paginate(new double[] { 300, 300, 300 }, 650);
        var otherCount = SectionPaging.Paginate(new double[] { 300, 300, 300 }, 1000);
        var otherItems = SectionPaging.Paginate(new double[] { 400, 300, 300 }, 650);

        Assert.True(SectionPaging.SameLayout(a, same));
        Assert.False(SectionPaging.SameLayout(a, otherCount));
        Assert.False(SectionPaging.SameLayout(a, otherItems));
        Assert.True(SectionPaging.SameLayout(null, null));
        Assert.False(SectionPaging.SameLayout(a, null));
        Assert.False(SectionPaging.SameLayout(null, a));
    }
}

/// <summary>ColumnWidthFitter（列幅を横幅に合わせる）のテスト。</summary>
public class ColumnWidthFitterTests
{
    [Fact]
    public void Fit_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ColumnWidthFitter.Fit(null!, Array.Empty<double>(), 100));
        Assert.Throws<ArgumentNullException>(() => ColumnWidthFitter.Fit(Array.Empty<double>(), null!, 100));
    }

    [Fact]
    public void Fit_数が違うと例外()
        => Assert.Throws<ArgumentException>(() => ColumnWidthFitter.Fit(new double[] { 1 }, new double[] { 1, 2 }, 100));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    [InlineData(-5)]
    public void Fit_横幅が不正_そのまま(double available)
    {
        var r = ColumnWidthFitter.Fit(new double[] { 24, 180 }, new double[] { 0, 1 }, available);
        Assert.Equal(new double[] { 24, 180 }, r);
    }

    [Fact]
    public void Fit_重みつきの列なし_そのまま()
    {
        var r = ColumnWidthFitter.Fit(new double[] { 24, 56 }, new double[] { 0, -1 }, 300);
        Assert.Equal(new double[] { 24, 56 }, r);
    }

    [Fact]
    public void Fit_残りを重みの比で分ける()
    {
        // 固定 24 + 56 = 80、残り 220 を 3:2 で分ける → 132, 88
        var r = ColumnWidthFitter.Fit(new double[] { 24, 180, 120, 56 }, new double[] { 0, 3, 2, 0 }, 300);
        Assert.Equal(new double[] { 24, 132, 88, 56 }, r);
    }

    [Fact]
    public void Fit_狭すぎるときは最小幅()
    {
        var r = ColumnWidthFitter.Fit(new double[] { 100, 10 }, new double[] { 0, 1 }, 50, 40);
        Assert.Equal(new double[] { 100, 40 }, r);
    }

    [Fact]
    public void Fit_最小幅にした列の分をほかの列から引く()
    {
        // 160 を 4:1:1:2 で分けると 80,20,20,40 → 20 の2列を 40 にし、残り 80 を 4:2 で分ける → 53,40,40,26 ではなく、
        // 26 も最小幅未満なので 40 にして、残り 40 を最初の列に → 40,40,40,40（合計が横幅を超えない）
        var r = ColumnWidthFitter.Fit(new double[] { 220, 60, 70, 120 }, new double[] { 4, 1, 1, 2 }, 160, 40);
        Assert.Equal(new double[] { 40, 40, 40, 40 }, r);
        Assert.True(r.Sum() <= 160);
    }

    [Fact]
    public void Fit_一部だけ最小幅にして残りを比で分ける()
    {
        // 300 を 4:1:1:2 で分けると 150,37.5,37.5,75 → 2列を 40 にし、残り 220 を 4:2 で分ける → 146,40,40,73
        var r = ColumnWidthFitter.Fit(new double[] { 220, 60, 70, 120 }, new double[] { 4, 1, 1, 2 }, 300, 40);
        Assert.Equal(new double[] { 146, 40, 40, 73 }, r);
        Assert.True(r.Sum() <= 300);
    }
}
