using NAudio.Wave;

namespace MusicSoftware.Recorder.Effects;

/// <summary>エフェクトの共通部分。各エフェクトは OnPrepare / ProcessCore / Reset を実装する。</summary>
public abstract class EffectBase : IEffect
{
    private readonly EffectParameter[] _parameters;

    /// <summary>作成する。各パラメーターの値は初期値にする。</summary>
    protected EffectBase(string typeId, string name, params EffectParameter[] parameters)
    {
        TypeId = typeId;
        Name = name;
        _parameters = parameters;
        foreach (EffectParameter p in parameters)
        {
            p.Value = p.Default;
        }
    }

    /// <inheritdoc />
    public string TypeId { get; }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public bool Enabled { get; set; } = true;

    /// <inheritdoc />
    public IReadOnlyList<EffectParameter> Parameters => _parameters;

    /// <inheritdoc />
    public virtual double TailSeconds => 0;

    /// <summary>用意したサンプリング周波数（未準備なら 0）</summary>
    public int SampleRate { get; private set; }

    /// <summary>用意したチャンネル数（未準備なら 0）</summary>
    public int Channels { get; private set; }

    /// <inheritdoc />
    public ISampleProvider Attach(ISampleProvider input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Prepare(input.WaveFormat.SampleRate, input.WaveFormat.Channels);
        return new EffectSampleProvider(input, this);
    }

    /// <inheritdoc />
    public void Prepare(int sampleRate, int channels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        if (sampleRate == SampleRate && channels == Channels)
        {
            return;
        }

        SampleRate = sampleRate;
        Channels = channels;
        OnPrepare();
    }

    /// <inheritdoc />
    public void Process(Span<float> samples)
    {
        if (!Enabled)
        {
            return;
        }

        if (Channels == 0)
        {
            throw new InvalidOperationException("Prepare を先に呼んでください。");
        }

        ProcessCore(samples);
    }

    /// <inheritdoc />
    public abstract void Reset();

    /// <summary>キーでパラメーターを探す（ない場合は null）。</summary>
    public EffectParameter? FindParameter(string key) => _parameters.FirstOrDefault(p => p.Key == key);

    /// <summary>パラメーターの値（添字で指定）。</summary>
    protected float Param(int index) => _parameters[index].Value;

    /// <summary>ミリ秒から、指数的に近づくときの係数を求める。</summary>
    protected float TimeCoefficient(float milliseconds) => (float)Math.Exp(-1.0 / Math.Max(1e-6, milliseconds * 0.001 * SampleRate));

    /// <summary>SampleRate と Channels が決まったときに呼ばれる。バッファを用意する。</summary>
    protected abstract void OnPrepare();

    /// <summary>エフェクトをかける（Enabled かつ準備済みのときだけ呼ばれる）。</summary>
    protected abstract void ProcessCore(Span<float> samples);

    /// <summary>dB を振幅の倍率にする。</summary>
    protected static float DbToGain(float db) => (float)Math.Pow(10, db / 20.0);

    /// <summary>倍率を dB にする（非常に小さい値は -120dB）。</summary>
    protected static float GainToDb(float gain) => gain <= 1e-6f ? -120f : (float)(20 * Math.Log10(gain));

    /// <summary>ドライとウェットを混ぜる（mix は 0～1）。</summary>
    protected static float Blend(float dry, float wet, float mix) => dry * (1 - mix) + wet * mix;
}

/// <summary>音を読み出しながらエフェクトを1つかける。</summary>
internal sealed class EffectSampleProvider(ISampleProvider source, IEffect effect) : ISampleProvider
{
    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(Span<float> buffer)
    {
        int read = source.Read(buffer);
        effect.Process(buffer[..read]);
        return read;
    }
}
