namespace MusicSoftware.Browser.ViewModels;

/// <summary>
/// 素材ブラウザを細いパネルに置いたときの表示の決まり。横スクロールを出さないよう、
/// 幅が <see cref="CompactWidth"/> より狭いときは一覧の列を減らし、入力欄を細くする（詳細設計書 2.13・11章）。
/// </summary>
public static class BrowserPanelLayout
{
    /// <summary>これより狭いと細い表示にする（ピクセル）</summary>
    public const double CompactWidth = 560;

    /// <summary>一覧のすべての列（見出し）。並び順は画面と同じ。</summary>
    public static IReadOnlyList<string> AllColumns { get; } = new[] { "★", "名前", "種類", "長さ", "BPM", "タグ", "場所" };

    /// <summary>細い表示で残す列</summary>
    public static IReadOnlyList<string> CompactColumns { get; } = new[] { "★", "名前", "タグ" };

    /// <summary>細い表示にするか。幅が 0 以下・NaN・∞（まだ測っていない）のときは今までの表示にする。</summary>
    public static bool IsCompact(double width) =>
        !double.IsNaN(width) && !double.IsInfinity(width) && width > 0 && width < CompactWidth;

    /// <summary>表示する列</summary>
    public static IReadOnlyList<string> Columns(bool compact) => compact ? CompactColumns : AllColumns;

    /// <summary>検索欄の幅</summary>
    public static double SearchBoxWidth(bool compact) => compact ? 150 : 220;

    /// <summary>タグ入力欄の幅</summary>
    public static double TagBoxWidth(bool compact) => compact ? 170 : 260;
}
