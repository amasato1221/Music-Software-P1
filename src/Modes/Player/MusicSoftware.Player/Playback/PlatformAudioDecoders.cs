using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Platform;
using NAudio.Wave;

namespace MusicSoftware.Player.Playback;

/// <summary>WaveStream を <see cref="IAudioDecoder"/> として使う。</summary>
public sealed class WaveStreamDecoder : IAudioDecoder
{
    private readonly WaveStream _stream;
    private readonly ISampleProvider _samples;

    /// <summary>作成する（stream は Dispose 時に閉じる）。</summary>
    public WaveStreamDecoder(WaveStream stream)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _samples = stream.ToSampleProvider();
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat => _samples.WaveFormat;

    /// <inheritdoc />
    public TimeSpan CurrentTime
    {
        get => _stream.CurrentTime;
        set => _stream.CurrentTime = value;
    }

    /// <inheritdoc />
    public TimeSpan TotalTime => _stream.TotalTime;

    /// <inheritdoc />
    public int Read(Span<float> buffer) => _samples.Read(buffer);

    /// <inheritdoc />
    public void Dispose() => _stream.Dispose();
}

/// <summary>OS ごとの音声ファイルの読み込み（<see cref="IAudioFileReaders"/>）で曲を開く。</summary>
public sealed class PlatformAudioDecoders
{
    private readonly IAudioFileReaders _files;

    /// <summary>作成する。</summary>
    public PlatformAudioDecoders(IAudioFileReaders files)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>再生用に開く。</summary>
    /// <param name="path">ファイル</param>
    public IAudioDecoder Open(string path) => new WaveStreamDecoder(_files.OpenForPlayback(path));

    /// <summary>分離元の曲と分離した WAV を開く（WAV は位置合わせが正確な WaveFileReader、それ以外は再生と同じ）。</summary>
    /// <param name="path">ファイル</param>
    public IAudioDecoder OpenForSeparation(string path) =>
        BasicAudioFileReaders.IsWave(path)
            ? new WaveStreamDecoder(new WaveFileReader(path))
            : Open(path);
}
