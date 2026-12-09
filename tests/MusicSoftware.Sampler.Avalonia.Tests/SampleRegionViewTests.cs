using Avalonia;
using Avalonia.Input;
using MusicSoftware.Sampler.Avalonia.Controls;

namespace MusicSoftware.Sampler.Avalonia.Tests;

/// <summary>波形と切り出し範囲の部品のテスト。番号はテスト仕様書 5章の表。</summary>
public sealed class SampleRegionViewTests
{
    private const double W = 400;
    private const double H = 100;

    private static SampleRegionView Create(bool loop = false, int peaks = 100)
    {
        var data = new float[peaks];
        for (int i = 0; i < peaks; i++)
        {
            data[i] = i % 2 == 0 ? 0.8f : 2f; // 範囲外（2）は端に寄せる
        }

        return new SampleRegionView
        {
            Width = W,
            Height = H,
            Peaks = data,
            Start = 0.25,
            End = 0.75,
            LoopStart = 0.4,
            LoopEnd = 0.6,
            LoopEnabled = loop,
        };
    }

    [Fact]
    public void SPA17_初期値() => Ui.Run(() =>
    {
        var view = new SampleRegionView();
        Assert.Empty(view.Peaks!);
        Assert.Equal(0, view.Start);
        Assert.Equal(1, view.End);
        Assert.Equal(0, view.LoopStart);
        Assert.Equal(1, view.LoopEnd);
        Assert.False(view.LoopEnabled);
        Assert.Null(view.Dragging);
    });

    // 判定 peaks.Length == 0 || width <= 0（描く・つかむ）と LoopEnabled
    [Theory]
    [InlineData(0, false)]
    [InlineData(100, false)]
    [InlineData(100, true)]
    public void SPA18_描く_波形なし_ループなし_ループあり(int peaks, bool loop) => Ui.Run(() =>
    {
        SampleRegionView view = Create(loop, peaks);
        using var w = new TestWindow(view, W, H);
        w.Render();
    });

    [Fact]
    public void SPA19_描く_波形がnullでも描ける_幅0なら何もつかめない() => Ui.Run(() =>
    {
        SampleRegionView view = Create();
        view.Peaks = null;
        using var w = new TestWindow(view, W, H);
        w.Render();
        Assert.Null(view.HitTestHandle(new Point(W * 0.25, 10)));

        SampleRegionView zero = Create();
        zero.Width = 0;
        using var w2 = new TestWindow(zero, W, H);
        w2.Render();
        Assert.Null(zero.HitTestHandle(new Point(0, 10)));
    });

    // HitTestHandle の判定：ループ && 下半分 → ループのつまみ優先（MCC はテスト仕様書の表）
    [Fact]
    public void SPA20_つかむ_上半分は開始終了_下半分はループのつまみを優先() => Ui.Run(() =>
    {
        SampleRegionView loop = Create(loop: true);
        using var w = new TestWindow(loop, W, H);
        Assert.Equal(SampleRegionView.StartProperty, loop.HitTestHandle(new Point(W * 0.25, 10)));
        Assert.Equal(SampleRegionView.EndProperty, loop.HitTestHandle(new Point(W * 0.75 + SampleRegionView.HandleSize, 10)));
        Assert.Null(loop.HitTestHandle(new Point(W * 0.4, 10)));           // 上半分ではループのつまみはつかまない
        Assert.Equal(SampleRegionView.LoopStartProperty, loop.HitTestHandle(new Point(W * 0.4, 90)));
        Assert.Equal(SampleRegionView.LoopEndProperty, loop.HitTestHandle(new Point(W * 0.6 - SampleRegionView.HandleSize, 90)));
        Assert.Equal(SampleRegionView.StartProperty, loop.HitTestHandle(new Point(W * 0.25, 90))); // 下半分でもループ以外は開始・終了
        Assert.Null(loop.HitTestHandle(new Point(W * 0.5, 90)));
        Assert.Null(loop.HitTestHandle(new Point(W * 0.25 + SampleRegionView.HandleSize + 1, 10)));

        loop.LoopEnabled = false;
        Assert.Null(loop.HitTestHandle(new Point(W * 0.4, 90)));          // ループなしならループのつまみはない
    });

    [Fact]
    public void SPA21_ドラッグ_つまみを動かすと値が変わり_範囲は0から1に収める() => Ui.Run(() =>
    {
        SampleRegionView view = Create(loop: true);
        using var w = new TestWindow(view, W, H);
        w.Down(new Point(W * 0.25, 10));
        Assert.Equal(SampleRegionView.StartProperty, view.Dragging);
        w.Move(new Point(W * 0.1, 10));
        Assert.Equal(0.1, view.Start, 3);
        w.Move(new Point(-50, 10));
        Assert.Equal(0, view.Start);
        w.Up(new Point(-50, 10));
        Assert.Null(view.Dragging);

        w.Down(new Point(W * 0.6, 90));
        w.Move(new Point(W * 2, 90));
        Assert.Equal(1, view.LoopEnd);
        w.Up(new Point(W * 2, 90));
        Assert.Null(view.Dragging);
    });

    [Fact]
    public void SPA22_ドラッグ_つまみ以外や右ボタンではつかまない_カーソルが変わる() => Ui.Run(() =>
    {
        SampleRegionView view = Create();
        using var w = new TestWindow(view, W, H);
        w.Down(new Point(W * 0.5, 10));
        Assert.Null(view.Dragging);
        w.Up(new Point(W * 0.5, 10));

        w.Down(new Point(W * 0.25, 10), MouseButton.Right);
        Assert.Null(view.Dragging);
        w.Up(new Point(W * 0.25, 10), MouseButton.Right);

        w.Move(new Point(W * 0.25, 10));
        Assert.NotNull(view.Cursor);
        w.Move(new Point(W * 0.5, 10));
        Assert.Null(view.Cursor);
    });

    [Fact]
    public void SPA23_ドラッグ_つかみが外れたらやめる() => Ui.Run(() =>
    {
        SampleRegionView view = Create();
        using var w = new TestWindow(view, W, H);
        w.Down(new Point(W * 0.75, 10));
        Assert.Equal(SampleRegionView.EndProperty, view.Dragging);
        view.RaiseEvent(new PointerCaptureLostEventArgs(view, new Pointer(9, PointerType.Mouse, true)));
        Assert.Null(view.Dragging);
        w.Up(new Point(W * 0.75, 10));
    });
}
