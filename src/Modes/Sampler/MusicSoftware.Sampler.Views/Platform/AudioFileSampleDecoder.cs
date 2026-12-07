using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.IO;
using NAudio.Wave;

namespace MusicSoftware.Sampler.Views.Platform;

/// <summary>NAudio の AudioFileReader（WAV / MP3 / AIFF、その他は Media Foundation）で読み込む（Windows 用）。</summary>
internal sealed class AudioFileSampleDecoder : ISampleFileDecoder
{
    /// <inheritdoc />
    public string DialogFilter => "音声ファイル|*.wav;*.mp3;*.flac;*.m4a;*.aac;*.wma;*.aiff;*.aif|すべてのファイル|*.*";

    /// <inheritdoc />
    public SampleBuffer Decode(string path)
    {
        using var reader = new AudioFileReader(path);
        return SampleIo.ReadAll(reader);
    }
}
