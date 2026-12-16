using MusicSoftware.Core.Controls;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// 波形のドラッグで A-B の区間を決める操作 LoopRangeDrag のテスト（Issue #173）。
/// 幅 200 の波形で、区間があるときは 0.25～0.75（x=50～150）とする。
/// </summary>
public class LoopRangeDragTests
{
    private const double Width = 200;

    // ───────────── 端の判定 IsOverEdge ─────────────

    /// <summary>区間がない・幅がないときは端ではない（判定条件：幅・A・B のそれぞれ）。</summary>
    [Theory]
    [InlineData(0, 0.25, 0.75)]       // 幅なし
    [InlineData(-1, 0.25, 0.75)]      // 幅が負
    [InlineData(Width, double.NaN, 0.75)] // A なし
    [InlineData(Width, 0.25, double.NaN)] // B なし
    public void 端の判定_区間か幅がなければ端ではない(double width, double start, double end) =>
        Assert.False(LoopRangeDrag.IsOverEdge(50, width, start, end));

    /// <summary>
    /// A の端と B の端の判定。条件 A=A の端から EdgeGrab 以内、B=A の方が B より近い（同じも含む）の複数条件網羅と、
    /// B の端から EdgeGrab 以内かどうか。
    /// </summary>
    [Theory]
    [InlineData(50, 0.25, 0.75, LoopDragKind.MoveStart)]   // A=真・B=真 → A の端
    [InlineData(56, 0.25, 0.75, LoopDragKind.MoveStart)]   // 境目（ちょうど 6）も A の端
    [InlineData(54, 0.25, 0.28, LoopDragKind.MoveEnd)]     // A=真・B=偽（B の方が近い）→ B の端（B から 2）
    [InlineData(100, 0.25, 0.75, LoopDragKind.NewRange)]   // A=偽・B=真（A は遠く B はもっと遠い）→ 端ではない
    [InlineData(146, 0.25, 0.75, LoopDragKind.MoveEnd)]    // A=偽・B=偽（B の方が近い）→ B から 4 で B の端
    [InlineData(140, 0.25, 0.75, LoopDragKind.NewRange)]   // A=偽・B=偽（B から 10）→ 端ではない
    [InlineData(50, 0.25, 0.25, LoopDragKind.MoveStart)]   // A と B が同じ位置 → A を優先
    public void 端の判定_押したときの操作(double x, double start, double end, LoopDragKind expected)
    {
        var drag = new LoopRangeDrag();
        drag.Press(x, Width, start, end);
        Assert.Equal(expected, drag.Kind);
        Assert.Equal(expected != LoopDragKind.NewRange, LoopRangeDrag.IsOverEdge(x, Width, start, end));
    }

    // ───────────── 新しい区間 ─────────────

    [Fact]
    public void 新しい区間_しきい値までは区間にせず_超えたら押した位置から今の位置まで()
    {
        var drag = new LoopRangeDrag();
        drag.Press(50, Width, double.NaN, double.NaN);
        Assert.Equal(LoopDragKind.NewRange, drag.Kind);
        Assert.False(drag.IsDragging);

        Assert.Null(drag.Move(53));                 // 3 だけ動かした → まだクリック
        Assert.Null(drag.Move(47));
        Assert.False(drag.IsDragging);

        Assert.Equal(new LoopRange(0.25, 0.5), drag.Move(100));
        Assert.True(drag.IsDragging);
        Assert.Equal(new LoopRange(0.25, 0.26), drag.Move(52));   // ドラッグになったら小さな動きも区間にする
        Assert.Equal(new LoopRange(0.1, 0.25), drag.Move(20));    // 押した位置より左へ → 入れ替える
        Assert.Equal(new LoopRange(0, 0.25), drag.Move(-30));     // 左端より外 → 0
        Assert.Equal(new LoopRange(0.25, 1), drag.Move(400));     // 右端より外 → 1

        Assert.Null(drag.Release());                // ドラッグしたので移動はしない
        Assert.Equal(LoopDragKind.None, drag.Kind);
        Assert.False(drag.IsDragging);
    }

    [Fact]
    public void クリック_動かさずに離すと押した位置へ移動()
    {
        var drag = new LoopRangeDrag();
        drag.Press(50, Width, 0.6, 0.8);
        Assert.Null(drag.Move(52));
        Assert.Equal(0.25, drag.Release());
        Assert.Null(drag.Release());   // 2回目は何もしない
    }

    // ───────────── 端を直す ─────────────

    [Fact]
    public void A_の端をつかむと_Bはそのままで_Aだけ動く_追い越すと入れ替わる()
    {
        var drag = new LoopRangeDrag();
        drag.Press(52, Width, 0.25, 0.75);
        Assert.Equal(LoopDragKind.MoveStart, drag.Kind);
        Assert.Equal(new LoopRange(0.4, 0.75), drag.Move(80));
        Assert.Equal(new LoopRange(0.75, 0.9), drag.Move(180));
        Assert.Null(drag.Release());
    }

    [Fact]
    public void B_の端をつかむと_Aはそのままで_Bだけ動く()
    {
        var drag = new LoopRangeDrag();
        drag.Press(149, Width, 0.25, 0.75);
        Assert.Equal(LoopDragKind.MoveEnd, drag.Kind);
        Assert.Equal(new LoopRange(0.25, 0.85), drag.Move(170));
        Assert.Null(drag.Release());
    }

    [Fact]
    public void 端をつかんで動かさずに離すと_その位置へ移動()
    {
        var drag = new LoopRangeDrag();
        drag.Press(150, Width, 0.25, 0.75);
        Assert.Equal(0.75, drag.Release());
    }

    // ───────────── 押していない・幅なし・取りやめ ─────────────

    [Fact]
    public void 押していないと動かしても離しても何もしない()
    {
        var drag = new LoopRangeDrag();
        Assert.Null(drag.Move(100));
        Assert.Null(drag.Release());
    }

    [Fact]
    public void 幅がないと押しても何もしない()
    {
        var drag = new LoopRangeDrag();
        drag.Press(50, 0, 0.25, 0.75);
        Assert.Equal(LoopDragKind.None, drag.Kind);
        Assert.Null(drag.Move(100));
        Assert.Null(drag.Release());
    }

    [Fact]
    public void 取りやめると離しても移動しない()
    {
        var drag = new LoopRangeDrag();
        drag.Press(50, Width, double.NaN, double.NaN);
        Assert.NotNull(drag.Move(100));
        drag.Cancel();
        Assert.Equal(LoopDragKind.None, drag.Kind);
        Assert.False(drag.IsDragging);
        Assert.Null(drag.Move(120));
        Assert.Null(drag.Release());
    }
}
