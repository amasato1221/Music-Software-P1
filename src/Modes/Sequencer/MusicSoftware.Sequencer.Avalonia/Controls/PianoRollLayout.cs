using Avalonia;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>ピアノロールのどの欄か。</summary>
public enum RollArea
{
    /// <summary>どこでもない（左上の角・大きさ不足）</summary>
    None,

    /// <summary>ルーラー（再生位置・ループ範囲）</summary>
    Ruler,

    /// <summary>鍵盤</summary>
    Keys,

    /// <summary>ノートの欄</summary>
    Notes,

    /// <summary>ベロシティ（強さ）の欄</summary>
    Velocity,
}

/// <summary>マウスのホイールでする操作。</summary>
public enum WheelAction
{
    /// <summary>何もしない</summary>
    None,

    /// <summary>横に拡大・縮小</summary>
    Zoom,

    /// <summary>時間の方向（横）にスクロール</summary>
    ScrollTime,

    /// <summary>音の高さの方向（縦）にスクロール</summary>
    ScrollNotes,

    /// <summary>縦（ノート1段の高さ）に拡大・縮小（Alt／Option＋ホイール、Issue #167）</summary>
    ZoomNotes,
}

/// <summary>ピアノロールのマウスカーソルの形。</summary>
public enum RollCursor
{
    /// <summary>矢印</summary>
    Arrow,

    /// <summary>十字（消しゴム）</summary>
    Cross,

    /// <summary>左右の矢印（ノートの端で長さを変える）</summary>
    SizeWestEast,

    /// <summary>四方向の矢印（ノートを動かす）</summary>
    SizeAll,

    /// <summary>手（鉛筆・コードで置く）</summary>
    Hand,
}

/// <summary>
/// ピアノロールの欄の配置と、マウス・ホイール・カーソルの判定（画面の部品から切り離して単体テストできるようにしたもの）。
/// 値は WPF 版の PianoRollControl と同じ。
/// </summary>
public static class PianoRollLayout
{
    /// <summary>ルーラーの高さ</summary>
    public const double RulerHeight = 24;

    /// <summary>鍵盤の幅</summary>
    public const double KeyWidth = 56;

    /// <summary>ベロシティ欄の高さ</summary>
    public const double VelocityHeight = 72;

    /// <summary>ノートを描く領域の幅。</summary>
    public static double NotesWidth(Size size) => Math.Max(0, size.Width - KeyWidth);

    /// <summary>ノートを描く領域の高さ。</summary>
    public static double NotesHeight(Size size) => Math.Max(0, size.Height - RulerHeight - VelocityHeight);

    /// <summary>描けるだけの大きさがあるか（鍵盤より広く、ルーラーとベロシティ欄より高い）。</summary>
    public static bool CanDraw(Size size) => size.Width > KeyWidth && size.Height > RulerHeight + VelocityHeight;

    /// <summary>
    /// 位置がどの欄か。WPF 版と同じ順に調べる：ルーラー（鍵盤の右）→鍵盤（ルーラーより下・ベロシティ欄より上）→
    /// ベロシティ欄（鍵盤の右）→ノートの欄。左上の角と左下の「強さ」の文字の欄はどこでもない。
    /// </summary>
    public static RollArea AreaAt(Point p, Size size)
    {
        double notesBottom = RulerHeight + NotesHeight(size);
        if (p.Y < RulerHeight && p.X >= KeyWidth)
        {
            return RollArea.Ruler;
        }

        if (p.X < KeyWidth && p.Y >= RulerHeight && p.Y < notesBottom)
        {
            return RollArea.Keys;
        }

        if (p.X >= KeyWidth && p.Y >= notesBottom)
        {
            return RollArea.Velocity;
        }

        if (p.X >= KeyWidth && p.Y >= RulerHeight)
        {
            return RollArea.Notes;
        }

        return RollArea.None;
    }

