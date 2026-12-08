using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Effects.Guitar;

/// <summary>キャビネット（スピーカーの箱）1種類分の特性。</summary>
/// <param name="Name">表示名</param>
/// <param name="HighPassHz">これより低い音は箱から出にくい (Hz)</param>
/// <param name="ResonanceHz">箱の共振 (Hz)</param>
/// <param name="ResonanceDb">共振の強さ (dB)</param>
/// <param name="BreakupHz">スピーカーのコーンが鳴る帯域 (Hz)</param>
/// <param name="BreakupDb">その強さ (dB)</param>
/// <param name="LowPassHz">これより高い音はスピーカーから出にくい (Hz)</param>
/// <param name="OpenBack">裏が開いた箱（反射音が多い）</param>
public sealed record CabinetModel(
    string Name,
    float HighPassHz,
    float ResonanceHz,
    float ResonanceDb,
    float BreakupHz,
    float BreakupDb,
    float LowPassHz,
    bool OpenBack);

/// <summary>マイク1種類分の特性。</summary>
/// <param name="Name">表示名</param>
/// <param name="LowShelfDb">近づけたときの低音の増え方 (dB、200Hz 以下)</param>
/// <param name="PeakHz">持ち上がる帯域 (Hz)</param>
/// <param name="PeakDb">その強さ (dB)</param>
/// <param name="HighShelfDb">高音の増減 (dB、5kHz 以上)</param>
public sealed record MicModel(string Name, float LowShelfDb, float PeakHz, float PeakDb, float HighShelfDb);

