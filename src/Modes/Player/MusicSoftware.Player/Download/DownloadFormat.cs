namespace MusicSoftware.Player.Download;

/// <summary>取り込む形式</summary>
public enum DownloadFormat
{
    /// <summary>音声（M4A）。変換が少なく音が良い。</summary>
    AudioM4a,

    /// <summary>音声（MP3）。ほかの機器でも再生しやすい。</summary>
    AudioMp3,

    /// <summary>動画（MP4）。保存だけで、プレイヤーには追加しない。</summary>
    VideoMp4,
}

/// <summary>取り込む形式の表示名など。</summary>
public static class DownloadFormats
{
    /// <summary>選択肢の並び</summary>
    public static IReadOnlyList<DownloadFormat> All { get; } = [DownloadFormat.AudioM4a, DownloadFormat.AudioMp3, DownloadFormat.VideoMp4];

    /// <summary>音声か（保存後にプレイリストへ追加する）</summary>
    public static bool IsAudio(this DownloadFormat format) => format != DownloadFormat.VideoMp4;

    /// <summary>画面に出す名前</summary>
    public static string DisplayName(this DownloadFormat format) => format switch
    {
        DownloadFormat.AudioM4a => "音声（M4A）",
        DownloadFormat.AudioMp3 => "音声（MP3）",
        DownloadFormat.VideoMp4 => "動画（MP4）",
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };
}
