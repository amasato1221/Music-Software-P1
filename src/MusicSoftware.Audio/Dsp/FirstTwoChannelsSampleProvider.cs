using NAudio.Wave;

namespace MusicSoftware.Audio.Dsp;

/// <summary>
/// 3チャンネル以上の音から最初の2チャンネル（左・右）だけを取り出す。
/// プレイヤーの再生とパート分離で共用する（もとは PlaybackEngine の中にあったもの）。
/// </summary>
public sealed class FirstTwoChannelsSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _channels;
    private float[] _buffer = Array.Empty<float>();

    /// <summary>作成する。</summary>
    /// <param name="source">元の音（3チャンネル以上を想定）</param>
    public FirstTwoChannelsSampleProvider(ISampleProvider source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _channels = source.WaveFormat.Channels;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int frames = buffer.Length / 2;
        int needed = frames * _channels;
        if (_buffer.Length < needed)
        {
            _buffer = new float[needed];
        }

        int read = _source.Read(_buffer.AsSpan(0, needed));
        int readFrames = read / _channels;
        for (int f = 0; f < readFrames; f++)
        {
            buffer[f * 2] = _buffer[f * _channels];
            buffer[f * 2 + 1] = _buffer[f * _channels + 1];
        }

        return readFrames * 2;
    }
}
