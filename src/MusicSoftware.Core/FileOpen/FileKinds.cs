namespace MusicSoftware.Core.FileOpen;

/// <summary>
/// アプリで開けるファイルの種類（拡張子）の判定。ダブルクリック・起動引数・ドラッグ＆ドロップで共通に使う。
/// </summary>
public static class FileKinds
{
    /// <summary>シーケンサーの曲ファイルの拡張子</summary>
    public const string ProjectExtension = ".msproj";

    /// <summary>音声ファイルとして受け付ける拡張子（小文字、ドット付き。Windows・Mac で読めるものを合わせた一覧）</summary>
    public static IReadOnlyList<string> AudioExtensions { get; } =
        [".wav", ".mp3", ".flac", ".m4a", ".aac", ".wma", ".aiff", ".aif", ".caf"];

    /// <summary>シーケンサーの曲ファイル（.msproj）か。</summary>
    public static bool IsProject(string? path) => HasExtension(path, ProjectExtension);

    /// <summary>音声ファイルの拡張子か。</summary>
    public static bool IsAudio(string? path) =>
        !string.IsNullOrWhiteSpace(path) && AudioExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static bool HasExtension(string? path, string extension) =>
        !string.IsNullOrWhiteSpace(path) && string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase);
}
