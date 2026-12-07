namespace MusicSoftware.Sequencer.Engine;

/// <summary>メトロノームのクリック音（減衰するサイン波）。音声スレッドで使うため new しない。</summary>
internal sealed class MetronomeClick
{
    /// <summary>小節の頭の音の高さ (Hz)</summary>
    public const double AccentFrequency = 1600;

    /// <summary>拍の音の高さ (Hz)</summary>
    public const double BeatFrequency = 1000;

    /// <summary>クリックの長さ（秒）</summary>
    public const double LengthSeconds = 0.04;

    private readonly int _sampleRate;
    private double _phase;
    private double _frequency;
    private int _remaining;
    private int _length;
    private float _gain;

    public MetronomeClick(int sampleRate)
    {
        _sampleRate = sampleRate;
    }

    /// <summary>音量（0～1）</summary>
    public float Volume { get; set; } = 0.5f;

    /// <summary>鳴っているか</summary>
    public bool IsSounding => _remaining > 0;

    /// <summary>クリックを鳴らし始める。</summary>
    /// <param name="accent">小節の頭なら true</param>
    public void Trigger(bool accent)
    {
        _frequency = accent ? AccentFrequency : BeatFrequency;
        _gain = accent ? 1f : 0.7f;
        _length = (int)(LengthSeconds * _sampleRate);
        _remaining = _length;
        _phase = 0;
    }

    /// <summary>ステレオのバッファにクリック音を足す。</summary>
    public void MixInto(Span<float> stereo)
    {
        int frames = stereo.Length / 2;
        for (int i = 0; i < frames && _remaining > 0; i++)
        {
            double env = (double)_remaining / _length;
            float s = (float)(Math.Sin(_phase) * env * env) * _gain * Volume;
            stereo[i * 2] += s;
            stereo[(i * 2) + 1] += s;
            _phase += 2 * Math.PI * _frequency / _sampleRate;
            _remaining--;
        }
    }

    /// <summary>止める。</summary>
    public void Reset() => _remaining = 0;
}
