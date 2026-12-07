namespace MusicSoftware.Recorder.Effects;

/// <summary>コーラス（少しずつ揺れる遅延音を重ねて厚みを出す）。左右で揺れのタイミングをずらす。</summary>
public sealed class ChorusEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "chorus";

    private const float BaseDelayMs = 15;
    private const float MaxDepthMs = 10;

    private float[][] _buffer = Array.Empty<float[]>();
    private int _writeIndex;
    private double _phase;

    /// <summary>作成する。</summary>
    public ChorusEffect()
        : base(Id, "コーラス",
            new EffectParameter { Key = "rate", Name = "速さ", Min = 0.1f, Max = 5, Default = 1, Unit = "Hz" },
            new EffectParameter { Key = "depth", Name = "深さ", Min = 0, Max = MaxDepthMs, Default = 3, Unit = "ms" },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 50, Unit = "%" })
    {
    }

    /// <inheritdoc />
    public override double TailSeconds => (BaseDelayMs + MaxDepthMs) / 1000.0;

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (float[] b in _buffer)
        {
            Array.Clear(b);
        }

        _writeIndex = 0;
        _phase = 0;
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        int length = (int)((BaseDelayMs + MaxDepthMs) / 1000 * SampleRate) + 3;
        _buffer = new float[Channels][];
        for (int ch = 0; ch < Channels; ch++)
        {
            _buffer[ch] = new float[length];
        }

        _writeIndex = 0;
        _phase = 0;
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        int length = _buffer[0].Length;
        double phaseStep = 2 * Math.PI * Param(0) / SampleRate;
        double depthSamples = Param(1) / 1000.0 * SampleRate;
        double baseSamples = BaseDelayMs / 1000.0 * SampleRate;
        float mix = Param(2) / 100f;
        int channels = Channels;
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                int pos = f * channels + ch;
                float dry = samples[pos];
                _buffer[ch][_writeIndex] = dry;

                // 遅延量 = 基本 + 深さ×(0～1 の揺れ)。チャンネルごとに 90 度ずらす
                double lfo = 0.5 * (1 + Math.Sin(_phase + ch * Math.PI / 2));
                double delay = baseSamples + depthSamples * lfo;
                double readPos = _writeIndex - delay;
                if (readPos < 0)
                {
                    readPos += length;
                }

                int i0 = (int)readPos;
                int i1 = (i0 + 1) % length;
                float frac = (float)(readPos - i0);
                float wet = _buffer[ch][i0] * (1 - frac) + _buffer[ch][i1] * frac;
                samples[pos] = Blend(dry, wet, mix);
            }

            _writeIndex = (_writeIndex + 1) % length;
            _phase += phaseStep;
            if (_phase >= 2 * Math.PI)
            {
                _phase -= 2 * Math.PI;
            }
        }
    }
}
