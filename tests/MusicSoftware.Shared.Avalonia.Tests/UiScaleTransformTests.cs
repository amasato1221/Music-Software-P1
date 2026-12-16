using Avalonia.Controls;
using Avalonia.Media;
using MusicSoftware.Shared.Avalonia.Controls;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>
/// 表示の大きさ（Issue #125）を画面にかける UiScaleTransform のテスト。
/// 複合条件の組み合わせは docs/tests/表示の大きさ_テスト仕様書.md の MCC 表を参照。
/// </summary>
public class UiScaleTransformTests
{
    [Fact]
    public void 倍率をかける_1なら外す() => Ui.Run(() =>
    {
        var host = new LayoutTransformControl();
        Assert.Equal(1.0, UiScaleTransform.GetFactor(host));

        UiScaleTransform.Apply(host, 1.5);
        var scale = Assert.IsType<ScaleTransform>(host.LayoutTransform);
        Assert.Equal((1.5, 1.5), (scale.ScaleX, scale.ScaleY));
        Assert.Equal(1.5, UiScaleTransform.GetFactor(host));

        UiScaleTransform.Apply(host, 1.0);
        Assert.Null(host.LayoutTransform);
        Assert.Equal(1.0, UiScaleTransform.GetFactor(host));
    });

    [Fact]
    public void 拡大以外の変形がかかっていれば倍率は1() => Ui.Run(() =>
    {
        var host = new LayoutTransformControl { LayoutTransform = new RotateTransform(90) };
        Assert.Equal(1.0, UiScaleTransform.GetFactor(host));
    });

    [Theory]
    [InlineData(0.0)]                       // 0 より大きい: 偽
    [InlineData(-1.0)]                      // 0 より大きい: 偽
    [InlineData(double.NaN)]                // 0 より大きい: 偽（NaN）
    [InlineData(double.PositiveInfinity)]   // 0 より大きい: 真、無限大: 真
    public void 不正な倍率は例外(double factor) => Ui.Run(() =>
    {
        var host = new LayoutTransformControl();
        Assert.Throws<ArgumentOutOfRangeException>(() => UiScaleTransform.Apply(host, factor));
        Assert.Null(host.LayoutTransform);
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
    public void 拡大すると切替パネルのページに落ちる() => Ui.Run(() =>
    {
        var pager = new SectionPager();
        pager.Sections.Add(new Border { Width = 150, Height = 40 });
        pager.Sections.Add(new Border { Width = 150, Height = 40 });
        pager.Sections.Add(new Border { Width = 150, Height = 40 });
        var host = new LayoutTransformControl { Child = pager };
        using var w = new TestWindow(host, 600, 200);
        Assert.Equal(1, pager.PageCount);
        Assert.False(pager.IsSwitcherVisible);

        UiScaleTransform.Apply(host, 1.5);
        TestWindow.Flush();
        Assert.True(pager.PageCount > 1);
        Assert.True(pager.IsSwitcherVisible);
        Assert.True(pager.Bounds.Width <= 600 / 1.5 + 0.5);

        UiScaleTransform.Apply(host, 1.0);
        TestWindow.Flush();
        Assert.Equal(1, pager.PageCount);
        w.Render();
    });
}
