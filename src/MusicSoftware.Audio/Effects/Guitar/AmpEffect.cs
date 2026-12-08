using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Effects.Guitar;

/// <summary>アンプの型1つ分の特性。</summary>
/// <param name="Name">表示名</param>
/// <param name="MinGainDb">ゲイン 0 のときの入力の増幅 (dB)</param>
/// <param name="MaxGainDb">ゲイン 10 のときの入力の増幅 (dB)</param>
/// <param name="Stages">歪ませる段の数（多いほど深く歪む）</param>
/// <param name="InputHighPassHz">入口で削る低域 (Hz)</param>
/// <param name="StageLowPassHz">段と段の間で削る高域 (Hz)</param>
/// <param name="Bias">歪みの非対称さ（偶数次の倍音を足す）</param>
/// <param name="BassHz">低音つまみの周波数 (Hz)</param>
/// <param name="MidHz">中音つまみの周波数 (Hz)</param>
/// <param name="TrebleHz">高音つまみの周波数 (Hz)</param>
public sealed record AmpModel(
    string Name,
    float MinGainDb,
    float MaxGainDb,
    int Stages,
    float InputHighPassHz,
    float StageLowPassHz,
    float Bias,
    float BassHz,
    float MidHz,
    float TrebleHz);

/// <summary>
/// アンプシミュレーター（ギター用とベース用）。
/// 入口のハイパス → 歪ませる段（非対称な tanh と段間のローパス）→ トーン（低音・中音・高音）→
/// パワー段の軽い飽和 → プレゼンス → マスター の順に処理する。
/// </summary>
public sealed class AmpEffect : EffectBase
{
    /// <summary>ギターアンプの種類ID</summary>
    public const string GuitarId = "guitar-amp";

    /// <summary>ベースアンプの種類ID</summary>
    public const string BassId = "bass-amp";

    /// <summary>トーンつまみ（0～10）の 1 目盛りあたりの増減 (dB)。5 で平坦、0/10 で ∓12dB。</summary>
    public const float ToneDbPerStep = 2.4f;

    /// <summary>プレゼンス（0～10）の 1 目盛りあたりの増減 (dB)。</summary>
    public const float PresenceDbPerStep = 1.6f;

    /// <summary>ギターアンプの型</summary>
    public static IReadOnlyList<AmpModel> GuitarModels { get; } =
    [
        new AmpModel("クリーン", 0, 20, 1, 80, 9000, 0.05f, 100, 600, 3000),
        new AmpModel("クランチ", 6, 36, 2, 100, 7000, 0.15f, 110, 700, 3200),
        new AmpModel("ハイゲイン", 15, 55, 3, 120, 6000, 0.2f, 120, 750, 3500),
    ];

    /// <summary>ベースアンプの型</summary>
    public static IReadOnlyList<AmpModel> BassModels { get; } =
    [
        new AmpModel("クリーン", 0, 18, 1, 30, 8000, 0.05f, 60, 500, 2500),
        new AmpModel("ドライブ", 6, 34, 2, 35, 5000, 0.15f, 70, 600, 2200),
    ];

    private readonly IReadOnlyList<AmpModel> _models;
    private ChannelState[] _states = Array.Empty<ChannelState>();
    private float[] _configured = Array.Empty<float>();

    /// <summary>作成する。</summary>
    /// <param name="bass">true ならベースアンプ</param>
    public AmpEffect(bool bass = false)
        : base(bass ? BassId : GuitarId, bass ? "ベースアンプ" : "ギターアンプ", CreateParameters(bass ? BassModels : GuitarModels))
    {
        _models = bass ? BassModels : GuitarModels;
        IsBass = bass;
    }

    /// <summary>ベースアンプかどうか</summary>
    public bool IsBass { get; }

    /// <summary>今選んでいる型</summary>
    public AmpModel Model => _models[Math.Clamp((int)MathF.Round(Param(0)), 0, _models.Count - 1)];

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (ChannelState s in _states)
        {
            s.Reset();
        }
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        _states = new ChannelState[Channels];
        for (int ch = 0; ch < Channels; ch++)
        {
            _states[ch] = new ChannelState();
        }

