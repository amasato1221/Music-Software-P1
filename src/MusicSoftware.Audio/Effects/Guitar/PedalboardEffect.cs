namespace MusicSoftware.Audio.Effects.Guitar;

/// <summary>
/// ペダルボード。ペダル（エフェクト）を並べた系統 A と B を持つ。
/// 直列では A→B の順に通し、デュアルでは入力を2つに分けて A と B に別々に通してから混ぜる。
/// ペダルボードの中にペダルボードは入れられない。
/// </summary>
public sealed class PedalboardEffect : EffectBase
{
    /// <summary>種類のID</summary>
    public const string Id = "pedalboard";

    /// <summary>モードの名前</summary>
    public static IReadOnlyList<string> ModeNames { get; } = ["直列（A→B）", "デュアル（AとBを並列）"];

    private readonly PedalBranch[] _branches = [new PedalBranch("A"), new PedalBranch("B")];
    private float[] _work = Array.Empty<float>();

    /// <summary>作成する。</summary>
    public PedalboardEffect()
        : base(Id, "ペダルボード",
            new EffectParameter
            {
                Key = "mode", Name = "つなぎ方", Min = 0, Max = 1, Default = 0, Labels = ModeNames.ToArray(),
            },
            new EffectParameter { Key = "balance", Name = "Bの割合（デュアル）", Min = 0, Max = 100, Default = 50, Unit = "%" },
            new EffectParameter { Key = "output", Name = "出力", Min = -24, Max = 12, Default = 0, Unit = "dB" })
    {
    }

    /// <summary>系統（A, B の順）</summary>
    public IReadOnlyList<PedalBranch> Branches => _branches;

    /// <summary>系統 A</summary>
    public PedalBranch A => _branches[0];

    /// <summary>系統 B</summary>
    public PedalBranch B => _branches[1];

    /// <summary>デュアル（並列）かどうか</summary>
    public bool IsDual => MathF.Round(Param(0)) >= 1;

    /// <summary>ペダルとして追加できる種類（ペダルボード以外）</summary>
    public static IReadOnlyList<EffectTypeInfo> PedalTypes => EffectFactory.Types.Where(t => CanUseAsPedal(t.TypeId)).ToArray();

    /// <summary>ペダルとして使えるか（ペダルボードの入れ子は不可）。</summary>
    public static bool CanUseAsPedal(string? typeId) => typeId is not null && typeId != Id;

    /// <inheritdoc />
    public override double TailSeconds => IsDual
        ? Math.Max(A.TailSeconds, B.TailSeconds)
        : A.TailSeconds + B.TailSeconds;

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (PedalBranch branch in _branches)
        {
            branch.Reset();
        }
    }

    /// <summary>
    /// 試聴用の写しで使う：元のペダルボードと同じ並び・ON/OFF・つまみの値にする。
    /// ペダルは元とは別に作る（残響などの内部状態を分けるため）。音声スレッドから呼ばれる。
    /// </summary>
    public void MirrorFrom(PedalboardEffect original)
    {
        ArgumentNullException.ThrowIfNull(original);
        for (int b = 0; b < _branches.Length; b++)
        {
            _branches[b].MirrorFrom(original._branches[b]);
        }
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        // ペダルは Process のたびに Prepare する
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        float output = DbToGain(Param(2));
        if (!IsDual)
        {
            A.Process(samples, SampleRate, Channels);
            B.Process(samples, SampleRate, Channels);
        }
        else
        {
            if (_work.Length < samples.Length)
            {
                _work = new float[samples.Length];
            }

            Span<float> other = _work.AsSpan(0, samples.Length);
            samples.CopyTo(other);
            A.Process(samples, SampleRate, Channels);
            B.Process(other, SampleRate, Channels);
            float balance = Param(1) / 100f;
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = Blend(samples[i], other[i], balance);
            }
        }

        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] *= output;
        }
    }
}

