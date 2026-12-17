using MusicSoftware.Audio.Platform;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Files;

/// <summary>
/// Windows の音声ファイルの読み込み（Media Foundation で MP3・M4A・WMA なども読める）。
/// MP3・M4A などは小数（32 ビット float）で読む。初期設定の 16 ビット整数だと、音量の大きい曲で
/// 0dB を超える部分が読み込みの時点で切れて音が割れるため（Issue #246）。下げるのは出口のリミッターが行う。
/// </summary>
public sealed class WindowsAudioFileReaders : IAudioFileReaders
{
    /// <inheritdoc />
    public string DialogFilter => "音声ファイル|*.wav;*.mp3;*.flac;*.m4a;*.aac;*.wma;*.aiff;*.aif|すべてのファイル|*.*";

    /// <summary>
    /// 編集・素材用に開く。WAV・AIFF・MP3 は今までどおり AudioFileReader で開く
    /// （MP3 は読み込み方を変えると先頭の位置がずれ、保存済みの曲のクリップの位置が変わるおそれがあるため変えない）。
    /// それ以外（M4A・AAC・WMA・FLAC など）は AudioFileReader の中でも Media Foundation で読んでいたので、
    /// 同じ読み込みを小数で出す設定にする（位置は変わらない）。
    /// </summary>
    public WaveStream OpenForEditing(string path) =>
        KeepsAudioFileReader(path)
            ? new AudioFileReader(path)
            : new MediaFoundationReader(path, FloatOutput());

    /// <inheritdoc />
    public WaveStream OpenForPlayback(string path) =>
        BasicAudioFileReaders.IsAiff(path) ? new AiffFileReader(path) : new MediaFoundationReader(path, FloatOutput());

    /// <summary>編集用に AudioFileReader のまま開く形式か（WAV・AIFF・MP3）</summary>
    internal static bool KeepsAudioFileReader(string path) =>
        BasicAudioFileReaders.IsWave(path)
        || BasicAudioFileReaders.IsAiff(path)
        || Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase);

    /// <summary>Media Foundation に小数（float）で出してもらう設定（開くたびに新しく作る）</summary>
    internal static MediaFoundationReader.MediaFoundationReaderSettings FloatOutput() => new() { RequestFloatOutput = true };
}