        _configured = Array.Empty<float>();
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        ConfigureIfChanged();
        AmpModel model = Model;
        float totalGain = DbToGain(model.MinGainDb + (model.MaxGainDb - model.MinGainDb) * Param(1) / 10f);
        float stageGain = MathF.Pow(totalGain, 1f / model.Stages);
        float master = DbToGain(Param(6));
        float biasOffset = MathF.Tanh(model.Bias);
        for (int i = 0; i < samples.Length; i++)
        {
            ChannelState s = _states[i % Channels];
            float x = s.InputHighPass.Transform(samples[i]);
            for (int stage = 0; stage < model.Stages; stage++)
            {
                x = MathF.Tanh(x * stageGain + model.Bias) - biasOffset;
                x = s.StageLowPass[stage].Transform(x);
            }

            x = s.Bass.Transform(x);
            x = s.Mid.Transform(x);
            x = s.Treble.Transform(x);
            x = MathF.Tanh(x);
            x = s.Presence.Transform(x);
            samples[i] = x * master;
        }
    }

    private static EffectParameter[] CreateParameters(IReadOnlyList<AmpModel> models) =>
    [
        new EffectParameter
        {
            Key = "model", Name = "アンプの型", Min = 0, Max = models.Count - 1, Default = 0,
            Labels = models.Select(m => m.Name).ToArray(),
        },
        new EffectParameter { Key = "gain", Name = "ゲイン", Min = 0, Max = 10, Default = 5 },
        new EffectParameter { Key = "bass", Name = "低音", Min = 0, Max = 10, Default = 5 },
        new EffectParameter { Key = "mid", Name = "中音", Min = 0, Max = 10, Default = 5 },
        new EffectParameter { Key = "treble", Name = "高音", Min = 0, Max = 10, Default = 5 },
        new EffectParameter { Key = "presence", Name = "プレゼンス", Min = 0, Max = 10, Default = 5 },
        new EffectParameter { Key = "master", Name = "マスター", Min = -30, Max = 6, Default = -6, Unit = "dB" },
    ];

    /// <summary>型・トーンのつまみが変わったときだけフィルターの係数を計算し直す（内部状態は残す）。</summary>
    private void ConfigureIfChanged()
    {
        bool changed = _configured.Length != Parameters.Count;
        for (int p = 0; !changed && p < Parameters.Count; p++)
        {
            changed = _configured[p] != Parameters[p].Value;
        }

        if (!changed)
        {
            return;
        }

        _configured = Parameters.Select(p => p.Value).ToArray();
        AmpModel m = Model;
        foreach (ChannelState s in _states)
        {
            s.InputHighPass.Configure(BiQuadType.HighPass, SampleRate, m.InputHighPassHz, 0.707);
            foreach (BiQuadFilter lp in s.StageLowPass)
            {
                lp.Configure(BiQuadType.LowPass, SampleRate, m.StageLowPassHz, 0.707);
            }

            s.Bass.Configure(BiQuadType.LowShelf, SampleRate, m.BassHz, 0.707, ToneDb(Param(2)));
            s.Mid.Configure(BiQuadType.Peaking, SampleRate, m.MidHz, 0.8, ToneDb(Param(3)));
            s.Treble.Configure(BiQuadType.HighShelf, SampleRate, m.TrebleHz, 0.707, ToneDb(Param(4)));
            s.Presence.Configure(BiQuadType.HighShelf, SampleRate, 4000, 0.707, (Param(5) - 5) * PresenceDbPerStep);
        }
    }

    private static float ToneDb(float knob) => (knob - 5) * ToneDbPerStep;

    /// <summary>1チャンネル分のフィルター</summary>
    private sealed class ChannelState
    {
        public BiQuadFilter InputHighPass { get; } = new(BiQuadType.HighPass, 48000, 80, 0.707);

        public BiQuadFilter[] StageLowPass { get; } =
        [
            new(BiQuadType.LowPass, 48000, 8000, 0.707),
            new(BiQuadType.LowPass, 48000, 8000, 0.707),
            new(BiQuadType.LowPass, 48000, 8000, 0.707),
        ];

        public BiQuadFilter Bass { get; } = new(BiQuadType.LowShelf, 48000, 100, 0.707);

        public BiQuadFilter Mid { get; } = new(BiQuadType.Peaking, 48000, 600, 0.8);

        public BiQuadFilter Treble { get; } = new(BiQuadType.HighShelf, 48000, 3000, 0.707);

        public BiQuadFilter Presence { get; } = new(BiQuadType.HighShelf, 48000, 4000, 0.707);

        public void Reset()
        {
            InputHighPass.Reset();
            foreach (BiQuadFilter f in StageLowPass)
            {
                f.Reset();
            }

            Bass.Reset();
            Mid.Reset();
            Treble.Reset();
            Presence.Reset();
        }
    }
}
