namespace MusicSoftware.Recorder.Effects;

/// <summary>ディストーション（音を歪ませる）。tanh によるソフトクリップ。</summary>
public sealed class DistortionEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "distortion";

    /// <summary>作成する。</summary>
    public DistortionEffect()
        : base(Id, "ディストーション",
            new EffectParameter { Key = "drive", Name = "ドライブ", Min = 0, Max = 40, Default = 20, Unit = "dB" },
            new EffectParameter { Key = "output", Name = "出力", Min = -24, Max = 6, Default = -6, Unit = "dB" },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 100, Unit = "%" })
    {
    }

    /// <inheritdoc />
    public override void Reset()
    {
        // 内部状態はない
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        // バッファは不要
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        float drive = DbToGain(Param(0));
        float output = DbToGain(Param(1));
        float mix = Param(2) / 100f;
        for (int i = 0; i < samples.Length; i++)
        {
            float dry = samples[i];
            float wet = MathF.Tanh(dry * drive) * output;
            samples[i] = Blend(dry, wet, mix);
        }
    }
}
