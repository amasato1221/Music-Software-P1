namespace MusicSoftware.Core.Recovery;

/// <summary>自動保存の間隔の選択肢（設定画面のコンボボックス用）。</summary>
/// <param name="Minutes">分（0 はオフ）</param>
/// <param name="Name">表示名</param>
public sealed record AutoSaveIntervalChoice(int Minutes, string Name)
{
    /// <summary>既定の間隔（分）</summary>
    public const int DefaultMinutes = 3;

    /// <summary>選択肢の一覧</summary>
    public static IReadOnlyList<AutoSaveIntervalChoice> All { get; } = new[]
    {
        new AutoSaveIntervalChoice(1, "1 分ごと"),
        new AutoSaveIntervalChoice(3, "3 分ごと（おすすめ）"),
        new AutoSaveIntervalChoice(5, "5 分ごと"),
        new AutoSaveIntervalChoice(10, "10 分ごと"),
        new AutoSaveIntervalChoice(30, "30 分ごと"),
        new AutoSaveIntervalChoice(0, "しない"),
    };

    /// <summary>
    /// 設定の値に合う選択肢を返す。選択肢にない値（設定ファイルを手で書き換えた場合など）は既定の間隔にする。
    /// </summary>
    public static AutoSaveIntervalChoice Find(int minutes) =>
        All.FirstOrDefault(c => c.Minutes == minutes) ?? All.First(c => c.Minutes == DefaultMinutes);

    /// <inheritdoc />
    public override string ToString() => Name;
}
