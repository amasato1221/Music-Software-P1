namespace MusicSoftware.Player.Download;

/// <summary>
/// 取り込みに使う外部ツールの場所。yt-dlp・ffmpeg・Deno はアプリに同梱し（アプリのフォルダ\tools）、
/// yt-dlp だけは自分で更新できるよう %LOCALAPPDATA%\MusicSoftwareP1\tools に写して使う。
/// </summary>
/// <param name="BundledYtDlp">同梱の yt-dlp.exe</param>
/// <param name="FfmpegFolder">同梱の ffmpeg.exe があるフォルダ</param>
/// <param name="DenoPath">同梱の deno.exe（YouTube の仕組みに対応するため yt-dlp が使う）</param>
/// <param name="UpdatableYtDlp">更新できる場所に写した yt-dlp.exe</param>
public sealed record YouTubeToolPaths(string BundledYtDlp, string FfmpegFolder, string DenoPath, string UpdatableYtDlp)
{
    /// <summary>同梱ツールを置くフォルダ名</summary>
    public const string ToolsFolderName = "tools";

    /// <summary>ffmpeg.exe</summary>
    public string FfmpegExe => Path.Combine(FfmpegFolder, "ffmpeg.exe");

    /// <summary>アプリのフォルダとデータのフォルダから場所を決める。</summary>
    /// <param name="appFolder">アプリ本体のフォルダ</param>
    /// <param name="localDataFolder">%LOCALAPPDATA%\MusicSoftwareP1</param>
    public static YouTubeToolPaths FromFolders(string appFolder, string localDataFolder)
    {
        string tools = Path.Combine(appFolder, ToolsFolderName);
        return new YouTubeToolPaths(
            Path.Combine(tools, "yt-dlp", "yt-dlp.exe"),
            Path.Combine(tools, "ffmpeg"),
            Path.Combine(tools, "deno", "deno.exe"),
            Path.Combine(localDataFolder, ToolsFolderName, "yt-dlp.exe"));
    }
}
