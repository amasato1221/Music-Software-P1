using MusicSoftware.AudioEdit.Audio;
using NAudio.Wave;

namespace MusicSoftware.AudioEdit.Views.Platform;

/// <summary>NAudio の AudioFileReader（WAV / MP3 / AIFF、その他は Media Foundation）で読み込む（Windows 用）。</summary>
internal sealed class AudioFileClipDecoder : IAudioClipDecoder
{
    /// <inheritdoc />
    public string DialogFilter => "音声ファイル|*.wav;*.mp3;*.flac;*.m4a;*.aac;*.wma;*.aiff;*.aif|すべてのファイル|*.*";

    /// <inheritdoc />
    public AudioClip Decode(string path)
    {
        using var reader = new AudioFileReader(path);
        return AudioClipIo.ReadAll(reader);
    }
}
