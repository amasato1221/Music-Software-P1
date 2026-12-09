using MusicSoftware.Audio.Platform;
using NAudio.Wave;

namespace MusicSoftware.AudioEdit.Audio;

/// <summary>OS ごとの音声ファイルの読み込み（<see cref="IAudioFileReaders"/>）で開いて、全体を読む。</summary>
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
    public AudioClip Decode(string path)
    {
        using WaveStream stream = _files.OpenForEditing(path);
        return AudioClipIo.ReadAll(stream.AsSamples());
    }
}
