using MusicSoftware.Synth.Avalonia.Controls;

namespace MusicSoftware.Synth.Avalonia.Tests;

/// <summary>オシロスコープの部品のテスト。番号はテスト仕様書 5章の表。</summary>
public sealed class ScopeViewTests
{
    // 判定 samples[i - 1] < 0 && samples[i] >= 0（MCC はテスト仕様書の表）、前半だけ探す
    [Fact]
    public void SA20_上向きにゼロをまたぐ位置を前半から探す()
    {
        Assert.Throws<ArgumentNullException>(() => ScopeView.FindTriggerIndex(null!));
        Assert.Equal(2, ScopeView.FindTriggerIndex(new[] { 0.5f, -0.5f, 0f, 0.5f, 0.2f, 0.1f }));   // 負→0（≧0）
        Assert.Equal(0, ScopeView.FindTriggerIndex(new[] { 0.5f, 0.4f, 0.3f, 0.2f }));             // 前が負でない
        Assert.Equal(0, ScopeView.FindTriggerIndex(new[] { -0.5f, -0.4f, -0.3f, -0.2f }));         // 後ろが負のまま
        Assert.Equal(0, ScopeView.FindTriggerIndex(new[] { 0.1f, 0.1f, -0.1f, 0.1f }));            // またぐのが後半だけ
        Assert.Equal(0, ScopeView.FindTriggerIndex(Array.Empty<float>()));
    }

    [Fact]
    public void SA21_縦の位置_上が正_範囲外は端に寄せる()
    {
        Assert.Equal(50, ScopeView.ToY(0f, 100));
        Assert.Equal(2, ScopeView.ToY(1f, 100));
        Assert.Equal(98, ScopeView.ToY(-1f, 100));
        Assert.Equal(2, ScopeView.ToY(5f, 100));
        Assert.Equal(98, ScopeView.ToY(-5f, 100));
    }

    // 判定 samples.Length < 2 || w <= 0 || h <= 0（MCC はテスト仕様書の表）
    [Theory]
    [InlineData(1024, 200, 90)]
    [InlineData(1, 200, 90)]
    [InlineData(0, 200, 90)]
    [InlineData(1024, 0, 90)]
    [InlineData(1024, 200, 0)]
    public void SA22_描く_サンプル数と大きさ(int count, double width, double height) => Ui.Run(() =>
    {
        float[] samples = Enumerable.Range(0, count).Select(i => (float)Math.Sin(i * 0.05)).ToArray();
        var view = new ScopeView { Samples = samples, Width = width, Height = height };
        using var w = new TestWindow(view, 300, 120);
        w.Render();
        Assert.Same(samples, view.Samples);
    });

    [Fact]
    public void SA23_描く_サンプルがnullでも描ける() => Ui.Run(() =>
    {
        var view = new ScopeView();
        Assert.Empty(view.Samples!);
        view.Samples = null;
        using var w = new TestWindow(view, 200, 90);
        w.Render();
    });
}
