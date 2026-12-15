using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>レベルメーター（ピークの線・音割れの印、Issue #169）のテスト。docs/tests/共通基盤_テスト仕様書.md 3.28。</summary>
public class LevelMeterViewTests
{
    public sealed class ClipSource
    {
        public bool Clipped { get; set; }
    }

    [Fact]
    public void 四角はMeterBoxと同じ位置と大きさ()
        => Assert.Equal(new Rect(1, 2, 3, 4), LevelMeterView.ToRect(new MeterBox(1, 2, 3, 4)));

    [Theory]
    [InlineData(Orientation.Horizontal, true)]
    [InlineData(Orientation.Vertical, false)]
    public void ピークの線と印を描ける(Orientation orientation, bool clipped) => Sta.Run(() =>
    {
        var meter = new LevelMeterView { Level = 0.95, PeakLevel = 0.97, IsClipped = clipped, Orientation = orientation };
        meter.Measure(new Size(100, 100));
        meter.Arrange(new Rect(0, 0, 100, 100));
        meter.UpdateLayout();
        Assert.Equal(0.97, meter.PeakLevel);
        Assert.Equal(clipped, meter.IsClipped);
    });

    [Fact]
    public void 印が点いていれば消え_点いていなければ何もしない() => Sta.Run(() =>
    {
        var meter = new LevelMeterView();
        Assert.False(meter.ClearClip());
        meter.IsClipped = true;
        Assert.True(meter.ClearClip());
        Assert.False(meter.IsClipped);
    });

    [Fact]
    public void 印は既定で双方向にバインドされる() => Sta.Run(() =>
    {
        var source = new ClipSource { Clipped = true };
        var meter = new LevelMeterView { DataContext = source };
        meter.SetBinding(LevelMeterView.IsClippedProperty, new Binding(nameof(ClipSource.Clipped)));
        Assert.True(meter.IsClipped);
        meter.ClearClip();
        Assert.False(source.Clipped);
    });

    [Fact]
    public void 左ボタンを離すと印が消え_点いていなければ処理済みにしない() => Sta.Run(() =>
    {
        var meter = new LevelMeterView { IsClipped = true };
        var up = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent };
        meter.RaiseEvent(up);
        Assert.False(meter.IsClipped);
        Assert.True(up.Handled);

        var again = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent };
        meter.RaiseEvent(again);
        Assert.False(again.Handled);
    });
}
