using MusicSoftware.Sequencer.AudioTracks;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Views.Platform;

/// <summary>NAudio の AudioFileReader（WAV / MP3 / AIFF、その他は Media Foundation）で読む（Windows 用）。</summary>
internal sealed class AudioFileClipDecoder : IAudioClipDecoder
{
    /// <inheritdoc />
    public string DialogFilter => "音声ファイル|*.wav;*.mp3;*.flac;*.m4a;*.aac;*.wma;*.aiff;*.aif|すべてのファイル|*.*";

    /// <inheritdoc />
    public ISampleProvider Open(string path, out IDisposable owner)
    {
        var reader = new AudioFileReader(path);
        owner = reader;
        return reader;
    }
}
