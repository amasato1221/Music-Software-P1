namespace MusicSoftware.Player.Download;

/// <summary>YouTube 取り込みの設定（区画 "player.youtube"）。</summary>
public sealed class YouTubeImportSettings
{
    /// <summary>保存先（null なら既定のフォルダ）</summary>
    public string? SaveFolder { get; set; }

    /// <summary>前回選んだ形式</summary>
    public DownloadFormat Format { get; set; } = DownloadFormat.AudioM4a;

    /// <summary>注意事項に同意したか</summary>
    public bool ConsentAccepted { get; set; }

    /// <summary>yt-dlp の更新を最後に確かめた時刻</summary>
    public DateTimeOffset? LastUpdateCheck { get; set; }
}
