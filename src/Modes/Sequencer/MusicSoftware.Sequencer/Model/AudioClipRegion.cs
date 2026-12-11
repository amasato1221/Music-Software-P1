namespace MusicSoftware.Sequencer.Model;

/// <summary>トラックの種類。</summary>
public enum TrackKind
{
    /// <summary>ノート（MIDI）を楽器で鳴らすトラック</summary>
    Midi,

    /// <summary>音声ファイル（クリップ）をそのまま鳴らすトラック</summary>
    Audio,
}

/// <summary>
/// 音声トラックに置いた音声ファイル1つ（クリップ）。音声はテンポを変えても伸び縮みしない。
/// 置く位置はティックで持つので、テンポを変えると小節に対する位置は保たれ、終わりの位置（ティック）が変わる。
/// 編集の対象を参照で区別するためクラスにしている。
/// </summary>
public sealed class AudioClipRegion
{
    /// <summary>空のクリップを作る（JSON 読み込み用）。</summary>
    public AudioClipRegion()
    {
    }

    /// <summary>値を指定して作る。</summary>
    /// <param name="filePath">音声ファイルの場所（絶対パス）</param>
    /// <param name="startTick">置く位置（ティック）</param>
    /// <param name="durationSeconds">長さ（秒）</param>
    /// <param name="name">表示名（null ならファイル名）</param>
    public AudioClipRegion(string filePath, long startTick, double durationSeconds, string? name = null)
    {
        FilePath = filePath;
        StartTick = startTick;
        DurationSeconds = durationSeconds;
        Name = name ?? Path.GetFileNameWithoutExtension(filePath);
    }

    /// <summary>音声ファイルの場所（絶対パス。ファイルはコピーせず、そのまま参照する）</summary>
    public string FilePath { get; set; } = "";

    /// <summary>
    /// 曲ファイル（.msproj）のフォルダから見た音声ファイルの場所（区切りは「/」）。保存のときに求め直す。
    /// 別の PC・Mac へ曲ファイルを移したとき、絶対パスで見つからなければこれで探す（<see cref="AudioTracks.ClipFileLocator"/>）。
    /// 未保存・別のドライブなど、相対で表せないときは null
    /// </summary>
    public string? RelativePath { get; set; }

    /// <summary>表示名</summary>
    public string Name { get; set; } = "";

    /// <summary>置く位置（ティック、0以上）</summary>
    public long StartTick { get; set; }

    /// <summary>長さ（秒）。読み込んだときにファイルの実際の長さに合わせ直す</summary>
    public double DurationSeconds { get; set; }

    /// <summary>複製する。</summary>
    public AudioClipRegion Clone() => new(FilePath, StartTick, DurationSeconds, Name) { RelativePath = RelativePath };
}
