using MusicSoftware.Audio.Effects.Guitar;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Effects;

/// <summary>
/// 試聴用：画面のエフェクトチェーンと同じ並び・ON/OFF・つまみの値で、別のエフェクトを使って音にかける。
/// モニターと同時に鳴らしてもよいように、残響などの内部状態は元のチェーンと分ける。
/// 並び・ON/OFF・つまみの値は Read のたびに元のチェーンから写すので、試聴中に変えてもすぐ反映される。
/// Read は音声スレッドの1か所からだけ呼ばれる。
/// </summary>
/// <param name="chain">元のエフェクトチェーン（画面で操作しているもの）</param>
/// <param name="source">試聴する音</param>
/// <param name="isEnabled">エフェクトをかけるか（false なら素通し。試聴中に切り替えてよい）</param>
public sealed class MirroredEffectChainSampleProvider(EffectChain chain, ISampleProvider source, Func<bool> isEnabled) : ISampleProvider
{
    private readonly EffectChain _chain = chain ?? throw new ArgumentNullException(nameof(chain));
    private readonly ISampleProvider _source = source ?? throw new ArgumentNullException(nameof(source));
    private readonly Func<bool> _isEnabled = isEnabled ?? throw new ArgumentNullException(nameof(isEnabled));
    private Dictionary<IEffect, IEffect?> _copies = new(ReferenceEqualityComparer.Instance);
    private IReadOnlyList<IEffect>? _mirroredList;
    private bool _wasEnabled;

    /// <inheritdoc />
    public WaveFormat WaveFormat => _source.WaveFormat;

    /// <summary>今使っている写し（元のエフェクトの並び順。作れなかったものは null）。確認用。</summary>
    internal IReadOnlyList<IEffect?> Copies => (_mirroredList ?? Array.Empty<IEffect>()).Select(e => _copies[e]).ToList();

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int read = _source.Read(buffer);
        bool enabled = _isEnabled();
        if (enabled && !_wasEnabled)
        {
            // OFF→ON のときは、前に ON だったときの残響を鳴らさない
            foreach (IEffect? copy in _copies.Values)
            {
                copy?.Reset();
            }
        }

        _wasEnabled = enabled;
        if (!enabled || read == 0)
        {
            return read;
        }

        IReadOnlyList<IEffect> originals = Sync();
        Span<float> samples = buffer[..read];
        foreach (IEffect original in originals)
        {
            IEffect? copy = _copies[original];
            if (copy is null)
            {
                continue;
            }

            copy.Prepare(WaveFormat.SampleRate, WaveFormat.Channels);
            copy.Process(samples);
        }

        return read;
    }

    /// <summary>並びが変わっていれば写しを作り直し（同じエフェクトの写しは使い回す）、ON/OFF とつまみの値を写す。</summary>
    private IReadOnlyList<IEffect> Sync()
    {
        IReadOnlyList<IEffect> originals = _chain.Effects;
        if (!ReferenceEquals(originals, _mirroredList))
        {
            var next = new Dictionary<IEffect, IEffect?>(ReferenceEqualityComparer.Instance);
            foreach (IEffect original in originals)
            {
                next[original] = _copies.TryGetValue(original, out IEffect? existing)
                    ? existing
                    : EffectFactory.TryCreate(original.TypeId);
            }

            _copies = next;
            _mirroredList = originals;
        }

        foreach (IEffect original in originals)
        {
            IEffect? copy = _copies[original];
            if (copy is null)
            {
                continue;
            }

            copy.Enabled = original.Enabled;
            int count = Math.Min(copy.Parameters.Count, original.Parameters.Count);
            for (int i = 0; i < count; i++)
            {
                copy.Parameters[i].Value = original.Parameters[i].Value;
            }

            // ペダルボードは中のペダルの並び・値も写す
            if (copy is PedalboardEffect copyBoard && original is PedalboardEffect originalBoard)
            {
                copyBoard.MirrorFrom(originalBoard);
            }
        }

        return originals;
    }
}
