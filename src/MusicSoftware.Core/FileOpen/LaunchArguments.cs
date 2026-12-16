namespace MusicSoftware.Core.FileOpen;

/// <summary>
/// 起動時の引数から、開くファイルだけを取り出す。
/// 「--」で始まる引数（Velopack の --veloapp-install など）と、Mac の古い起動で付く「-psn_」で始まる引数は除く。
/// </summary>
public static class LaunchArguments
{
    /// <summary>引数からファイルの場所を取り出す（絶対パスにし、同じものは1つにまとめる）。</summary>
    /// <param name="args">起動時の引数（null なら空とみなす）</param>
    /// <param name="baseDirectory">相対パスの基準（null なら今のフォルダ）</param>
    public static IReadOnlyList<string> GetFiles(IEnumerable<string?>? args, string? baseDirectory = null)
    {
        var files = new List<string>();
        if (args is null)
        {
            return files;
        }

        foreach (string? arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg) || IsOption(arg))
            {
                continue;
            }

            string? full = ToFullPath(arg.Trim().Trim('"'), baseDirectory);
            if (full is not null && !files.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                files.Add(full);
            }
        }

        return files;
    }

    /// <summary>ファイルではない引数（オプション）か。</summary>
    internal static bool IsOption(string arg) =>
        arg.StartsWith("--", StringComparison.Ordinal) || arg.StartsWith("-psn_", StringComparison.Ordinal);

    /// <summary>絶対パスにする。パスとして正しくなければ null。</summary>
    internal static string? ToFullPath(string path, string? baseDirectory)
    {
        if (path.Length == 0)
        {
            return null;
        }

        try
        {
            return baseDirectory is null ? Path.GetFullPath(path) : Path.GetFullPath(path, baseDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
