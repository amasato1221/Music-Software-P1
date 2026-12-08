using NAudio.Wave;

namespace MusicSoftware.Recorder.Comping;

/// <summary>
/// ループ録音中のクリック（メトロノーム）。小節の頭は高い音、ほかの拍は低い音。止めるまで鳴り続ける。
/// </summary>
public sealed class ClickSampleProvider : ISampleProvider
{
    /// <summary>クリック1回の長さ（秒）</summary>
    public const double ClickSeconds = 0.03;

    private readonly long _beatFrames;
    private readonly int _beatsPerBar;
    private readonly int _clickFrames;
    private readonly float _volume;
    private readonly long? _limitFrames;
    private long _position;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="beatFrames">1拍のフレーム数</param>
    /// <param name="beatsPerBar">1小節の拍数</param>
    /// <param name="limitFrames">ここまで鳴らしたらあとは無音（カウントインだけ鳴らすとき）。null なら止めるまで鳴らす。</param>
    /// <param name="volume">音量（0～1）</param>
    public ClickSampleProvider(int sampleRate, long beatFrames, int beatsPerBar, long? limitFrames = null, float volume = 0.5f)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(beatFrames, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(beatsPerBar, 0);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
        _limitFrames = limitFrames;
        _beatFrames = beatFrames;
        _beatsPerBar = beatsPerBar;
        _clickFrames = (int)Math.Min(beatFrames, (long)(sampleRate * ClickSeconds));
        _volume = Math.Clamp(volume, 0f, 1f);
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <summary>鳴らし始めてからのフレーム数</summary>
    public long Position => Interlocked.Read(ref _position);

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int count = buffer.Length;
        int rate = WaveFormat.SampleRate;
        long position = _position;
        for (int i = 0; i < count; i++)
        {
            long p = position + i;
            long inBeat = p % _beatFrames;
            float value = 0;
            if (inBeat < _clickFrames && (_limitFrames is null || p < _limitFrames))
            {
                bool accent = p / _beatFrames % _beatsPerBar == 0;
                double frequency = accent ? 1500 : 1000;
                double envelope = 1.0 - (inBeat / (double)_clickFrames);
                value = (float)(Math.Sin(2 * Math.PI * frequency * inBeat / rate) * envelope * _volume);
            }

            buffer[i] = value;
        }

        Interlocked.Exchange(ref _position, position + count);
        return count;
    }
}

/// <summary>
/// メモリ上の音を鳴らす。leadInFrames だけ無音のあと、loopFrames ごとに頭へ戻って繰り返す
/// （音が loopFrames より短ければ残りは無音、長ければ途中で頭に戻る）。止めるまで鳴り続ける。
/// テイク・完成版の試聴と、ループ録音中の伴奏に使う。
/// </summary>
public sealed class LoopingBufferProvider : ISampleProvider
{
    private readonly float[] _samples;
    private readonly int _channels;
    private readonly long _leadInFrames;
    private readonly long _loopFrames;
    private long _position;

    /// <summary>作成する。</summary>
    public LoopingBufferProvider(float[] samples, int sampleRate, int channels, long leadInFrames, long loopFrames)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(leadInFrames);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(loopFrames, 0);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
        _samples = samples;
        _channels = channels;
        _leadInFrames = leadInFrames;
        _loopFrames = loopFrames;
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <summary>鳴らし始めてからのフレーム数</summary>
    public long Position => Interlocked.Read(ref _position);

    /// <summary>ループ内の位置（0～1、前置きの無音中は 0）</summary>
    public double LoopRatio
    {
        get
        {
            long p = Position - _leadInFrames;
            return p <= 0 ? 0 : p % _loopFrames / (double)_loopFrames;
        }
    }

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int frames = buffer.Length / _channels;
        long position = _position;
        for (int f = 0; f < frames; f++)
        {
            long p = position + f - _leadInFrames;
            long source = p < 0 ? -1 : p % _loopFrames;
            for (int ch = 0; ch < _channels; ch++)
            {
                long index = source * _channels + ch;
                buffer[(f * _channels) + ch] = source >= 0 && index < _samples.Length ? _samples[index] : 0;
            }
        }

        Interlocked.Exchange(ref _position, position + frames);
        return frames * _channels;
    }
}
