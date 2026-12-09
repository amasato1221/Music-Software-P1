using NAudio.Wave;

namespace MusicSoftware.Audio.Platform;

/// <summary>
/// 音声ファイル（WAV・MP3・M4A など）を開く。読める形式が OS で違うため、OS ごとに実装を用意する。
/// 返す WaveStream は呼び出し側が Dispose する。
/// </summary>
public interface IAudioFileReaders
{
    /// <summary>ファイルを開くダイアログの絞り込み（例: "音声ファイル|*.wav;*.mp3|すべてのファイル|*.*"）</summary>
    string DialogFilter { get; }

    /// <summary>
    /// 編集・取り込み用に開く（全体を読む・長さを調べる用途。Windows では NAudio の AudioFileReader と同じ動き）。
    /// </summary>
    /// <param name="path">ファイル</param>
    WaveStream OpenForEditing(string path);

    /// <summary>
    /// 再生用に開く（少しずつ読む・位置を動かす用途。Windows では Media Foundation で読む）。
    /// </summary>
    /// <param name="path">ファイル</param>
    WaveStream OpenForPlayback(string path);
}

/// <summary>
/// どの OS でも読める WAV と AIFF だけを開く実装（自動テストと、OS の機能が使えないときの既定）。
/// </summary>
public class BasicAudioFileReaders : IAudioFileReaders
{
    /// <summary>共通のインスタンス</summary>
    public static BasicAudioFileReaders Instance { get; } = new();

    /// <inheritdoc />
    public virtual string DialogFilter => "音声ファイル|*.wav;*.aiff;*.aif|すべてのファイル|*.*";

    /// <inheritdoc />
    public WaveStream OpenForEditing(string path) => Open(path);

    /// <inheritdoc />
    public WaveStream OpenForPlayback(string path) => Open(path);

    /// <summary>拡張子が AIFF（.aif / .aiff）か</summary>
    /// <param name="path">ファイル</param>
    public static bool IsAiff(string path)
    {
        string ext = Path.GetExtension(path);
        return ext.Equals(".aiff", StringComparison.OrdinalIgnoreCase) || ext.Equals(".aif", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>拡張子が WAV か</summary>
    /// <param name="path">ファイル</param>
    public static bool IsWave(string path) => Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 開く。AIFF は AiffFileReader、それ以外は WAV として開く。
    /// 派生クラスは WAV・AIFF 以外の形式を読めるようにするため置き換える。
    /// </summary>
    /// <param name="path">ファイル</param>
    protected virtual WaveStream Open(string path) =>
        IsAiff(path) ? new AiffFileReader(path) : new WaveFileReader(path);
}
