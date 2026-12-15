namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>右ボタンを離したときにすること。</summary>
public enum RightClickResult
{
    /// <summary>何もしない（右ボタンの操作ではなかった）</summary>
    None,

    /// <summary>動かさずに離した：メニューを開く</summary>
    ShowMenu,

    /// <summary>ドラッグした：消しゴムを終える</summary>
    EndErase,
}

/// <summary>
/// ピアノロールの右ボタンの操作を「押して離す＝メニュー」と「ドラッグ＝消しゴム」に分ける（Issue #167）。
/// 押した位置から <see cref="DragThreshold"/> ピクセルより動いたらドラッグとみなす。
/// WPF 版と Mac 版（Avalonia）の画面の部品から同じ決まりで使う。
/// </summary>
public sealed class RightClickGesture
{
    /// <summary>ドラッグとみなす動きの大きさ（ピクセル）</summary>
    public const double DragThreshold = 4;

    private double _downX;
    private double _downY;

    /// <summary>右ボタンを押している間か</summary>
    public bool IsPressed { get; private set; }

    /// <summary>ドラッグ（消しゴム）になったか</summary>
    public bool IsDragging { get; private set; }

    /// <summary>押した位置の X</summary>
    public double DownX => _downX;

    /// <summary>押した位置の Y</summary>
    public double DownY => _downY;

    /// <summary>右ボタンが押された。</summary>
    public void Press(double x, double y)
    {
        _downX = x;
        _downY = y;
        IsPressed = true;
        IsDragging = false;
    }

    /// <summary>
    /// 押したまま動いた。この呼び出しで初めてドラッグになったときだけ true（消しゴムを始める合図）。
    /// </summary>
    public bool Move(double x, double y)
    {
        if (!IsPressed || IsDragging)
        {
            return false;
        }

        if (Math.Abs(x - _downX) > DragThreshold || Math.Abs(y - _downY) > DragThreshold)
        {
            IsDragging = true;
            return true;
        }

        return false;
    }

    /// <summary>右ボタンが離された（またはマウスの捕捉が外れた）。</summary>
    public RightClickResult Release()
    {
        if (!IsPressed)
        {
            return RightClickResult.None;
        }

        RightClickResult result = IsDragging ? RightClickResult.EndErase : RightClickResult.ShowMenu;
        IsPressed = false;
        IsDragging = false;
        return result;
    }

    /// <summary>メニューを開かずに終える（捕捉が外れたときなど）。ドラッグ中なら消しゴムを終える必要があるので true。</summary>
    public bool Cancel()
    {
        bool wasDragging = IsPressed && IsDragging;
        IsPressed = false;
        IsDragging = false;
        return wasDragging;
    }
}
