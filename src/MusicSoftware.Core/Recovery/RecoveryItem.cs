namespace MusicSoftware.Core.Recovery;

/// <summary>前回までの起動で残った、復元できる作業1つ分。</summary>
/// <param name="SourceId">書いたモードの ID（<see cref="IAutoSaveSource.AutoSaveId"/>）</param>
/// <param name="SourceName">書いたモードの名前</param>
/// <param name="OriginalPath">元のファイルの場所（無題なら null）</param>
/// <param name="SavedUtc">最後に自動保存した時刻（UTC）</param>
/// <param name="Owner">書いたアプリ（プロセス）</param>
/// <param name="DataPath">復元用コピーの場所</param>
/// <param name="MetaPath">復元用コピーの説明ファイルの場所</param>
public sealed record RecoveryItem(
    string SourceId,
    string SourceName,
    string? OriginalPath,
    DateTime SavedUtc,
    ProcessIdentity Owner,
    string DataPath,
    string MetaPath)
{
    /// <summary>画面に出す作業の名前（元のファイル名、無題なら「無題」）</summary>
    public string DocumentName => OriginalPath is null ? "無題" : Path.GetFileName(OriginalPath);
}
