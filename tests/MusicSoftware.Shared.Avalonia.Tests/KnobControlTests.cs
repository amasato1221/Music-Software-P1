using Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>つまみのテスト。</summary>
public class KnobControlTests
{
    [Fact]
    public void 指定がないときの値() => Ui.Run(() =>
    {
        var knob = new KnobControl();
        Assert.Equal(KnobControl.DefaultMaximum, knob.Maximum);
        Assert.Equal(KnobControl.DefaultSmallChange, knob.SmallChange);
        Assert.Equal(KnobControl.DefaultSize, knob.Width);
        Assert.Equal(KnobControl.DefaultSize, knob.Height);
        Assert.True(knob.Focusable);
        Assert.Equal(0, knob.DefaultValue);
        knob.DefaultValue = 0.3;
        Assert.Equal(0.3, knob.DefaultValue);
    });

    [Theory]
    [InlineData(0.5, 100, false, 1.0)] // 半分動かすと 0.5 増える
    [InlineData(0.5, 100, true, 0.55)] // Shift は 10 分の 1
    [InlineData(0.5, 1000, false, 1.0)] // 上限で止まる
    [InlineData(0.5, -1000, false, 0.0)] // 下限で止まる
    public void ドラッグの量から値を求める(double start, double delta, bool fine, double expected) =>
        Assert.Equal(expected, KnobControl.ValueFromDrag(start, delta, 0, 1, fine), 6);

    [Theory]
    [InlineData(120, false, 0.6)]
    [InlineData(-120, false, 0.4)]
    [InlineData(0, false, 0.5)]
    [InlineData(120, true, 0.51)]
    public void ホイールで値を求める(double delta, bool fine, double expected) =>
        Assert.Equal(expected, KnobControl.ValueFromWheel(0.5, delta, 0.1, 0, 1, fine), 6);

    [Fact]
    public void ホイールでも範囲に収める() =>
        Assert.Equal(1, KnobControl.ValueFromWheel(0.99, 1, 0.1, 0, 1, false));

    [Theory]
    [InlineData(48, 0.5)] // 通常（値の輪あり）
    [InlineData(48, 0)] // 値が最小（値の輪を描かない）
    [InlineData(10, 0.5)] // 小さくてつまみの本体を描けない
    [InlineData(4, 0.5)] // 小さすぎて何も描かない
    public void 大きさと値によらず描ける(double size, double value) => Ui.Run(() =>
    {
        using var w = new TestWindow(new KnobControl { Width = size, Height = size, Value = value });
        w.Render();
    });

    [Fact]
    public void 上へドラッグすると値が増え離すと止まる() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.2 };
        using var w = new TestWindow(knob);
        w.Move(150, 100); // 押していないときは動かない
        Assert.Equal(0.2, knob.Value);
        w.Down(150, 100);
        Assert.True(knob.IsDragging);
        Assert.True(knob.IsFocused);
        w.Move(150, 60);
        Assert.Equal(0.4, knob.Value, 6);
        w.Move(150, 60, RawInputModifiers.Shift);
        Assert.Equal(0.22, knob.Value, 6);
        w.Up(150, 60);
        Assert.False(knob.IsDragging);
        w.Move(150, 0);
        Assert.Equal(0.22, knob.Value, 6);
    });

    [Fact]
    public void 左以外のボタンでは動かない() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.2 };
        using var w = new TestWindow(knob);
        w.Down(150, 100, MouseButton.Right);
        Assert.False(knob.IsDragging);
        w.Up(150, 100, MouseButton.Right);
    });

    [Fact]
    public void ダブルクリックで既定値に戻る() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.9, DefaultValue = 0.25 };
        using var w = new TestWindow(knob);
        w.Down(150, 100);
        w.Up(150, 100);
        w.Down(150, 100);
        Assert.Equal(0.25, knob.Value);
        Assert.False(knob.IsDragging);
        w.Up(150, 100);
    });

    [Fact]
    public void ホイールで値が変わる() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.5 };
        using var w = new TestWindow(knob);
        w.Wheel(150, 100, 1);
        Assert.Equal(0.51, knob.Value, 6);
        w.Wheel(150, 100, -1, RawInputModifiers.Shift);
        Assert.Equal(0.509, knob.Value, 6);
    });

    [Fact]
    public void つかみを失うとドラッグをやめる() => Ui.Run(() =>
    {
        var knob = new KnobControl { Value = 0.5 };
        using var w = new TestWindow(knob);
        w.Down(150, 100);
        Assert.True(knob.IsDragging);
        w.Window.Content = null; // 画面から外すとつかみが外れる
        TestWindow.Flush();
        Assert.False(knob.IsDragging);
    });
}
