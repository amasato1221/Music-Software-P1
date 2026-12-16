using MusicSoftware.Audio.Dsp;
using MusicSoftware.Player.Playback;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace MusicSoftware.Player.Separation;

/// <summary>
/// デコーダーなどの音を、モデルが受け取る形（決まったサンプリング周波数のステレオ、左右別）にする。
/// モノラルは左右に同じ音、3ch 以上は最初の2ch を使い、周波数が違えば変換する。
/// </summary>
public sealed class SampleProviderStereoSource : IStereoSource
{
    private readonly ISampleProvider _stereo;
    private float[] _buffer = Array.Empty<float>();

    /// <summary>作成する。</summary>
    /// <param name="source">元の音（float）</param>
    /// <param name="sampleRate">モデルのサンプリング周波数</param>
    public SampleProviderStereoSource(ISampleProvider source, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);

        int channels = source.WaveFormat.Channels;
        ISampleProvider stereo = channels switch
        {
            1 => new MonoToStereoSampleProvider(source),
            2 => source,
            _ => new PlaybackEngine.FirstTwoChannels(source),
        };
        if (stereo.WaveFormat.SampleRate != sampleRate)
        {
            // 高音が削れないよう高音質の変換を使う（Issue #129）
            stereo = new HighQualityResampler(stereo, sampleRate);
        }

        _stereo = stereo;
    }

    /// <inheritdoc />
    public int Read(Span<float> left, Span<float> right)
    {
        int frames = Math.Min(left.Length, right.Length);
        int needed = frames * 2;
        if (_buffer.Length < needed)
        {
            _buffer = new float[needed];
        }

        int read = _stereo.Read(_buffer.AsSpan(0, needed)) / 2;
        for (int f = 0; f < read; f++)
        {
            left[f] = _buffer[f * 2];
            right[f] = _buffer[f * 2 + 1];
        }

        return read;
    }
}
