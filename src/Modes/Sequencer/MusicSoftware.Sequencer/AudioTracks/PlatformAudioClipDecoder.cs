using MusicSoftware.Audio.Platform;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>OS ごとの音声ファイルの読み込み（<see cref="IAudioFileReaders"/>）で開く。</summary>
public sealed class PlatformAudioClipDecoder : IAudioClipDecoder
{
    private readonly IAudioFileReaders _files;

    /// <summary>作成する。</summary>
    public PlatformAudioClipDecoder(IAudioFileReaders files)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <inheritdoc />
    public string DialogFilter => _files.DialogFilter;

    /// <inheritdoc />
    public ISampleProvider Open(string path, out IDisposable owner)
    {
        WaveStream stream = _files.OpenForEditing(path);
        owner = stream;
        return stream.AsSamples();
    }
}
