using MusicSoftware.Audio.Platform;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Files;

/// <summary>Windows の音声ファイルの読み込み（Media Foundation で MP3・M4A・WMA なども読める）。</summary>
public sealed class WindowsAudioFileReaders : IAudioFileReaders
{
    /// <inheritdoc />
    public string DialogFilter => "音声ファイル|*.wav;*.mp3;*.flac;*.m4a;*.aac;*.wma;*.aiff;*.aif|すべてのファイル|*.*";

    /// <inheritdoc />
    public WaveStream OpenForEditing(string path) => new AudioFileReader(path);

    /// <inheritdoc />
    public WaveStream OpenForPlayback(string path) =>
        BasicAudioFileReaders.IsAiff(path) ? new AiffFileReader(path) : new MediaFoundationReader(path);
}
