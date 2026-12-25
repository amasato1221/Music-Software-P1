using MusicSoftware.Core.Platform;

namespace MusicSoftware.Core.DataStorage;

/// <summary>
/// 「データと容量」の画面に出すデータの種類（Issue #183）。
/// </summary>
/// <param name="Id">種類の名前（<see cref="DataCategories"/> の定数）</param>
/// <param name="Name">画面に出す名前</param>
/// <param name="Folder">置き場所のフォルダ</param>
/// <param name="Description">何が入っているかの説明</param>
/// <param name="CanDelete">中身を消してよいか（取り直せるものだけ true）</param>
public sealed record DataCategory(string Id, string Name, string Folder, string Description, bool CanDelete);

/// <summary>データの種類の一覧を作る。</summary>
public static class DataCategories
{
    /// <summary>録音</summary>
    public const string Recordings = "recordings";

    /// <summary>YouTube などから取り込んだ曲</summary>
    public const string Downloads = "downloads";

    /// <summary>パート分離の結果</summary>
    public const string Stems = "stems";

    /// <summary>スマホから受け取った録音</summary>
    public const string Phone = "phone";

    /// <summary>AI モデル（パート分離・採譜）</summary>
    public const string Models = "models";

    /// <summary>自動保存（前回の作業の復元用）</summary>
    public const string AutoSave = "autosave";

    /// <summary>ログ</summary>
    public const string Logs = "logs";

    /// <summary>設定・音色・キット</summary>
    public const string Settings = "settings";

    /// <summary>
    /// 保存場所から、画面に出す順のデータの種類の一覧を作る。
    /// 録音・取り込み・パート分離の場所は既定の場所（各画面で保存先を変えた場合は、その場所は含まない）。
    /// </summary>
    /// <param name="paths">保存場所</param>
    public static IReadOnlyList<DataCategory> Create(AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new[]
        {
            new DataCategory(Recordings, "録音", Path.Combine(paths.Music, "録音"),
                "録音・エフェクト、テイク録音、シーケンサーで録った音声です。", false),
            new DataCategory(Downloads, "YouTube から取り込み", Path.Combine(paths.Music, "ダウンロード"),
                "プレイヤーの「URL から取り込み」で保存した曲です。", false),
            new DataCategory(Stems, "パート分離", Path.Combine(paths.Music, "パート分離"),
                "パート分離で作ったボーカル・ドラムなどの音声です。1 曲で数十〜数百 MB になります。", false),
            new DataCategory(Phone, "スマホから", Path.Combine(paths.Music, "スマホから"),
                "スマホから受け取った録音です。", false),
            new DataCategory(Models, "AI モデル", Path.Combine(paths.LocalData, "models"),
                "パート分離・採譜に使う AI モデルです。消しても、次に使うときにもう一度取得します。", true),
            new DataCategory(AutoSave, "自動保存", Path.Combine(paths.LocalData, "autosave"),
                "アプリが途中で終わったときに作業を元に戻すためのコピーです。", false),
            new DataCategory(Logs, "ログ", paths.Logs,
                "動作の記録です。今日の分は書き込み中のため消しません。", true),
            new DataCategory(Settings, "設定・音色・キット", paths.RoamingData,
                "設定、キー割り当て、シンセ・エフェクトの音色、サンプラー・ドラムのキットです。", false),
        };
    }

    /// <summary>
    /// ある種類の容量を数えるときに除くフォルダ（ほかの種類のフォルダが中にあるとき、二重に数えないため）。
    /// たとえば Mac では AI モデル（…/local/models）が設定のフォルダの中にある。
    /// </summary>
    /// <param name="all">すべての種類</param>
    /// <param name="target">数える種類</param>
    public static IReadOnlyList<string> NestedFoldersOf(IReadOnlyList<DataCategory> all, DataCategory target)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(target);
        string root = FolderUsageCalculator.Normalize(target.Folder);
        return all
            .Where(c => !ReferenceEquals(c, target))
            .Select(c => FolderUsageCalculator.Normalize(c.Folder))
            .Where(f => f.Length > root.Length && FolderUsageCalculator.IsUnder(f, root))
            .ToList();
    }
}
