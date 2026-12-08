using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Effects.Guitar;

/// <summary>
/// ワウ（狭い帯域を強調し、その中心を動かして「ワウ」と鳴らす）。
/// 手動はペダルの位置、オートは弾いた強さ、ゆらしは一定の速さで中心を動かす。
/// </summary>
public sealed class WahEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "wah";

    /// <summary>ペダルを戻しきったときの中心 (Hz)</summary>
    public const float LowHz = 400;

    /// <summary>ペダルを踏みきったときの中心 (Hz)</summary>
    public const float HighHz = 2200;

    /// <summary>係数を計算し直す間隔（フレーム数）</summary>
    public const int UpdateInterval = 16;

    /// <summary>モードの名前（手動・オート・ゆらし）</summary>
    public static IReadOnlyList<string> ModeNames { get; } = ["手動", "オート", "ゆらし"];

    private BiQuadFilter[] _filters = Array.Empty<BiQuadFilter>();
    private float _envelope;
    private double _phase;
    private int _counter;

    /// <summary>作成する。</summary>
    public WahEffect()
        : base(Id, "ワウ",
            new EffectParameter
            {
                Key = "mode", Name = "モード", Min = 0, Max = 2, Default = 0, Labels = ModeNames.ToArray(),
            },
            new EffectParameter { Key = "pedal", Name = "ペダル", Min = 0, Max = 100, Default = 50, Unit = "%" },
            new EffectParameter { Key = "sensitivity", Name = "感度（オート）", Min = 0, Max = 100, Default = 50, Unit = "%" },
            new EffectParameter { Key = "rate", Name = "速さ（ゆらし）", Min = 0.1f, Max = 8, Default = 1.5f, Unit = "Hz" },
            new EffectParameter { Key = "resonance", Name = "クセの強さ", Min = 1, Max = 10, Default = 4 },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 100, Unit = "%" })
    {
    }

    /// <summary>直近に使った中心周波数 (Hz)。確認用。</summary>
    public float CurrentFrequency { get; private set; } = PositionToFrequency(0.5f);

    /// <summary>ペダルの位置（0～1）を中心周波数にする（対数で動かす）。範囲外は収める。</summary>
    public static float PositionToFrequency(float position) =>
        LowHz * MathF.Pow(HighHz / LowHz, Math.Clamp(position, 0f, 1f));

    /// <summary>
    /// モードに応じたペダルの位置（0～1）を求める。
    /// 手動＝ペダル、オート＝音の大きさ×感度（大きいほど踏み込む）、ゆらし＝正弦波。
    /// </summary>
    public static float Position(int mode, float pedal, float sensitivity, float envelope, double phase) => mode switch
    {
        1 => Math.Clamp(envelope * sensitivity * 8f, 0f, 1f),
        2 => 0.5f + 0.5f * (float)Math.Sin(phase),
        _ => pedal,
    };

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (BiQuadFilter f in _filters)
        {
            f.Reset();
        }

        _envelope = 0;
        _phase = 0;
        _counter = 0;
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        _filters = new BiQuadFilter[Channels];
        for (int ch = 0; ch < Channels; ch++)
        {
            _filters[ch] = new BiQuadFilter(BiQuadType.BandPass, SampleRate, CurrentFrequency, 4);
        }

        _counter = 0;
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        int mode = (int)MathF.Round(Param(0));
        float pedal = Param(1) / 100f;
        float sensitivity = Param(2) / 100f;
        double phaseStep = 2 * Math.PI * Param(3) / SampleRate;
        float q = Param(4);
        float mix = Param(5) / 100f;
        float attack = TimeCoefficient(5);
        float release = TimeCoefficient(80);
        int frames = samples.Length / Channels;
        for (int frame = 0; frame < frames; frame++)
        {
            int offset = frame * Channels;
            float peak = 0;
            for (int ch = 0; ch < Channels; ch++)
            {
                peak = Math.Max(peak, Math.Abs(samples[offset + ch]));
            }

            float coef = peak > _envelope ? attack : release;
            _envelope = peak + coef * (_envelope - peak);
            _phase = (_phase + phaseStep) % (2 * Math.PI);

            if (_counter == 0)
            {
                CurrentFrequency = PositionToFrequency(Position(mode, pedal, sensitivity, _envelope, _phase));
                foreach (BiQuadFilter f in _filters)
                {
                    f.Configure(BiQuadType.BandPass, SampleRate, CurrentFrequency, q);
                }
            }

            _counter = (_counter + 1) % UpdateInterval;
            for (int ch = 0; ch < Channels; ch++)
            {
                float dry = samples[offset + ch];

                // バンドパスは中心で 0dB。帯域が狭いほど全体が小さく聞こえるので少し持ち上げる
                float wet = _filters[ch].Transform(dry) * 2f;
                samples[offset + ch] = Blend(dry, wet, mix);
            }
        }
    }
}
