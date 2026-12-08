using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Audio.Effects;

/// <summary>
/// 4バンドのイコライザー（低域シェルフ、ピーク×2、高域シェルフ）と出力音量。
/// 係数はパラメーターが変わったときだけ計算し直す。
/// </summary>
public sealed class EqEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "eq";

    private const double ShelfQ = 0.707;
    private const int BandCount = 4;

    private BiQuadFilter[][] _filters = Array.Empty<BiQuadFilter[]>();
    private readonly float[] _applied = new float[10];

    /// <summary>作成する。</summary>
    public EqEffect()
        : base(Id, "EQ",
            new EffectParameter { Key = "low.freq", Name = "低域 周波数", Min = 20, Max = 500, Default = 100, Unit = "Hz" },
            new EffectParameter { Key = "low.gain", Name = "低域", Min = -18, Max = 18, Default = 0, Unit = "dB" },
            new EffectParameter { Key = "mid1.freq", Name = "中低域 周波数", Min = 100, Max = 2000, Default = 400, Unit = "Hz" },
            new EffectParameter { Key = "mid1.gain", Name = "中低域", Min = -18, Max = 18, Default = 0, Unit = "dB" },
            new EffectParameter { Key = "mid1.q", Name = "中低域 Q", Min = 0.3f, Max = 8, Default = 1 },
            new EffectParameter { Key = "mid2.freq", Name = "中高域 周波数", Min = 500, Max = 10000, Default = 2500, Unit = "Hz" },
            new EffectParameter { Key = "mid2.gain", Name = "中高域", Min = -18, Max = 18, Default = 0, Unit = "dB" },
            new EffectParameter { Key = "mid2.q", Name = "中高域 Q", Min = 0.3f, Max = 8, Default = 1 },
            new EffectParameter { Key = "high.freq", Name = "高域 周波数", Min = 2000, Max = 16000, Default = 8000, Unit = "Hz" },
            new EffectParameter { Key = "high.gain", Name = "高域", Min = -18, Max = 18, Default = 0, Unit = "dB" },
            new EffectParameter { Key = "output", Name = "出力", Min = -24, Max = 12, Default = 0, Unit = "dB" })
    {
    }

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (BiQuadFilter[] channel in _filters)
        {
            foreach (BiQuadFilter f in channel)
            {
                f.Reset();
            }
        }
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        _filters = new BiQuadFilter[Channels][];
        for (int ch = 0; ch < Channels; ch++)
        {
            _filters[ch] = new BiQuadFilter[BandCount];
            for (int b = 0; b < BandCount; b++)
            {
                _filters[ch][b] = new BiQuadFilter(BiQuadType.Peaking, SampleRate, 1000, 1);
            }
        }

        Configure();
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        if (ParametersChanged())
        {
            Configure();
        }

        float output = DbToGain(Param(10));
        int channels = Channels;
        for (int i = 0; i < samples.Length; i++)
        {
            BiQuadFilter[] bands = _filters[i % channels];
            float v = samples[i];
            for (int b = 0; b < BandCount; b++)
            {
                v = bands[b].Transform(v);
            }

            samples[i] = v * output;
        }
    }

    /// <summary>前回係数を計算したときから帯域のパラメーターが変わったか。</summary>
    private bool ParametersChanged()
    {
        for (int i = 0; i < _applied.Length; i++)
        {
            if (_applied[i] != Param(i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>今のパラメーターで全チャンネルの係数を計算し直す（内部状態は保つ）。</summary>
    private void Configure()
    {
        for (int i = 0; i < _applied.Length; i++)
        {
            _applied[i] = Param(i);
        }

        foreach (BiQuadFilter[] f in _filters)
        {
            f[0].Configure(BiQuadType.LowShelf, SampleRate, Param(0), ShelfQ, Param(1));
            f[1].Configure(BiQuadType.Peaking, SampleRate, Param(2), Param(4), Param(3));
            f[2].Configure(BiQuadType.Peaking, SampleRate, Param(5), Param(7), Param(6));
            f[3].Configure(BiQuadType.HighShelf, SampleRate, Param(8), ShelfQ, Param(9));
        }
    }
}
