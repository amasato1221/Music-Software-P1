namespace MusicSoftware.Audio.Effects;

/// <summary>
/// フェイザー（オールパスフィルターを何段か重ね、その周波数を揺らして、うねりを出す）。
/// 揺れの範囲は 200Hz から最大 4000Hz（深さで変わる）。左右で揺れを 90 度ずらす。
/// </summary>
public sealed class PhaserEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "phaser";

    /// <summary>段数の選択肢</summary>
    public static IReadOnlyList<string> StageLabels { get; } = new[] { "4段", "6段", "8段" };

    private const int MaxStages = 8;
    private const double MinFrequency = 200;
    private const double SweepRatio = 20;

    private double[][] _x1 = Array.Empty<double[]>();
    private double[][] _y1 = Array.Empty<double[]>();
    private float[] _lastOut = Array.Empty<float>();
    private double _phase;

    /// <summary>作成する。</summary>
    public PhaserEffect()
        : base(Id, "フェイザー",
            new EffectParameter { Key = "rate", Name = "速さ", Min = 0.05f, Max = 5, Default = 0.5f, Unit = "Hz" },
            new EffectParameter { Key = "depth", Name = "深さ", Min = 0, Max = 100, Default = 70, Unit = "%" },
            new EffectParameter { Key = "feedback", Name = "フィードバック", Min = 0, Max = 90, Default = 40, Unit = "%" },
            new EffectParameter { Key = "stages", Name = "段数", Min = 0, Max = 2, Default = 0, Labels = StageLabels },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 50, Unit = "%" })
    {
    }

    /// <summary>今の段数（4, 6, 8）</summary>
    public int StageCount => 4 + 2 * Parameters[3].Index;

    /// <inheritdoc />
    public override void Reset()
    {
        for (int ch = 0; ch < _x1.Length; ch++)
        {
            Array.Clear(_x1[ch]);
            Array.Clear(_y1[ch]);
        }

        Array.Clear(_lastOut);
        _phase = 0;
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        _x1 = new double[Channels][];
        _y1 = new double[Channels][];
        for (int ch = 0; ch < Channels; ch++)
        {
            _x1[ch] = new double[MaxStages];
            _y1[ch] = new double[MaxStages];
        }

        _lastOut = new float[Channels];
        _phase = 0;
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        double phaseStep = 2 * Math.PI * Param(0) / SampleRate;
        double depth = Param(1) / 100.0;
        float feedback = Param(2) / 100f;
        int stages = StageCount;
        float mix = Param(4) / 100f;
        double maxFrequency = SampleRate * 0.45;
        int channels = Channels;
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                int pos = f * channels + ch;
                float dry = samples[pos];

                // 揺れ（0～1）から周波数を決め、1次オールパスの係数にする
                double lfo = 0.5 * (1 + Math.Sin(_phase + ch * Math.PI / 2));
                double freq = Math.Min(MinFrequency * Math.Pow(SweepRatio, depth * lfo), maxFrequency);
                double t = Math.Tan(Math.PI * freq / SampleRate);
                double a = (t - 1) / (t + 1);

                double v = dry + _lastOut[ch] * feedback;
                double[] x1 = _x1[ch];
                double[] y1 = _y1[ch];
                for (int s = 0; s < stages; s++)
                {
                    double y = a * v + x1[s] - a * y1[s];
                    x1[s] = v;
                    y1[s] = y;
                    v = y;
                }

                float wet = Math.Clamp((float)v, -1f, 1f);
                _lastOut[ch] = wet;
                samples[pos] = Blend(dry, wet, mix);
            }

            _phase += phaseStep;
            if (_phase >= 2 * Math.PI)
            {
                _phase -= 2 * Math.PI;
            }
        }
    }
}
