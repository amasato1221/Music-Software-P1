using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Player.Services;

namespace MusicSoftware.Player.Playback;

/// <summary>曲を最後まで読んで波形を作る（裏のスレッドで動く）。</summary>
public sealed class DecoderWaveformLoader : IWaveformLoader
{
    private readonly Func<string, IAudioDecoder> _open;

    /// <summary>作成する。</summary>
    /// <param name="open">曲を開く関数</param>
    public DecoderWaveformLoader(Func<string, IAudioDecoder> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
    }

    /// <inheritdoc />
    public float[] Load(string path, int points, CancellationToken cancellationToken)
    {
        using IAudioDecoder decoder = _open(path);
        int channels = decoder.WaveFormat.Channels;
        long totalFrames = (long)(decoder.TotalTime.TotalSeconds * decoder.WaveFormat.SampleRate);
        if (totalFrames < 1)
        {
            return Array.Empty<float>();
        }

        var builder = new WaveformPeakBuilder(totalFrames, points);
        var buffer = new float[16384 * channels];
        int read;
        while ((read = decoder.Read(buffer)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            builder.Add(buffer.AsSpan(0, read), channels);
        }

        return builder.Build();
    }
}
