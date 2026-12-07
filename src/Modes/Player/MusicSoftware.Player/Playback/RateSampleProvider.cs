using NAudio.Wave;

namespace MusicSoftware.Player.Playback;

/// <summary>
/// 再生速度を変える（線形補間による再サンプリング）。速度を上げると音の高さも上がるため、
/// 高さを保つ場合は SpeedPitchSampleProvider がピッチシフターで打ち消す。
/// </summary>
public sealed class RateSampleProvider : ISampleProvider
{
    /// <summary>内部にためるフレーム数</summary>
    internal const int CapacityFrames = 4096;

    private readonly ISampleProvider _source;
    private readonly int _channels;
    private readonly float[] _buffer;
    private int _count;          // _buffer にたまっているフレーム数
    private double _position;    // _buffer の先頭からの読み出し位置（フレーム、小数あり）
    private double _rate = 1.0;

    /// <summary>作成する。</summary>
    public RateSampleProvider(ISampleProvider source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _channels = source.WaveFormat.Channels;
        _buffer = new float[CapacityFrames * _channels];
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat => _source.WaveFormat;

    /// <summary>速度の倍率（1 = そのまま、2 = 2倍速）。0 以下は設定できない。</summary>
    public double Rate
    {
        get => Volatile.Read(ref _rate);
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            Volatile.Write(ref _rate, value);
        }
    }

    /// <summary>ためているサンプルを捨てる（シーク後や処理の切替時）。</summary>
    public void Reset()
    {
        _count = 0;
        _position = 0;
    }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        double rate = Rate;
        int outFrames = buffer.Length / _channels;
        int written = 0;

        while (written < outFrames)
        {
            int index = (int)_position;
            if (index + 1 >= _count)
            {
                if (Fill())
                {
                    continue;   // 補間に必要な次のフレームを読み込めた
                }

                index = (int)_position;   // 読み終えた分を捨てたので位置が変わる
            }

            if (index >= _count)
            {
                break;      // 元の音が終わった
            }

            int a = index * _channels;
            int o = written * _channels;
            if (index + 1 < _count)
            {
                float frac = (float)(_position - index);
                int b = a + _channels;
                for (int ch = 0; ch < _channels; ch++)
                {
                    buffer[o + ch] = _buffer[a + ch] + (_buffer[b + ch] - _buffer[a + ch]) * frac;
                }
            }
            else
            {
                // 最後のフレーム（次がないので補間しない）
                _buffer.AsSpan(a, _channels).CopyTo(buffer.Slice(o, _channels));
            }

            written++;
            _position += rate;
        }

        return written * _channels;
    }

    /// <summary>読み終えたフレームを捨て、元の音から続きを読む。</summary>
    /// <returns>1フレーム以上読めた場合 true</returns>
    private bool Fill()
    {
        int drop = Math.Min((int)_position, _count);
        if (drop > 0)
        {
            _buffer.AsSpan(drop * _channels, (_count - drop) * _channels).CopyTo(_buffer);
            _count -= drop;
            _position -= drop;
        }

        int free = (CapacityFrames - _count) * _channels;
        int read = _source.Read(_buffer.AsSpan(_count * _channels, free));
        _count += read / _channels;
        return read >= _channels;
    }
}
