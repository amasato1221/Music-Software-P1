namespace MusicSoftware.Core.DataStorage;

/// <summary>
/// 容量を数える・中身を消すときのファイル操作（テストで失敗を起こすために差し替えられるようにしたもの）。
/// </summary>
internal sealed class DataFileOps
{
    /// <summary>本物のファイル操作</summary>
    public static DataFileOps Real { get; } = new();

    /// <summary>フォルダの中のファイル・フォルダの一覧</summary>
    public Func<DirectoryInfo, List<FileSystemInfo>> List { get; init; } = d => d.EnumerateFileSystemInfos().ToList();

    /// <summary>ファイルを消す</summary>
    public Action<FileInfo> DeleteFile { get; init; } = f => f.Delete();

    /// <summary>空のフォルダを消す</summary>
    public Action<DirectoryInfo> DeleteDirectory { get; init; } = d => d.Delete();
}
