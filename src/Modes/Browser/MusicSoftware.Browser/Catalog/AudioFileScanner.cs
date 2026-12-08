namespace MusicSoftware.Browser.Catalog;

/// <summary>見つけた音声ファイル1つ分。</summary>
/// <param name="FullPath">場所</param>
/// <param name="Size">大きさ（バイト）</param>
/// <param name="ModifiedTicks">更新日時（UTC の Ticks）</param>
public sealed record AudioFileEntry(string FullPath, long Size, long ModifiedTicks);

/// <summary>フォルダを調べた結果。</summary>
/// <param name="Files">見つけた音声ファイル</param>
/// <param name="Truncated">上限に達して途中でやめたか</param>
public sealed record AudioFileScanResult(IReadOnlyList<AudioFileEntry> Files, bool Truncated);

/// <summary>
/// フォルダの中（下のフォルダも含む）から音声ファイルを探す。読めないフォルダ・隠しファイルは飛ばす。
/// </summary>
public static class AudioFileScanner
{
    /// <summary>1つのフォルダで探すファイル数の上限</summary>
    public const int MaxFiles = 5000;

    /// <summary>下のフォルダをたどる深さの上限</summary>
    public const int MaxDepth = 8;

    /// <summary>対象の拡張子（プレイヤー・サンプラーで読める形式）</summary>
    public static IReadOnlyList<string> Extensions { get; } = new[] { ".wav", ".mp3", ".flac", ".m4a", ".aif", ".aiff", ".wma" };

    /// <summary>対象の音声ファイルか（拡張子で判定、大文字・小文字は区別しない）。</summary>
    public static bool IsAudioFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string extension = Path.GetExtension(path);
        return Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>探す。フォルダがなければ空の結果を返す。</summary>
    /// <param name="folder">フォルダ</param>
    /// <param name="maxFiles">上限（確認用に変えられる）</param>
    /// <param name="cancellationToken">中止</param>
    public static AudioFileScanResult Scan(string folder, int maxFiles = MaxFiles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var files = new List<AudioFileEntry>();
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return new AudioFileScanResult(files, false);
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = MaxDepth,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };

        foreach (string path in Directory.EnumerateFiles(folder, "*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsAudioFile(path))
            {
                continue;
            }

            if (files.Count >= maxFiles)
            {
                return new AudioFileScanResult(files, true);
            }

            var info = new FileInfo(path);
            files.Add(new AudioFileEntry(info.FullName, info.Length, info.LastWriteTimeUtc.Ticks));
        }

        return new AudioFileScanResult(files, false);
    }
}