    /// <summary>
    /// ホイールの操作を決める。Ctrl（Mac は ⌘）＋縦＝拡大縮小、Shift＋縦＝横スクロール、
    /// 横の動き（Mac のトラックパッドの横スワイプ）が縦より大きいとき＝横スクロール、それ以外の縦＝音の高さのスクロール。
    /// </summary>
    public static WheelAction ClassifyWheel(bool ctrl, bool shift, double deltaX, double deltaY) =>
        ClassifyWheel(ctrl, false, shift, deltaX, deltaY);

    /// <summary>
    /// ホイールの操作を決める（Alt つき）。Ctrl が優先、次に Alt（Mac は Option）＋縦＝縦の拡大縮小、その後は Alt なしと同じ。
    /// </summary>
    public static WheelAction ClassifyWheel(bool ctrl, bool alt, bool shift, double deltaX, double deltaY)
    {
        if (ctrl && deltaY != 0)
        {
            return WheelAction.Zoom;
        }

        if (!ctrl && alt && deltaY != 0)
        {
            return WheelAction.ZoomNotes;
        }

        if (!ctrl && shift && deltaY != 0)
        {
            return WheelAction.ScrollTime;
        }

        if (!ctrl && deltaX != 0 && Math.Abs(deltaX) > Math.Abs(deltaY))
        {
            return WheelAction.ScrollTime;
        }

        if (!ctrl && !shift && deltaY != 0)
        {
            return WheelAction.ScrollNotes;
        }

        return WheelAction.None;
    }

    /// <summary>
    /// ホイールの量を WPF の量（1 目盛り＝120）にする。横スクロールは Shift のときは縦の量、それ以外は横の量を使う。
    /// </summary>
    public static double WheelAmount(WheelAction action, bool shift, double deltaX, double deltaY) => action switch
    {
        WheelAction.ScrollTime => (shift && deltaY != 0 ? deltaY : deltaX) * 120,
        _ => deltaY * 120,
    };

    /// <summary>マウスの下にあるものと道具からカーソルの形を決める（WPF 版と同じ順）。</summary>
    public static RollCursor CursorFor(RollArea area, EditTool tool, bool hasHit, bool edge)
    {
        if (area != RollArea.Notes)
        {
            return RollCursor.Arrow;
        }

        if (tool == EditTool.Eraser)
        {
            return RollCursor.Cross;
        }

        if (hasHit && edge)
        {
            return RollCursor.SizeWestEast;
        }

        if (hasHit)
        {
            return RollCursor.SizeAll;
        }

        return tool is EditTool.Pencil or EditTool.Chord ? RollCursor.Hand : RollCursor.Arrow;
    }

    /// <summary>
    /// 縦線の間隔（tick）。グリッドの線が 5 ピクセル以上空くならグリッド、拍なら拍、それ以外は小節ごと。
    /// グリッドが 0 以下のときは 1 tick とみなす。
    /// </summary>
    public static long LineStep(long gridTicks, long beatTicks, long barTicks, double pixelsPerTick)
    {
        long grid = Math.Max(1, gridTicks);
        if (grid * pixelsPerTick >= 5)
        {
            return grid;
        }

        return beatTicks * pixelsPerTick >= 5 ? beatTicks : barTicks;
    }

    /// <summary>小節番号を何小節おきに書くか（番号どうしが 30 ピクセル以上空くように）。最低 1。</summary>
    public static long LabelEvery(long barTicks, double pixelsPerTick) =>
        Math.Max(1, (long)Math.Ceiling(30 / (barTicks * pixelsPerTick)));

    /// <summary>ループの帯を描くか。終わりが始まり以前なら描かない。ノートの欄はループが有効なときだけ描く。</summary>
    public static bool ShowsLoop(LoopRange loop, bool inRuler) =>
        loop.EndTick > loop.StartTick && (inRuler || loop.Enabled);

    /// <summary>ルーラーの位置を、グリッドに合わせた tick にする（0 より前にはしない）。</summary>
    public static long SnapTick(double tick, int gridTicks) =>
        Math.Max(0, Quantizer.Round((long)Math.Round(tick), gridTicks));

    /// <summary>トラックの番号を色の数で回した位置にする（負の数も正にする）。</summary>
    public static int ColorIndex(int trackIndex, int colorCount) =>
        ((trackIndex % colorCount) + colorCount) % colorCount;
}
