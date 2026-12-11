namespace MusicSoftware.Core.Theme;

/// <summary>
/// 文字の大きさの決まり（Issue #125）。
/// 画面の XAML や部品のコードで、これより小さい文字を使わない（テストで全画面を確かめる）。
/// 全体を大きくしたいときは、設定の「表示の大きさ」（<see cref="Settings.UiScale"/>）で拡大する。
/// </summary>
public static class ThemeFonts
{
    /// <summary>基本の文字の大きさ（App.xaml / App.axaml のウィンドウの既定）</summary>
    public const double BaseSize = 13;

    /// <summary>小さい文字の最小値（ミキサーの値の表示など）。これ未満は読みにくいので使わない</summary>
    public const double MinimumSize = 10;

    /// <summary>読める大きさか（<see cref="MinimumSize"/> 以上の有限の数）。</summary>
    /// <param name="size">文字の大きさ</param>
    public static bool IsReadable(double size) => size >= MinimumSize && !double.IsInfinity(size);
}
