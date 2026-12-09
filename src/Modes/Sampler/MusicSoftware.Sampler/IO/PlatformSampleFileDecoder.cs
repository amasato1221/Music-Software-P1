using MusicSoftware.Audio.Platform;
using MusicSoftware.Sampler.Engine;
using NAudio.Wave;

namespace MusicSoftware.Sampler.IO;

/// <summary>OS ごとの音声ファイルの読み込み（<see cref="IAudioFileReaders"/>）で開いて、全体を読む。</summary>
public sealed class PlatformSampleFileDecoder : ISampleFileDecoder
{
    private readonly IAudioFileReaders _files;

    /// <summary>作成する。</summary>
    public PlatformSampleFileDecoder(IAudioFileReaders files)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <inheritdoc />
    public string DialogFilter => _files.DialogFilter;

    /// <inheritdoc />
    public SampleBuffer Decode(string path)
    {
        using WaveStream stream = _files.OpenForEditing(path);
        return SampleIo.ReadAll(stream.AsSamples());
    }
}
