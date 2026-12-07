using System.IO;
using MusicSoftware.Player.Playback;
using NAudio.Wave;

namespace MusicSoftware.Player.Views.Devices;

/// <summary>NAudio の WaveStream（MediaFoundationReader・AiffFileReader）を IAudioDecoder にする。</summary>
public sealed class WaveStreamDecoder : IAudioDecoder
{
    private readonly WaveStream _stream;
    private readonly ISampleProvider _samples;

    /// <summary>作成する。</summary>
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

/// <summary>ファイルの種類に合わせてデコーダーを開く。</summary>
public static class AudioDecoders
{
    /// <summary>
    /// 開く。AIFF は NAudio の AiffFileReader、それ以外（MP3/WAV/FLAC/AAC/M4A/WMA）は Windows の Media Foundation を使う。
    /// </summary>
    public static IAudioDecoder Open(string path)
    {
        string ext = Path.GetExtension(path);
        WaveStream stream = ext.Equals(".aiff", StringComparison.OrdinalIgnoreCase) || ext.Equals(".aif", StringComparison.OrdinalIgnoreCase)
            ? new AiffFileReader(path)
            : new MediaFoundationReader(path);
        return new WaveStreamDecoder(stream);
    }
}
