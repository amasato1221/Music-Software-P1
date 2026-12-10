namespace MusicSoftware.Player.Separation;

/// <summary>分ける細かさ（使うモデル）。</summary>
public enum StemLayout
{
    /// <summary>4パート（ドラム・ベース・その他・ボーカル）。これまでどおり。</summary>
    Four = 0,

    /// <summary>6パート（4パートにギター・ピアノを加える）。「その他」からギターとピアノを分ける。</summary>
    Six = 1,
}

/// <summary>
/// 分ける細かさごとのモデルの情報。
/// </summary>
/// <param name="Layout">分ける細かさ</param>
/// <param name="DisplayName">画面に出すモデルの名前</param>
/// <param name="DownloadUrl">取得先</param>
/// <param name="FileName">保存するファイル名</param>
/// <param name="Kinds">モデルの出力の順に並べたパート</param>
public sealed record StemModelSpec(StemLayout Layout, string DisplayName, string DownloadUrl, string FileName, IReadOnlyList<StemKind> Kinds)
{
    /// <summary>パート数</summary>
    public int StemCount => Kinds.Count;

    /// <summary>取得前に出す確認（大きさ・許諾・使い方の注意）</summary>
    public string DownloadConfirmMessage =>
        "パート分離には AI モデル（" + DisplayName + "）が必要です。初回だけインターネットから取得します（百数十 MB 程度）。\n\n"
        + StemModelInfo.LicenseNoticeText
        + "分離した音も元の曲の著作権の対象です。\n\n取得しますか？";
}

/// <summary>分ける細かさの選択肢1つ（画面の一覧に出す）。</summary>
/// <param name="Layout">分ける細かさ</param>
public sealed record StemLayoutOption(StemLayout Layout)
{
    /// <summary>画面に出す名前</summary>
    public string Name => StemLayouts.DisplayName(Layout);

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>分ける細かさの名前と、使うモデル。</summary>
public static class StemLayouts
{
    /// <summary>画面に出す順のすべての選択肢</summary>
    public static IReadOnlyList<StemLayout> All { get; } = [StemLayout.Four, StemLayout.Six];

    /// <summary>画面に出す名前</summary>
    public static string DisplayName(StemLayout layout) => layout switch
    {
        StemLayout.Four => "4パート",
        StemLayout.Six => "6パート（ギター・ピアノも分ける）",
        _ => throw new ArgumentOutOfRangeException(nameof(layout)),
    };

    /// <summary>使うモデルの情報</summary>
    public static StemModelSpec Spec(StemLayout layout) => layout switch
    {
        StemLayout.Four => StemModelInfo.Four,
        StemLayout.Six => StemModelInfo.Six,
        _ => throw new ArgumentOutOfRangeException(nameof(layout)),
    };
}
