namespace MusicSoftware.Player;

/// <summary>再生できるファイル形式。</summary>
public static class SupportedFormats
{
    /// <summary>対応する拡張子（小文字、ドット付き）</summary>
    public static IReadOnlyList<string> Extensions { get; } =
        [".mp3", ".wav", ".flac", ".aac", ".m4a", ".wma", ".aiff", ".aif"];

    /// <summary>プレイリストファイルの拡張子</summary>
    public static IReadOnlyList<string> PlaylistExtensions { get; } = [".m3u", ".m3u8"];

    /// <summary>ファイルを開く画面の絞り込み</summary>
    public static string AudioFilter { get; } =
        "音楽ファイル|" + string.Join(";", Extensions.Select(e => "*" + e)) + "|すべてのファイル|*.*";

    /// <summary>プレイリストを開く・保存する画面の絞り込み</summary>
    public static string PlaylistFilter { get; } = "プレイリスト（M3U8）|*.m3u8|プレイリスト（M3U）|*.m3u";

    /// <summary>再生できる拡張子か。</summary>
    public static bool IsAudio(string? path) => HasExtension(path, Extensions);

    /// <summary>プレイリストファイルか。</summary>
    public static bool IsPlaylist(string? path) => HasExtension(path, PlaylistExtensions);

    private static bool HasExtension(string? path, IReadOnlyList<string> list)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string ext = System.IO.Path.GetExtension(path);
        return list.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }
}
