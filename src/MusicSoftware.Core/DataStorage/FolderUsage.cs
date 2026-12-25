namespace MusicSoftware.Core.DataStorage;

/// <summary>フォルダの使っている容量。</summary>
/// <param name="Exists">フォルダがあるか</param>
/// <param name="Bytes">ファイルの大きさの合計（バイト）</param>
/// <param name="Files">ファイルの数</param>
public sealed record FolderUsage(bool Exists, long Bytes, int Files)
{
    /// <summary>フォルダがないとき</summary>
    public static FolderUsage Missing { get; } = new(false, 0, 0);

    /// <summary>画面に出す文（「なし」「1.5 MB（12 ファイル）」）</summary>
    public string Describe() => !Exists || Files == 0
        ? "なし"
        : $"{ByteSize.Format(Bytes)}（{Files} ファイル）";
}

/// <summary>
/// フォルダの容量を数える。読めないファイル・フォルダは飛ばす。
/// リンク（ジャンクション・シンボリックリンク）の先はたどらない（ほかの場所を数えたり、ぐるぐる回ったりしないため）。
/// </summary>
public static class FolderUsageCalculator
{
    /// <summary>
    /// 数える。
    /// </summary>
    /// <param name="folder">フォルダ</param>
    /// <param name="exclude">数えないフォルダ（中にあるほかの種類のフォルダ）</param>
    /// <param name="cancellationToken">取り消し</param>
    public static FolderUsage Measure(string folder, IReadOnlyCollection<string>? exclude = null, CancellationToken cancellationToken = default) =>
        Measure(folder, exclude, cancellationToken, DataFileOps.Real);

    /// <summary>ファイル操作を差し替えて数える（テスト用）。</summary>
    internal static FolderUsage Measure(string folder, IReadOnlyCollection<string>? exclude, CancellationToken cancellationToken, DataFileOps ops)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!Directory.Exists(folder))
        {
            return FolderUsage.Missing;
        }

        var skip = new HashSet<string>((exclude ?? Array.Empty<string>()).Select(Normalize), PathComparer);
        long bytes = 0;
        int files = 0;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(folder));
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DirectoryInfo current = pending.Pop();
            List<FileSystemInfo> entries;
            try
            {
                entries = ops.List(current);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue; // 読めないフォルダは飛ばす
            }

            foreach (FileSystemInfo entry in entries)
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                if (entry is DirectoryInfo dir)
                {
                    if (!skip.Contains(Normalize(dir.FullName)))
                    {
                        pending.Push(dir);
                    }
                }
                else if (entry is FileInfo file)
                {
                    bytes += file.Length;
                    files++;
                }
            }
        }

        return new FolderUsage(true, bytes, files);
    }

    /// <summary>OS に合わせたパスの比べ方（Windows・Mac は大文字小文字を区別しない）</summary>
    internal static StringComparer PathComparer =>
        OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>比べるための形にする（絶対パス、末尾の区切りなし）</summary>
    internal static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>child が parent の中（同じ場所を含む）か。どちらも <see cref="Normalize"/> 済みであること。</summary>
    internal static bool IsUnder(string child, string parent)
    {
        if (PathComparer.Equals(child, parent))
        {
            return true;
        }

        string prefix = parent + Path.DirectorySeparatorChar;
        return child.StartsWith(prefix, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
    }
}
