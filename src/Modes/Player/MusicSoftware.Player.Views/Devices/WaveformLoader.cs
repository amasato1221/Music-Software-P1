using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Services;

namespace MusicSoftware.Player.Views.Devices;

/// <summary>曲を最後まで読んで波形を作る（裏のスレッドで動く）。</summary>
public sealed class WaveformLoader : IWaveformLoader
{
    /// <inheritdoc />
    public float[] Load(string path, int points, CancellationToken cancellationToken)
    {
        using IAudioDecoder decoder = AudioDecoders.Open(path);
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
