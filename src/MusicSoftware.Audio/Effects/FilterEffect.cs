using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Effects;

/// <summary>フィルター（ローパス／ハイパス／バンドパス、レゾナンス付き）。</summary>
public sealed class FilterEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "filter";

    /// <summary>種類の選択肢（添字の順に BiQuadType と対応する）</summary>
    public static IReadOnlyList<string> TypeLabels { get; } = new[] { "ローパス", "ハイパス", "バンドパス" };

    private static readonly BiQuadType[] Types = { BiQuadType.LowPass, BiQuadType.HighPass, BiQuadType.BandPass };

    private BiQuadFilter[] _filters = Array.Empty<BiQuadFilter>();
    private int _appliedType = -1;
    private float _appliedFrequency;
    private float _appliedQ;

    /// <summary>作成する。</summary>
    public FilterEffect()
        : base(Id, "フィルター",
            new EffectParameter { Key = "type", Name = "種類", Min = 0, Max = 2, Default = 0, Labels = TypeLabels },
            new EffectParameter { Key = "freq", Name = "周波数", Min = 20, Max = 20000, Default = 1000, Unit = "Hz" },
            new EffectParameter { Key = "resonance", Name = "レゾナンス", Min = 0.5f, Max = 12, Default = 0.707f },
            new EffectParameter { Key = "mix", Name = "ミックス", Min = 0, Max = 100, Default = 100, Unit = "%" })
    {
    }

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (BiQuadFilter f in _filters)
        {
            f.Reset();
        }
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        _filters = new BiQuadFilter[Channels];
        for (int ch = 0; ch < Channels; ch++)
        {
            _filters[ch] = new BiQuadFilter(BiQuadType.LowPass, SampleRate, 1000, 0.707);
        }

        Configure();
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        if (_appliedType != Parameters[0].Index || _appliedFrequency != Param(1) || _appliedQ != Param(2))
        {
            Configure();
        }

        float mix = Param(3) / 100f;
        int channels = Channels;
        for (int i = 0; i < samples.Length; i++)
        {
            float dry = samples[i];
            samples[i] = Blend(dry, _filters[i % channels].Transform(dry), mix);
        }
    }

    private void Configure()
    {
        _appliedType = Parameters[0].Index;
        _appliedFrequency = Param(1);
        _appliedQ = Param(2);
        foreach (BiQuadFilter f in _filters)
        {
            f.Configure(Types[_appliedType], SampleRate, _appliedFrequency, _appliedQ);
        }
    }
}
