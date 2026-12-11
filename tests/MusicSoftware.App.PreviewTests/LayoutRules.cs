namespace MusicSoftware.App.PreviewTests;

/// <summary>
/// 画面の配置の決まり（詳細設計書 2.7「横スクロールを使わない」）に反しているかを判定する。
/// 画面の部品を調べる処理（<see cref="LayoutInspector"/>）から呼ぶ。判定だけを分けて単体テストで網羅する。
/// </summary>
internal static class LayoutRules
{
    /// <summary>位置の計算の誤差として許す幅（ピクセル）。</summary>
    public const double Tolerance = 1.0;

    /// <summary>
    /// 横スクロールバーが決まりに反して出ているか。
    /// </summary>
    /// <param name="isVisible">その一覧などが画面に見えているか。</param>
    /// <param name="horizontalBarShown">横スクロールバーが表示されているか。</param>
    /// <param name="isAllowed">横スクロールを使ってよい場所（例外として本人が認めた所）か。</param>
    /// <returns>見えていて、横スクロールバーが出ていて、例外の場所でなければ true。</returns>
    public static bool IsHorizontalScrollViolation(bool isVisible, bool horizontalBarShown, bool isAllowed)
        => isVisible && horizontalBarShown && !isAllowed;

    /// <summary>
    /// ボタンや入力欄が、見える範囲の左右からはみ出して切れているか。
    /// </summary>
    /// <param name="isVisible">その部品が画面に見えているか。</param>
    /// <param name="isInTimeline">時間軸で横に動かす場所（ピアノロールなど、はみ出しが前提の所）の中か。</param>
    /// <param name="left">部品の左端（画面の左上が原点）。</param>
    /// <param name="right">部品の右端。</param>
    /// <param name="clipLeft">見える範囲の左端。</param>
    /// <param name="clipRight">見える範囲の右端。</param>
    /// <returns>見えていて、時間軸の中でなく、左端か右端が見える範囲から誤差を超えて出ていれば true。</returns>
    public static bool IsCutOff(bool isVisible, bool isInTimeline, double left, double right, double clipLeft, double clipRight)
        => isVisible && !isInTimeline && (left < clipLeft - Tolerance || right > clipRight + Tolerance);
}
