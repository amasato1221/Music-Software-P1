using NAudio.Wave;

namespace MusicSoftware.Recorder.Effects;

/// <summary>
/// エフェクトを順番に並べたもの。並びの変更は UI スレッド、音の処理は音声スレッドで行われるため、
/// 並びは「変更のたびに配列を作り直す」方式にしてロックなしで読めるようにしている。
/// </summary>
public sealed class EffectChain
{
    private volatile IEffect[] _effects = Array.Empty<IEffect>();

    /// <summary>並びが変わったときに発生する（UI スレッド）。</summary>
    public event EventHandler? Changed;

    /// <summary>今の並び</summary>
    public IReadOnlyList<IEffect> Effects => _effects;

    /// <summary>入力が終わったあとも音が残る長さ（有効なエフェクトの最大値、秒）</summary>
    public double TailSeconds => _effects.Where(e => e.Enabled).Select(e => e.TailSeconds).DefaultIfEmpty(0).Max();

    /// <summary>末尾に追加する。</summary>
    public void Add(IEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        Update([.. _effects, effect]);
    }

    /// <summary>取り除く。並びになければ false。</summary>
    public bool Remove(IEffect effect)
    {
        int index = Array.IndexOf(_effects, effect);
        if (index < 0)
        {
            return false;
        }

        List<IEffect> list = [.. _effects];
        list.RemoveAt(index);
        Update([.. list]);
        return true;
    }

    /// <summary>位置を動かす。範囲外や同じ位置なら false。</summary>
    public bool Move(int from, int to)
    {
        IEffect[] current = _effects;
        if (from < 0 || from >= current.Length || to < 0 || to >= current.Length || from == to)
        {
            return false;
        }

        List<IEffect> list = [.. current];
        IEffect item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        Update([.. list]);
        return true;
    }

    /// <summary>並びをまるごと入れ替える。</summary>
    public void ReplaceAll(IEnumerable<IEffect> effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        Update([.. effects]);
    }

    /// <summary>全エフェクトの内部状態（残響など）を消す。</summary>
    public void Reset()
    {
        foreach (IEffect effect in _effects)
        {
            effect.Reset();
        }
    }

    /// <summary>音を包んで、並び順にエフェクトをかける。</summary>
    public ISampleProvider Attach(ISampleProvider input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new ChainSampleProvider(this, input);
    }

    /// <summary>サンプル列に並び順でエフェクトをかける（音声スレッド）。</summary>
    public void Process(Span<float> samples, int sampleRate, int channels)
    {
        foreach (IEffect effect in _effects)
        {
            effect.Prepare(sampleRate, channels);
            effect.Process(samples);
        }
    }

    private void Update(IEffect[] effects)
    {
        _effects = effects;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class ChainSampleProvider(EffectChain chain, ISampleProvider source) : ISampleProvider
    {
        public WaveFormat WaveFormat => source.WaveFormat;

        public int Read(Span<float> buffer)
        {
            int read = source.Read(buffer);
            chain.Process(buffer[..read], WaveFormat.SampleRate, WaveFormat.Channels);
            return read;
        }
    }
}
