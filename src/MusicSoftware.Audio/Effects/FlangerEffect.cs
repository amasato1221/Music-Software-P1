namespace MusicSoftware.Audio.Effects;

/// <summary>
/// フランジャー（ごく短い遅延音を揺らしてフィードバックし、うねる効果を出す）。
/// 左右で揺れのタイミングを 90 度ずらす。
/// </summary>
public sealed class FlangerEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "flanger";

    private const float BaseDelayMs = 0.5f;
    private const float MaxDepthMs = 5;

    private float[][] _buffer = Array.Empty<float[]>();
    private int _writeIndex;
    private double _phase;

    /// <summary>作成する。</summary>
    public FlangerEffect()
        : base(Id, "フランジャー",
            new EffectParameter { Key = "rate", Name = "速さ", Min = 0.05f, Max = 5, Default = 0.25f, Unit = "Hz" },
            new EffectParameter { Key = "depth", Name = "深さ", Min = 0, Max = MaxDepthMs, Default = 2, Unit = "ms" },
            new EffectParameter { Key = "feedback", Name = "フィードバック", Min = -90, Max = 90, Default = 50, Unit = "%" },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 50, Unit = "%" })
    {
    }

    /// <inheritdoc />
    public override double TailSeconds => 0.2;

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
        float feedback = Param(2) / 100f;
        float mix = Param(3) / 100f;
        int channels = Channels;
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                int pos = f * channels + ch;
                float dry = samples[pos];

                // 遅延量 = 基本 + 深さ×(0～1 の揺れ)
                double lfo = 0.5 * (1 + Math.Sin(_phase + ch * Math.PI / 2));
                double readPos = _writeIndex - (baseSamples + depthSamples * lfo);
                if (readPos < 0)
                {
                    readPos += length;
                }

                int i0 = (int)readPos;
                int i1 = (i0 + 1) % length;
                float frac = (float)(readPos - i0);
                float wet = _buffer[ch][i0] * (1 - frac) + _buffer[ch][i1] * frac;

                // 遅延線に戻す量を入れて書き込む（発散しないよう -1～1 に収める）
                _buffer[ch][_writeIndex] = Math.Clamp(dry + wet * feedback, -1f, 1f);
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
