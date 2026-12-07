namespace MusicSoftware.Recorder.Effects;

/// <summary>
/// ディレイ（やまびこ）。初期値：350ms、フィードバック 35%、ミックス 30%（詳細設計書 7.3）。
/// </summary>
public sealed class DelayEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "delay";

    /// <summary>遅延時間の最大値（ms）</summary>
    public const float MaxDelayMs = 2000;

    private float[][] _buffer = Array.Empty<float[]>();
    private int _writeIndex;

    /// <summary>作成する。</summary>
    public DelayEffect()
        : base(Id, "ディレイ",
            new EffectParameter { Key = "time", Name = "時間", Min = 1, Max = MaxDelayMs, Default = 350, Unit = "ms" },
            new EffectParameter { Key = "feedback", Name = "フィードバック", Min = 0, Max = 95, Default = 35, Unit = "%" },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 30, Unit = "%" })
    {
    }

    /// <summary>音が残る長さ：やまびこが 60dB 小さくなるまで（最大 10 秒）。</summary>
    public override double TailSeconds
    {
        get
        {
            double time = Param(0) / 1000.0;
            double feedback = Param(1) / 100.0;
            if (feedback <= 0.001)
            {
                return time;
            }

            return Math.Min(10, time * (1 + Math.Log(0.001) / Math.Log(feedback)));
        }
    }

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (float[] b in _buffer)
        {
            Array.Clear(b);
        }

        _writeIndex = 0;
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        int length = (int)(MaxDelayMs / 1000 * SampleRate) + 1;
        _buffer = new float[Channels][];
        for (int ch = 0; ch < Channels; ch++)
        {
            _buffer[ch] = new float[length];
        }

        _writeIndex = 0;
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        int length = _buffer[0].Length;
        int delay = Math.Clamp((int)Math.Round(Param(0) / 1000 * SampleRate), 1, length - 1);
        float feedback = Param(1) / 100f;
        float mix = Param(2) / 100f;
        int channels = Channels;
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            int read = (_writeIndex - delay + length) % length;
            for (int ch = 0; ch < channels; ch++)
            {
                int pos = f * channels + ch;
                float dry = samples[pos];
                float delayed = _buffer[ch][read];
                _buffer[ch][_writeIndex] = dry + delayed * feedback;
                samples[pos] = Blend(dry, delayed, mix);
            }

            _writeIndex = (_writeIndex + 1) % length;
        }
    }
}
