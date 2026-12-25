namespace MusicSoftware.Player.Features;

/// <summary>A-B リピートの状態</summary>
public enum ABRepeatState
{
    /// <summary>使っていない</summary>
    Off,

    /// <summary>A 地点だけ決めた</summary>
    PointASet,

    /// <summary>A と B を決めて繰り返し中</summary>
    Active,
}

/// <summary>
/// A-B リピート。ボタンを押すたびに「A 設定 → B 設定 → 解除」と進む。
/// 波形のドラッグや保存した区間からは <see cref="Set"/> で A と B をまとめて決める。
/// 再生位置が B を超えたら A へ戻す。
/// </summary>
public sealed class ABRepeat
{
    /// <summary>区間のいちばん短い長さ（これより短い区間は受け付けない）</summary>
    public static readonly TimeSpan MinLength = TimeSpan.FromMilliseconds(100);

    /// <summary>状態</summary>
    public ABRepeatState State { get; private set; }

    /// <summary>A 地点</summary>
    public TimeSpan PointA { get; private set; }

    /// <summary>B 地点</summary>
    public TimeSpan PointB { get; private set; }

    /// <summary>ボタンを押したときの処理。</summary>
    /// <param name="position">現在の再生位置</param>
    /// <returns>受け付けた場合 true（B が A より前・同じ位置なら false で、状態は変えない）</returns>
    public bool Press(TimeSpan position)
    {
        switch (State)
        {
            case ABRepeatState.Off:
                PointA = position;
                State = ABRepeatState.PointASet;
                return true;
            case ABRepeatState.PointASet:
                if (position <= PointA)
                {
                    return false;
                }

                PointB = position;
                State = ABRepeatState.Active;
                return true;
            default:
                Clear();
                return true;
        }
    }

    /// <summary>A と B をまとめて決めて、繰り返しを始める。</summary>
    /// <param name="pointA">A 地点（0 未満は 0 にする）</param>
    /// <param name="pointB">B 地点</param>
    /// <returns>受け付けた場合 true（B が A より <see cref="MinLength"/> 以上後ろでなければ false で、状態は変えない）</returns>
    public bool Set(TimeSpan pointA, TimeSpan pointB)
    {
        if (pointA < TimeSpan.Zero)
        {
            pointA = TimeSpan.Zero;
        }

        if (pointB - pointA < MinLength)
        {
            return false;
        }

        PointA = pointA;
        PointB = pointB;
        State = ABRepeatState.Active;
        return true;
    }

    /// <summary>解除する。</summary>
    public void Clear()
    {
        State = ABRepeatState.Off;
        PointA = TimeSpan.Zero;
        PointB = TimeSpan.Zero;
    }

    /// <summary>戻るべき位置を返す（繰り返し中で B を超えていれば A、それ以外は null）。</summary>
    public TimeSpan? CheckJump(TimeSpan position) =>
        State == ABRepeatState.Active && position >= PointB ? PointA : null;
}
