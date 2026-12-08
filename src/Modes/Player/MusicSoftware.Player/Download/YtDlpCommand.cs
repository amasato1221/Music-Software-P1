namespace MusicSoftware.Player.Download;

/// <summary>
/// yt-dlp に渡す引数を作る。出力は決まった印（MSP-…）付きの行にして、YtDlpOutput で読む。
/// </summary>
public static class YtDlpCommand
{
    /// <summary>ダウンロードの進み具合の行の印</summary>
    public const string ProgressMark = "MSP-PROGRESS";

    /// <summary>変換・結合中の行の印</summary>
    public const string PostProcessMark = "MSP-PP";

    /// <summary>保存したファイルの行の印</summary>
    public const string FileMark = "MSP-FILE";

    /// <summary>保存するファイル名（タイトルは150バイトまで。ID を付けて途中のファイルを見分けられるようにする）</summary>
    public const string OutputTemplate = "%(title).150B [%(id)s].%(ext)s";

    /// <summary>ダウンロードの引数を作る。</summary>
    /// <param name="url">YouTubeUrl でそろえたリンク</param>
    /// <param name="format">取り込む形式</param>
    /// <param name="outputFolder">保存先のフォルダ</param>
    /// <param name="tools">ffmpeg と Deno の場所</param>
    public static IReadOnlyList<string> Download(string url, DownloadFormat format, string outputFolder, YouTubeToolPaths tools)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFolder);
        ArgumentNullException.ThrowIfNull(tools);

        var args = new List<string>
        {
            "--ignore-config",          // 利用者の yt-dlp 設定ファイルに左右されないようにする
            "--no-playlist",            // 再生リスト付きのリンクでも1本だけ
            "--newline",
            "--color", "never",
            "--encoding", "utf-8",
            "--windows-filenames",
            "--progress",
            "--progress-template", $"download:{ProgressMark} %(progress.downloaded_bytes)s %(progress.total_bytes)s %(progress.total_bytes_estimate)s",
            "--progress-template", $"postprocess:{PostProcessMark} %(progress.postprocessor)s",
            "--print", $"after_move:{FileMark} %(filepath)s",
            "--ffmpeg-location", tools.FfmpegFolder,
            "--js-runtimes", $"deno:{tools.DenoPath}",
            "-o", Path.Combine(outputFolder, OutputTemplate),
        };

        switch (format)
        {
            case DownloadFormat.AudioM4a:
                args.AddRange(["-f", "bestaudio[ext=m4a]/bestaudio", "-x", "--audio-format", "m4a", "--embed-metadata"]);
                break;
            case DownloadFormat.AudioMp3:
                args.AddRange(["-f", "bestaudio", "-x", "--audio-format", "mp3", "--audio-quality", "0", "--embed-metadata"]);
                break;
            case DownloadFormat.VideoMp4:
                args.AddRange(["-f", "bv*[ext=mp4]+ba[ext=m4a]/b[ext=mp4]/bv*+ba/b", "--merge-output-format", "mp4", "--embed-metadata"]);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }

        args.Add("--");   // リンクが「-」で始まっても引数と取り違えないようにする
        args.Add(url);
        return args;
    }

    /// <summary>版数を調べる引数</summary>
    public static IReadOnlyList<string> Version() => ["--version"];

    /// <summary>自分自身を最新版に更新する引数</summary>
    public static IReadOnlyList<string> Update() => ["--ignore-config", "--update"];
}
