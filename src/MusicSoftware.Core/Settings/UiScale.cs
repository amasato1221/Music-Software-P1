namespace MusicSoftware.Core.Settings;

/// <summary>
/// 表示の大きさ（メイン画面全体の拡大率）の決まり（Issue #125）。
/// 値は百分率の整数で持つ（小数の比較で選択肢と一致しなくなるのを避けるため）。
/// </summary>
public static class UiScale
{
    /// <summary>既定の大きさ（100%）</summary>
    public const int DefaultPercent = 100;

    /// <summary>選べる大きさ（百分率）</summary>
    public static IReadOnlyList<int> Choices { get; } = new[] { 90, 100, 125, 150 };

    /// <summary>
    /// 保存値を選択肢のどれかにそろえる。選択肢にない値（手で書き換えた設定ファイルなど）は既定の 100% にする。
    /// </summary>
    /// <param name="percent">保存されていた値</param>
    public static int Normalize(int percent) => Choices.Contains(percent) ? percent : DefaultPercent;

    /// <summary>画面にかける倍率（1.0 = 100%）。選択肢にない値は 1.0。</summary>
    /// <param name="percent">保存されていた値</param>
    public static double ToFactor(int percent) => Normalize(percent) / 100.0;
}

/// <summary>表示の大きさの選択肢（設定画面の表示用）。</summary>
/// <param name="Percent">大きさ（百分率）</param>
/// <param name="Name">表示名</param>
public sealed record UiScaleChoice(int Percent, string Name)
{
    /// <summary>選択肢の一覧</summary>
    public static IReadOnlyList<UiScaleChoice> All { get; } = UiScale.Choices
        .Select(p => new UiScaleChoice(p, p == UiScale.DefaultPercent ? $"{p}%（標準）" : $"{p}%"))
        .ToList();

    /// <summary>大きさの選択肢を探す。選択肢にない値は既定（100%）。</summary>
    public static UiScaleChoice Find(int percent) => All.First(c => c.Percent == UiScale.Normalize(percent));

    /// <inheritdoc />
    public override string ToString() => Name;
}
