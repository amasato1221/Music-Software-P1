using NAudio.Wave;

namespace MusicSoftware.Recorder.Recording;

/// <summary>
/// モニター用のリングバッファ。録音入力（入力スレッド）から書き、共通ミキサー（出力スレッド）から読む。
/// たまりすぎた分は捨てて、遅れが大きくならないようにする。足りないときは無音を返す。
/// </summary>
public sealed class MonitorBuffer : ISampleProvider
{
    private readonly object _lock = new();
    private readonly float[] _ring;
    private readonly int _maxLatencySamples;
    private int _readPos;
    private int _count;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="channels">チャンネル数</param>
    /// <param name="maxLatencyMs">これ以上たまったら古い分を捨てる（ms）</param>
    public MonitorBuffer(int sampleRate, int channels, int maxLatencyMs = 100)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxLatencyMs, 0);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
        _maxLatencySamples = Math.Max(channels, sampleRate * maxLatencyMs / 1000 * channels);
        _ring = new float[sampleRate * channels];  // 1秒分
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <summary>たまっているサンプル数</summary>
    public int BufferedSamples
    {
        get
        {
            lock (_lock)
            {
                return _count;
            }
        }
    }

    /// <summary>入力のサンプルを書く。</summary>
    public void Write(ReadOnlySpan<float> samples)
    {
        lock (_lock)
        {
            foreach (float s in samples)
            {
                int writePos = (_readPos + _count) % _ring.Length;
                _ring[writePos] = s;
                if (_count == _ring.Length)
                {
                    // いっぱいなら一番古いものを捨てる
                    _readPos = (_readPos + 1) % _ring.Length;
                }
                else
                {
                    _count++;
                }
            }

            int channels = WaveFormat.Channels;
            int excess = _count - _maxLatencySamples;
            if (excess > 0)
            {
                excess -= excess % channels;
                _readPos = (_readPos + excess) % _ring.Length;
                _count -= excess;
            }
        }
    }

    /// <summary>読む。足りない分は無音で埋め、常に要求された数を返す（ミキサーから外れないように）。</summary>
    public int Read(Span<float> buffer)
    {
        lock (_lock)
        {
            int n = Math.Min(_count, buffer.Length);
            for (int i = 0; i < n; i++)
            {
                buffer[i] = _ring[_readPos];
                _readPos = (_readPos + 1) % _ring.Length;
            }

            _count -= n;
            buffer[n..].Clear();
            return buffer.Length;
        }
    }

    /// <summary>たまっている分を捨てる。</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _readPos = 0;
            _count = 0;
        }
    }
}
