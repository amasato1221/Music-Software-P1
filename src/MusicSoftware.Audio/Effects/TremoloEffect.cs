namespace MusicSoftware.Audio.Effects;

/// <summary>トレモロ（音量を周期的に揺らす）。</summary>
public sealed class TremoloEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "tremolo";

    /// <summary>揺れの形の選択肢</summary>
    public static IReadOnlyList<string> ShapeLabels { get; } = new[] { "サイン", "三角", "矩形" };

    private double _phase;

    /// <summary>作成する。</summary>
    public TremoloEffect()
        : base(Id, "トレモロ",
            new EffectParameter { Key = "rate", Name = "速さ", Min = 0.5f, Max = 15, Default = 5, Unit = "Hz" },
            new EffectParameter { Key = "depth", Name = "深さ", Min = 0, Max = 100, Default = 50, Unit = "%" },
            new EffectParameter { Key = "shape", Name = "形", Min = 0, Max = 2, Default = 0, Labels = ShapeLabels })
    {
    }

    /// <summary>揺れの値（0～1）。phase は 0～1 周期。</summary>
    /// <param name="shape">0=サイン、1=三角、2=矩形</param>
    /// <param name="phase">位相（0 以上 1 未満）</param>
    public static double Lfo(int shape, double phase) => shape switch
    {
        0 => 0.5 * (1 + Math.Sin(2 * Math.PI * phase)),
        1 => phase < 0.5 ? phase * 2 : 2 - phase * 2,
        _ => SmoothSquare(phase),
    };

    /// <inheritdoc />
    public override void Reset() => _phase = 0;

    /// <inheritdoc />
    protected override void OnPrepare() => _phase = 0;

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        double step = Param(0) / SampleRate;
        float depth = Param(1) / 100f;
        int shape = Parameters[2].Index;
        int channels = Channels;
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            float gain = 1 - depth * (float)Lfo(shape, _phase);
            for (int ch = 0; ch < channels; ch++)
            {
                samples[f * channels + ch] *= gain;
            }

            _phase += step;
            if (_phase >= 1)
            {
                _phase -= 1;
            }
        }
    }

    /// <summary>角を少し丸めた矩形（切り替わりのプチノイズを防ぐ）。</summary>
    private static double SmoothSquare(double phase) => Math.Clamp(0.5 + 4 * Math.Sin(2 * Math.PI * phase), 0, 1);
}
