using MusicSoftware.Core.Platform;

namespace MusicSoftware.Player.Download;

/// <summary>
/// 取り込みに使う外部ツールの場所。yt-dlp・ffmpeg・Deno はアプリに同梱し（アプリのフォルダ\tools）、
/// yt-dlp だけは自分で更新できるよう %LOCALAPPDATA%\MusicSoftwareP1\tools に写して使う。
/// 実行ファイル名は Windows では「.exe」付き、Mac では拡張子なし。
/// </summary>
/// <param name="BundledYtDlp">同梱の yt-dlp</param>
/// <param name="FfmpegFolder">同梱の ffmpeg があるフォルダ</param>
/// <param name="DenoPath">同梱の deno（YouTube の仕組みに対応するため yt-dlp が使う）</param>
/// <param name="UpdatableYtDlp">更新できる場所に写した yt-dlp</param>
/// <param name="ExecutableExtension">実行ファイルの拡張子（Windows は「.exe」、それ以外は空）</param>
public sealed record YouTubeToolPaths(string BundledYtDlp, string FfmpegFolder, string DenoPath, string UpdatableYtDlp, string ExecutableExtension = ".exe")
{
    /// <summary>同梱ツールを置くフォルダ名</summary>
    public const string ToolsFolderName = "tools";

    /// <summary>ffmpeg の実行ファイル</summary>
    public string FfmpegExe => Path.Combine(FfmpegFolder, "ffmpeg" + ExecutableExtension);

    /// <summary>アプリのフォルダとデータのフォルダから場所を決める（Windows の名前）。</summary>
    /// <param name="appFolder">アプリ本体のフォルダ</param>
    /// <param name="localDataFolder">%LOCALAPPDATA%\MusicSoftwareP1</param>
    public static YouTubeToolPaths FromFolders(string appFolder, string localDataFolder) =>
        FromFolders(appFolder, localDataFolder, OsKind.Windows);

    /// <summary>アプリのフォルダとデータのフォルダから、OS に合った名前で場所を決める。</summary>
    /// <param name="appFolder">アプリ本体のフォルダ（Mac は .app の中の Contents/MacOS）</param>
    /// <param name="localDataFolder">ログ・更新した yt-dlp などを置くフォルダ</param>
    /// <param name="os">動いている OS</param>
    public static YouTubeToolPaths FromFolders(string appFolder, string localDataFolder, OsKind os)
    {
        string ext = os == OsKind.Windows ? ".exe" : string.Empty;
        string tools = Path.Combine(appFolder, ToolsFolderName);
        return new YouTubeToolPaths(
            Path.Combine(tools, "yt-dlp", "yt-dlp" + ext),
            Path.Combine(tools, "ffmpeg"),
            Path.Combine(tools, "deno", "deno" + ext),
            Path.Combine(localDataFolder, ToolsFolderName, "yt-dlp" + ext),
            ext);
    }
}
