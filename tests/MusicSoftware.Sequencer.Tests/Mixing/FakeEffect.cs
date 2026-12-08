using MusicSoftware.Audio.Effects;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>テスト用のエフェクト。サンプルに「gain」を掛け、「offset」を足す。</summary>
public sealed class FakeEffect : IEffect
{
    public FakeEffect(string typeId = "fake")
    {
        TypeId = typeId;
        Parameters = new[]
        {
            new EffectParameter { Key = "gain", Name = "倍率", Min = 0, Max = 2, Default = 1, Unit = "倍" },
            new EffectParameter { Key = "offset", Name = "足す値", Min = 0, Max = 1, Default = 0 },
            new EffectParameter { Key = "mode", Name = "モード", Min = 0, Max = 2, Default = 0, Labels = new[] { "A", "B", "C" } },
        };
        foreach (EffectParameter p in Parameters)
        {
            p.Value = p.Default;
        }
    }

    public string TypeId { get; }

    public string Name => "偽エフェクト";

    public bool Enabled { get; set; } = true;

    public IReadOnlyList<EffectParameter> Parameters { get; }

    public double TailSeconds => 0;

    public int PrepareCount { get; private set; }

    public int ResetCount { get; private set; }

    public int ProcessCount { get; private set; }

    public (int Rate, int Channels) Prepared { get; private set; }

    public ISampleProvider Attach(ISampleProvider input) => input;

    public void Prepare(int sampleRate, int channels)
    {
        PrepareCount++;
        Prepared = (sampleRate, channels);
    }

    public void Process(Span<float> samples)
    {
        ProcessCount++;
        float gain = Parameters[0].Value;
        float offset = Parameters[1].Value;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = (samples[i] * gain) + offset;
        }
    }

    public void Reset() => ResetCount++;
}

/// <summary>作ったエフェクトを覚えておく工場。"fake"・"fake2"・"fake3" だけ作れる。</summary>
public sealed class FakeEffectFactory
{
    public List<FakeEffect> Created { get; } = new();

    public IEffect? Create(string typeId)
    {
        if (typeId is not ("fake" or "fake2" or "fake3"))
        {
            return null;
        }

        var effect = new FakeEffect(typeId);
        Created.Add(effect);
        return effect;
    }
}
