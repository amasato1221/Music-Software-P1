namespace MusicSoftware.Recorder.Effects;

/// <summary>ノイズゲート（しきい値より小さい音を消して、無音部分の雑音を取る）。</summary>
public sealed class NoiseGateEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "noisegate";

    private float _gain;

    /// <summary>作成する。</summary>
    public NoiseGateEffect()
        : base(Id, "ノイズゲート",
            new EffectParameter { Key = "threshold", Name = "しきい値", Min = -80, Max = 0, Default = -50, Unit = "dB" },
            new EffectParameter { Key = "attack", Name = "アタック", Min = 0.1f, Max = 50, Default = 1, Unit = "ms" },
            new EffectParameter { Key = "release", Name = "リリース", Min = 10, Max = 1000, Default = 150, Unit = "ms" })
    {
    }

    /// <summary>今の音量の倍率（0＝閉じている、1＝開いている）</summary>
    public float CurrentGain => _gain;

    /// <inheritdoc />
    public override void Reset() => _gain = 0;

    /// <inheritdoc />
    protected override void OnPrepare() => _gain = 0;

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        float threshold = DbToGain(Param(0));
        float attack = TimeCoefficient(Param(1));
        float release = TimeCoefficient(Param(2));
        int channels = Channels;
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            float peak = 0;
            for (int ch = 0; ch < channels; ch++)
            {
                peak = Math.Max(peak, Math.Abs(samples[f * channels + ch]));
            }

            float target = peak >= threshold ? 1 : 0;
            float coef = target > _gain ? attack : release;
            _gain = target + (_gain - target) * coef;
            for (int ch = 0; ch < channels; ch++)
            {
                samples[f * channels + ch] *= _gain;
            }
        }
    }
}
