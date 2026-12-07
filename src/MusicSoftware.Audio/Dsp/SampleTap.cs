using NAudio.Wave;

namespace MusicSoftware.Audio.Dsp;

/// <summary>
/// 音声を素通ししながら、モノラルに混ぜたサンプルを一定数ずつ取り出す（スペクトラム表示などに使う）。
/// </summary>
public sealed class SampleTap : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly float[] _buffer;
    private int _filled;

    /// <summary>作成する。</summary>
    /// <param name="source">入力の音声</param>
    /// <param name="blockSize">1回に通知するサンプル数（フレーム数）</param>
    public SampleTap(ISampleProvider source, int blockSize)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        if (blockSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(blockSize));
        }

        _buffer = new float[blockSize];
    }

    /// <summary>blockSize 分のモノラルサンプルがたまるたびに発生する（音声スレッドから呼ばれる。配列は毎回新しいもの）。</summary>
    public event EventHandler<float[]>? BlockReady;

    /// <inheritdoc />
    public WaveFormat WaveFormat => _source.WaveFormat;

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int read = _source.Read(buffer);
        int channels = WaveFormat.Channels;

        for (int i = 0; i + channels <= read; i += channels)
        {
            float sum = 0;
            for (int ch = 0; ch < channels; ch++)
            {
                sum += buffer[i + ch];
            }

            _buffer[_filled++] = sum / channels;
            if (_filled == _buffer.Length)
            {
                BlockReady?.Invoke(this, (float[])_buffer.Clone());
                _filled = 0;
            }
        }

        return read;
    }
}
