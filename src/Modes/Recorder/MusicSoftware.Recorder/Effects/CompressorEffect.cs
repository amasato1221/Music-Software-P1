namespace MusicSoftware.Recorder.Effects;

/// <summary>コンプレッサー（大きい音を抑えて音量をそろえる）。全チャンネルの最大値で同じだけ抑える。</summary>
public sealed class CompressorEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "compressor";

    private float _reductionDb;

    /// <summary>作成する。</summary>
    public CompressorEffect()
        : base(Id, "コンプレッサー",
            new EffectParameter { Key = "threshold", Name = "しきい値", Min = -60, Max = 0, Default = -20, Unit = "dB" },
            new EffectParameter { Key = "ratio", Name = "比率", Min = 1, Max = 20, Default = 4, Unit = ":1" },
            new EffectParameter { Key = "attack", Name = "アタック", Min = 0.1f, Max = 100, Default = 10, Unit = "ms" },
            new EffectParameter { Key = "release", Name = "リリース", Min = 10, Max = 1000, Default = 100, Unit = "ms" },
            new EffectParameter { Key = "makeup", Name = "メイクアップ", Min = 0, Max = 24, Default = 0, Unit = "dB" })
    {
    }

    /// <summary>今の抑え量（dB、0 以上）</summary>
    public float GainReductionDb => _reductionDb;

    /// <inheritdoc />
    public override void Reset() => _reductionDb = 0;

    /// <inheritdoc />
    protected override void OnPrepare() => _reductionDb = 0;

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        float threshold = Param(0);
        float slope = 1 - 1 / Param(1);
        float attack = TimeCoefficient(Param(2));
        float release = TimeCoefficient(Param(3));
        float makeup = Param(4);
        int channels = Channels;
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            float peak = 0;
            for (int ch = 0; ch < channels; ch++)
            {
                peak = Math.Max(peak, Math.Abs(samples[f * channels + ch]));
            }

            float over = GainToDb(peak) - threshold;
            float target = over > 0 ? over * slope : 0;
            float coef = target > _reductionDb ? attack : release;
            _reductionDb = target + (_reductionDb - target) * coef;
            float gain = DbToGain(makeup - _reductionDb);
            for (int ch = 0; ch < channels; ch++)
            {
                samples[f * channels + ch] *= gain;
            }
        }
    }
}
