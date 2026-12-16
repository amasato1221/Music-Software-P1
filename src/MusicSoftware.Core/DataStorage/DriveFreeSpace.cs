namespace MusicSoftware.Core.DataStorage;

/// <summary>ドライブの空き容量を調べる。</summary>
public static class DriveFreeSpace
{
    /// <summary>
    /// そのフォルダ（まだなければ、あるところまでさかのぼった親）があるドライブの、使える空き容量（バイト）。分からなければ null。
    /// </summary>
    /// <param name="path">フォルダかファイルの場所</param>
    public static long? Of(string path) => Of(path, Probe);

    /// <summary>ドライブの調べ方を差し替えて調べる（テスト用）。probe は準備ができているかと空き容量を返す。</summary>
    internal static long? Of(string path, Func<string, (bool Ready, long Free)> probe)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            // Linux・Mac は根（/）を渡すと別のディスクのフォルダでも / の空きになるので、あるところまでの親を渡す
            string existing = Path.GetFullPath(path);
            while (!Directory.Exists(existing) && Path.GetDirectoryName(existing) is string parent)
            {
                existing = parent;
            }

            (bool ready, long free) = probe(existing);
            return ready ? free : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static (bool Ready, long Free) Probe(string folder)
    {
        var drive = new DriveInfo(folder);
        return drive.IsReady ? (true, drive.AvailableFreeSpace) : (false, 0);
    }
}
