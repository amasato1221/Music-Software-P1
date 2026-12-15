namespace MusicSoftware.Core.DataStorage;

/// <summary>中身を消した結果。</summary>
/// <param name="Deleted">消したファイルの数</param>
/// <param name="Failed">使用中などで消せなかったファイルの数</param>
/// <param name="FreedBytes">空いた容量（バイト）</param>
public sealed record CleanResult(int Deleted, int Failed, long FreedBytes);

/// <summary>
/// フォルダの中身を消す（フォルダ自体は残す）。取り直せるデータ（AI モデル・ログ）だけに使う。
/// リンクの先はたどらない。消せなかったファイルは数えて続ける。
/// </summary>
public static class DataFolderCleaner
{
    /// <summary>
    /// 消す。
    /// </summary>
    /// <param name="folder">フォルダ</param>
    /// <param name="keep">残すファイル（今日のログなど）。true を返したファイルは消さない</param>
    public static CleanResult DeleteContents(string folder, Func<string, bool>? keep = null) =>
        DeleteContents(folder, keep, DataFileOps.Real);

    /// <summary>ファイル操作を差し替えて消す（テスト用）。</summary>
    internal static CleanResult DeleteContents(string folder, Func<string, bool>? keep, DataFileOps ops)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!Directory.Exists(folder))
        {
            return new CleanResult(0, 0, 0);
        }

        int deleted = 0;
        int failed = 0;
        long freed = 0;
        Clean(new DirectoryInfo(folder), keep, ops, ref deleted, ref failed, ref freed);
        return new CleanResult(deleted, failed, freed);
    }

    private static void Clean(DirectoryInfo dir, Func<string, bool>? keep, DataFileOps ops, ref int deleted, ref int failed, ref long freed)
    {
        List<FileSystemInfo> entries;
        try
        {
            entries = ops.List(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed++;
            return;
        }

        foreach (FileSystemInfo entry in entries)
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue; // リンクは消さず、先もたどらない
            }

            if (entry is DirectoryInfo sub)
            {
                Clean(sub, keep, ops, ref deleted, ref failed, ref freed);
                TryRemoveEmpty(sub, ops);
            }
            else
            {
                var file = (FileInfo)entry; // フォルダでなければファイル
                if (keep?.Invoke(file.FullName) == true)
                {
                    continue;
                }

                long length = file.Length;
                try
                {
                    ops.DeleteFile(file);
                    deleted++;
                    freed += length;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failed++;
                }
            }
        }
    }

    private static void TryRemoveEmpty(DirectoryInfo dir, DataFileOps ops)
    {
        try
        {
            if (ops.List(dir).Count == 0)
            {
                ops.DeleteDirectory(dir);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 消せない空のフォルダは残す
        }
    }
}
