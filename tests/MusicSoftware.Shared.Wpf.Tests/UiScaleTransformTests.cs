using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MusicSoftware.Shared.Wpf.Controls;
using MusicSoftware.Shared.Wpf.Theme;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>
/// 表示の大きさ（Issue #125）を画面にかける UiScaleTransform のテスト。
/// 複合条件の組み合わせは docs/tests/表示の大きさ_テスト仕様書.md の MCC 表を参照。
/// </summary>
public class UiScaleTransformTests
{
    [Fact]
    public void 倍率をかける_1なら外す()
        => Sta.Run(() =>
        {
            var host = new Grid();
            Assert.Equal(1.0, UiScaleTransform.GetFactor(host));

            UiScaleTransform.Apply(host, 1.25);
            var scale = Assert.IsType<ScaleTransform>(host.LayoutTransform);
            Assert.Equal((1.25, 1.25), (scale.ScaleX, scale.ScaleY));
            Assert.Equal(1.25, UiScaleTransform.GetFactor(host));

            UiScaleTransform.Apply(host, 1.0);
            Assert.Same(Transform.Identity, host.LayoutTransform);
            Assert.Equal(1.0, UiScaleTransform.GetFactor(host));
        });

    [Fact]
    public void 拡大以外の変形がかかっていれば倍率は1()
        => Sta.Run(() => Assert.Equal(1.0, UiScaleTransform.GetFactor(new Grid { LayoutTransform = new RotateTransform(90) })));

    [Theory]
    [InlineData(0.0)]                       // 0 より大きい: 偽
    [InlineData(-1.0)]                      // 0 より大きい: 偽
    [InlineData(double.NaN)]                // 0 より大きい: 偽（NaN）
    [InlineData(double.PositiveInfinity)]   // 0 より大きい: 真、無限大: 真
    public void 不正な倍率は例外(double factor)
        => Sta.Run(() =>
        {
            var host = new Grid();
            Assert.Throws<ArgumentOutOfRangeException>(() => UiScaleTransform.Apply(host, factor));
            Assert.Same(Transform.Identity, host.LayoutTransform);
        });

    [Fact]
    public void nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => UiScaleTransform.Apply(null!, 1.0));
        Assert.Throws<ArgumentNullException>(() => UiScaleTransform.GetFactor(null!));
    }

    /// <summary>
    /// 拡大すると使える横幅が減り、横スクロールではなく切替パネルのページに落ちる（Issue #125 改善案 3）。
    /// </summary>
    [Fact]
    public void 拡大すると切替パネルのページに落ちる()
        => Sta.Run(() =>
        {
            var pager = new SectionPager();
            pager.Sections.Add(new Border { Width = 150, Height = 40 });
            pager.Sections.Add(new Border { Width = 150, Height = 40 });
            pager.Sections.Add(new Border { Width = 150, Height = 40 });
            var host = new Grid();
            host.Children.Add(pager);
            Arrange(host, 600);
            Assert.Equal(1, pager.PageCount);

            UiScaleTransform.Apply(host, 1.5);
            Arrange(host, 600);
            Assert.True(pager.PageCount > 1);
            Assert.True(pager.ActualWidth <= (600 / 1.5) + 0.5);

            UiScaleTransform.Apply(host, 1.0);
            Arrange(host, 600);
            Assert.Equal(1, pager.PageCount);
        });

    private static void Arrange(FrameworkElement element, double width)
    {
        element.Measure(new Size(width, 200));
        element.Arrange(new Rect(0, 0, width, 200));
        element.UpdateLayout();
    }
}
