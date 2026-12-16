namespace MusicSoftware.Core.Controls;

/// <summary>波形の上の区間（A-B）。曲の割合（0～1）で、<see cref="Start"/> &lt; <see cref="End"/>。</summary>
/// <param name="Start">A 地点（0～1）</param>
/// <param name="End">B 地点（0～1）</param>
public readonly record struct LoopRange(double Start, double End);

/// <summary>押したときに何を始めたか</summary>
public enum LoopDragKind
{
    /// <summary>何もしていない</summary>
    None,

    /// <summary>新しい区間を作る（動かさずに離せばその位置へ移動）</summary>
    NewRange,

    /// <summary>A 地点の端をつかんだ</summary>
    MoveStart,

    /// <summary>B 地点の端をつかんだ</summary>
    MoveEnd,
}

/// <summary>
/// 波形の上のドラッグで A-B の区間を決める・両端を直す操作（WPF 版と Mac 版の波形で共通）。
/// 押した位置から <see cref="DragThreshold"/> 以上動かすとドラッグとみなし、動かさずに離したらクリック（その位置へ移動）とみなす。
/// 区間の端から <see cref="EdgeGrab"/> 以内を押すと、その端を動かす。
/// </summary>
public sealed class LoopRangeDrag
{
    /// <summary>ドラッグとみなす動きの大きさ（画面の単位）</summary>
    public const double DragThreshold = 4;

    /// <summary>区間の端をつかめる範囲（画面の単位、左右それぞれ）</summary>
    public const double EdgeGrab = 6;

    private double _width;
    private double _pressX;
    private double _fixedRatio;

    /// <summary>押したときに始めた操作</summary>
    public LoopDragKind Kind { get; private set; }

    /// <summary>ドラッグになったか（動かした量が <see cref="DragThreshold"/> を超えた）</summary>
    public bool IsDragging { get; private set; }

    /// <summary>
    /// 区間のどちらかの端の上か（カーソルの形を変えるのに使う）。区間がない（どちらかが NaN）・幅がないときは false。
    /// </summary>
    public static bool IsOverEdge(double x, double width, double start, double end) =>
        EdgeAt(x, width, start, end) != LoopDragKind.None;

    /// <summary>押した。</summary>
    /// <param name="x">押した横位置</param>
    /// <param name="width">波形の幅</param>
    /// <param name="start">今の A 地点（割合、なければ NaN）</param>
    /// <param name="end">今の B 地点（割合、なければ NaN）</param>
    public void Press(double x, double width, double start, double end)
    {
        IsDragging = false;
        if (width <= 0)
        {
            Kind = LoopDragKind.None;
            return;
        }

        _width = width;
        _pressX = x;
        Kind = EdgeAt(x, width, start, end);
        switch (Kind)
        {
            case LoopDragKind.MoveStart:
                _fixedRatio = end;
                break;
            case LoopDragKind.MoveEnd:
                _fixedRatio = start;
                break;
            default:
                Kind = LoopDragKind.NewRange;
                _fixedRatio = Ratio(x);
                break;
        }
    }

    /// <summary>動かした。ドラッグ中なら新しい区間を返す（まだドラッグでない・押していないときは null）。</summary>
    public LoopRange? Move(double x)
    {
        if (Kind == LoopDragKind.None)
        {
            return null;
        }

        if (!IsDragging && Math.Abs(x - _pressX) < DragThreshold)
        {
            return null;
        }

        IsDragging = true;
        double moving = Ratio(x);
        return new LoopRange(Math.Min(moving, _fixedRatio), Math.Max(moving, _fixedRatio));
    }

    /// <summary>離した。ドラッグしなかったときは押した位置の割合（その位置へ移動する）、それ以外は null。</summary>
    public double? Release()
    {
        double? click = Kind != LoopDragKind.None && !IsDragging ? Ratio(_pressX) : null;
        Kind = LoopDragKind.None;
        IsDragging = false;
        return click;
    }

    /// <summary>取りやめる（マウスのつかみが外れたときなど）。</summary>
    public void Cancel()
    {
        Kind = LoopDragKind.None;
        IsDragging = false;
    }

    private static LoopDragKind EdgeAt(double x, double width, double start, double end)
    {
        if (width <= 0 || double.IsNaN(start) || double.IsNaN(end))
        {
            return LoopDragKind.None;
        }

        double startDistance = Math.Abs(x - (start * width));
        double endDistance = Math.Abs(x - (end * width));
        if (startDistance <= EdgeGrab && startDistance <= endDistance)
        {
            return LoopDragKind.MoveStart;
        }

        return endDistance <= EdgeGrab ? LoopDragKind.MoveEnd : LoopDragKind.None;
    }

    private double Ratio(double x) => Math.Clamp(x / _width, 0, 1);
}