/// <summary>
/// キャビネットとマイクのシミュレーター。外部の IR ファイルは使わず、
/// 箱とスピーカーとマイクの特性をフィルターの組み合わせで作る（自作のインパルス応答に相当）。
/// マイクの位置（中心→端）で高音が減り、距離（近い→遠い）で低音が減って箱の反射音が増える。
/// </summary>
public sealed class CabinetEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "cabinet";

    /// <summary>反射音の遅れの最大 (ms)</summary>
    public const float MaxReflectionMs = 6;

    /// <summary>キャビネットの種類</summary>
    public static IReadOnlyList<CabinetModel> Cabinets { get; } =
    [
        new CabinetModel("1x12 オープン", 90, 110, 3, 2500, 4, 5000, true),
        new CabinetModel("2x12 オープン", 80, 100, 4, 2200, 4, 5500, true),
        new CabinetModel("4x12 クローズド", 70, 90, 6, 2000, 5, 5200, false),
        new CabinetModel("ベース 1x15", 40, 60, 5, 1200, 3, 3500, false),
        new CabinetModel("ベース 4x10", 45, 80, 4, 2500, 5, 5000, false),
    ];

    /// <summary>マイクの種類</summary>
    public static IReadOnlyList<MicModel> Mics { get; } =
    [
        new MicModel("ダイナミック", 3, 5000, 3, 0),
        new MicModel("コンデンサー", 1, 8000, 2, 4),
        new MicModel("リボン", 4, 1500, 1, -5),
    ];

    private ChannelState[] _states = Array.Empty<ChannelState>();
    private float[] _configured = Array.Empty<float>();
    private int _reflectionSamples;
    private float _reflectionGain;

    /// <summary>作成する。</summary>
    public CabinetEffect()
        : base(Id, "キャビネット",
            new EffectParameter
            {
                Key = "cabinet", Name = "キャビネット", Min = 0, Max = Cabinets.Count - 1, Default = 2,
                Labels = Cabinets.Select(c => c.Name).ToArray(),
            },
            new EffectParameter
            {
                Key = "mic", Name = "マイク", Min = 0, Max = Mics.Count - 1, Default = 0,
                Labels = Mics.Select(m => m.Name).ToArray(),
            },
            new EffectParameter { Key = "position", Name = "位置（中心→端）", Min = 0, Max = 100, Default = 30, Unit = "%" },
            new EffectParameter { Key = "distance", Name = "距離", Min = 0, Max = 100, Default = 20, Unit = "%" },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 100, Unit = "%" },
            new EffectParameter { Key = "output", Name = "出力", Min = -12, Max = 12, Default = 0, Unit = "dB" })
    {
    }

    /// <summary>今選んでいるキャビネット</summary>
    public CabinetModel Cabinet => Cabinets[Math.Clamp((int)MathF.Round(Param(0)), 0, Cabinets.Count - 1)];

    /// <summary>今選んでいるマイク</summary>
    public MicModel Mic => Mics[Math.Clamp((int)MathF.Round(Param(1)), 0, Mics.Count - 1)];

    /// <inheritdoc />
    public override double TailSeconds => MaxReflectionMs / 1000.0;

    /// <summary>位置と距離から、スピーカーの高域の上限 (Hz) を求める。端・遠いほど低くなる。</summary>
    public static float EffectiveLowPassHz(CabinetModel cabinet, float position, float distance)
    {
        ArgumentNullException.ThrowIfNull(cabinet);
        return cabinet.LowPassHz * (1 - 0.5f * position / 100f) * (1 - 0.2f * distance / 100f);
    }

    /// <summary>反射音の遅れ (ms) と大きさ。裏が開いた箱は反射が強い。距離が遠いほど遅れて強くなる。</summary>
    public static (float DelayMs, float Gain) Reflection(CabinetModel cabinet, float distance)
    {
        ArgumentNullException.ThrowIfNull(cabinet);
        float d = distance / 100f;
        float gain = (cabinet.OpenBack ? 0.25f : 0.1f) + 0.25f * d;
        return (1 + (MaxReflectionMs - 1) * d, gain);
    }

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
        int length = (int)Math.Ceiling(MaxReflectionMs / 1000.0 * SampleRate) + 1;
        _states = new ChannelState[Channels];
        for (int ch = 0; ch < Channels; ch++)
        {
            _states[ch] = new ChannelState(length);
        }

        _configured = Array.Empty<float>();
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        ConfigureIfChanged();
        float mix = Param(4) / 100f;
        float output = DbToGain(Param(5));
        for (int i = 0; i < samples.Length; i++)
        {
            ChannelState s = _states[i % Channels];
            float dry = samples[i];

            // 反射音：遅れて届いた音を足す（くし形の響き）
            float[] delay = s.Delay;
            int read = s.WriteIndex - _reflectionSamples;
            if (read < 0)
            {
                read += delay.Length;
            }

            float x = dry + delay[read] * _reflectionGain;
            delay[s.WriteIndex] = dry;
            s.WriteIndex = (s.WriteIndex + 1) % delay.Length;

            foreach (BiQuadFilter f in s.Filters)
            {
                x = f.Transform(x);
            }

            samples[i] = Blend(dry, x * output, mix);
        }
    }

    private void ConfigureIfChanged()
    {
        bool changed = _configured.Length != Parameters.Count;
        for (int p = 0; !changed && p < 4; p++)
        {
            changed = _configured[p] != Parameters[p].Value;
        }

        if (!changed)
        {
            return;
        }

        _configured = Parameters.Select(p => p.Value).ToArray();
        CabinetModel cab = Cabinet;
        MicModel mic = Mic;
        float position = Param(2);
        float distance = Param(3);
        float lowPass = EffectiveLowPassHz(cab, position, distance);
        float breakupDb = cab.BreakupDb * (1 - position / 100f);
        float proximityDb = mic.LowShelfDb * (1 - distance / 100f);
        (float delayMs, float gain) = Reflection(cab, distance);
        _reflectionSamples = Math.Max(1, (int)Math.Round(delayMs / 1000.0 * SampleRate));
        _reflectionGain = gain;

        foreach (ChannelState s in _states)
        {
            BiQuadFilter[] f = s.Filters;
            f[0].Configure(BiQuadType.HighPass, SampleRate, cab.HighPassHz, 0.707);
            f[1].Configure(BiQuadType.Peaking, SampleRate, cab.ResonanceHz, 1.5, cab.ResonanceDb);
            f[2].Configure(BiQuadType.Peaking, SampleRate, cab.BreakupHz, 1.2, breakupDb);
            f[3].Configure(BiQuadType.LowPass, SampleRate, lowPass, 0.707);
            f[4].Configure(BiQuadType.LowPass, SampleRate, lowPass, 0.707);
            f[5].Configure(BiQuadType.LowShelf, SampleRate, 200, 0.707, proximityDb);
            f[6].Configure(BiQuadType.Peaking, SampleRate, mic.PeakHz, 1.0, mic.PeakDb);
            f[7].Configure(BiQuadType.HighShelf, SampleRate, 5000, 0.707, mic.HighShelfDb);
        }
    }

    /// <summary>1チャンネル分のフィルターと反射音のバッファ</summary>
    private sealed class ChannelState(int delayLength)
    {
        public BiQuadFilter[] Filters { get; } = Enumerable.Range(0, 8).Select(_ => new BiQuadFilter(BiQuadType.LowPass, 48000, 1000, 0.707)).ToArray();

        public float[] Delay { get; } = new float[delayLength];

        public int WriteIndex { get; set; }

        public void Reset()
        {
            foreach (BiQuadFilter f in Filters)
            {
                f.Reset();
            }

            Array.Clear(Delay);
            WriteIndex = 0;
        }
    }
}
