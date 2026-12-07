using MusicSoftware.Sampler.Engine;

namespace MusicSoftware.Sampler.Recording;

/// <summary>
/// 録音デバイスからの入力をメモリにためて、サンプラーの音にする。
/// Append は音声スレッドから、それ以外は UI スレッドから呼ばれるため、ロックで守る。
/// 長さの上限（<see cref="SampleBuffer.MaxSeconds"/>）に達したら、それ以上はためない。
/// </summary>
public sealed class SampleRecorder
{
    private readonly object _lock = new();
    private readonly List<float> _samples = new();
    private int _channels = 1;
    private int _sampleRate = SampleBuffer.SampleRate;
    private long _limit;

    /// <summary>録音中か</summary>
    public bool IsRecording { get; private set; }

    /// <summary>上限に達して、ためるのをやめたか</summary>
    public bool IsFull { get; private set; }

    /// <summary>録音した長さ</summary>
    public TimeSpan Elapsed
    {
        get
        {
            lock (_lock)
            {
                return TimeSpan.FromSeconds((double)_samples.Count / _channels / _sampleRate);
            }
        }
    }

    /// <summary>録音を始める（前の内容は捨てる）。</summary>
    /// <param name="channels">入力のチャンネル数</param>
    /// <param name="sampleRate">入力のサンプリング周波数</param>
    public void Start(int channels, int sampleRate)
    {
        lock (_lock)
        {
            _channels = Math.Max(1, channels);
            _sampleRate = Math.Max(1, sampleRate);
            _limit = (long)SampleBuffer.MaxSeconds * _sampleRate * _channels;
            _samples.Clear();
            IsFull = false;
            IsRecording = true;
        }
    }

    /// <summary>入力を足す。録音中でなければ何もしない。上限に達したら true を返す（初めて達したときだけ）。</summary>
    public bool Append(ReadOnlySpan<float> samples)
    {
        lock (_lock)
        {
            if (!IsRecording || IsFull)
            {
                return false;
            }

            int room = (int)Math.Min(samples.Length, _limit - _samples.Count);
            _samples.AddRange(samples[..room]);
            if (_samples.Count >= _limit)
            {
                IsFull = true;
                return true;
            }

            return false;
        }
    }

    /// <summary>録音を終えて音にする。何も録れていなければ null。</summary>
    public SampleBuffer? Stop()
    {
        lock (_lock)
        {
            IsRecording = false;
            if (_samples.Count < _channels)
            {
                _samples.Clear();
                return null;
            }

            SampleBuffer buffer = SampleBuffer.FromInterleaved(_samples.ToArray(), _channels, _sampleRate);
            _samples.Clear();
            return buffer;
        }
    }
}