/// <summary>
/// ペダルボードの系統1つ（ペダルを順に並べたもの）。並びの変更は UI スレッド、音の処理は音声スレッドで行うため、
/// 変更のたびに配列を作り直してロックなしで読めるようにしている。
/// </summary>
public sealed class PedalBranch
{
    private volatile IEffect[] _pedals = Array.Empty<IEffect>();
    private Dictionary<IEffect, IEffect?> _mirror = new(ReferenceEqualityComparer.Instance);
    private IEffect[]? _mirroredFrom;

    /// <summary>作成する。</summary>
    public PedalBranch(string name)
    {
        Name = name;
    }

    /// <summary>並びが変わったときに発生する（UI スレッド）。</summary>
    public event EventHandler? Changed;

    /// <summary>名前（"A" / "B"）</summary>
    public string Name { get; }

    /// <summary>今の並び</summary>
    public IReadOnlyList<IEffect> Pedals => _pedals;

    /// <summary>入力が終わったあとも音が残る長さ（有効なペダルの合計、秒）</summary>
    public double TailSeconds => _pedals.Where(p => p.Enabled).Sum(p => p.TailSeconds);

    /// <summary>末尾に追加する。ペダルボードは追加できない（ArgumentException）。</summary>
    public void Add(IEffect pedal)
    {
        ArgumentNullException.ThrowIfNull(pedal);
        if (!PedalboardEffect.CanUseAsPedal(pedal.TypeId))
        {
            throw new ArgumentException("ペダルボードの中にペダルボードは入れられません。", nameof(pedal));
        }

        Update([.. _pedals, pedal]);
    }

    /// <summary>取り除く。並びになければ false。</summary>
    public bool Remove(IEffect pedal)
    {
        int index = Array.IndexOf(_pedals, pedal);
        if (index < 0)
        {
            return false;
        }

        List<IEffect> list = [.. _pedals];
        list.RemoveAt(index);
        Update([.. list]);
        return true;
    }

    /// <summary>位置を動かす。範囲外や同じ位置なら false。</summary>
    public bool Move(int from, int to)
    {
        IEffect[] current = _pedals;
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

    /// <summary>並びをまるごと入れ替える。ペダルボードは飛ばす。</summary>
    public void ReplaceAll(IEnumerable<IEffect> pedals)
    {
        ArgumentNullException.ThrowIfNull(pedals);
        Update(pedals.Where(p => p is not null && PedalboardEffect.CanUseAsPedal(p.TypeId)).ToArray());
    }

    /// <summary>全ペダルの内部状態を消す。</summary>
    public void Reset()
    {
        foreach (IEffect pedal in _pedals)
        {
            pedal.Reset();
        }
    }

    /// <summary>サンプル列に並び順でペダルをかける（音声スレッド）。</summary>
    public void Process(Span<float> samples, int sampleRate, int channels)
    {
        foreach (IEffect pedal in _pedals)
        {
            pedal.Prepare(sampleRate, channels);
            pedal.Process(samples);
        }
    }

    /// <summary>元の系統と同じ並び・ON/OFF・値の写しにする（同じペダルの写しは使い回す）。</summary>
    internal void MirrorFrom(PedalBranch original)
    {
        IEffect[] originals = original._pedals;
        if (!ReferenceEquals(originals, _mirroredFrom))
        {
            var next = new Dictionary<IEffect, IEffect?>(ReferenceEqualityComparer.Instance);
            foreach (IEffect o in originals)
            {
                next[o] = _mirror.TryGetValue(o, out IEffect? existing) ? existing : EffectFactory.TryCreate(o.TypeId);
            }

            _mirror = next;
            _mirroredFrom = originals;
            _pedals = originals.Select(o => next[o]).OfType<IEffect>().ToArray();
        }

        foreach (IEffect o in originals)
        {
            IEffect? copy = _mirror[o];
            if (copy is null)
            {
                continue;
            }

            copy.Enabled = o.Enabled;
            int count = Math.Min(copy.Parameters.Count, o.Parameters.Count);
            for (int i = 0; i < count; i++)
            {
                copy.Parameters[i].Value = o.Parameters[i].Value;
            }
        }
    }

    private void Update(IEffect[] pedals)
    {
        _pedals = pedals;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
