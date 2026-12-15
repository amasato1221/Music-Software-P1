using MusicSoftware.Audio.Effects;
using MusicSoftware.Audio.Plugins;

namespace MusicSoftware.Sequencer.Mixing;

/// <summary>前回読んでからのピーク（振幅 0～）。</summary>
/// <param name="Channels">トラックと同じ順</param>
/// <param name="Buses">バスと同じ順</param>
/// <param name="Master">マスター</param>
/// <param name="Seconds">前回読んでから処理した音の長さ（秒。ピーク保持の時間に使う）</param>
/// <param name="MasterLufs">マスターの直近 3 秒のラウドネス（LUFS。まだ測れていなければ -∞）</param>
public sealed record MixerMeters(float[] Channels, float[] Buses, float Master, double Seconds = 0, double MasterLufs = double.NegativeInfinity);

/// <summary>
/// ミキサーの音の処理（ステレオ・インターリーブ）。トラックごとに
/// インサート → 音量・パン → マスターへ、送りはバスへ集め、バスのインサート・音量・パンを通してマスターへ混ぜる。
/// スレッドに対しては安全ではない。呼び出し側（<see cref="Engine.SequencePlayer"/>）がロックで守る。
/// VST3 エフェクトは <see cref="Apply"/> の中で読み込む（Apply は UI スレッドか書き出しのスレッドから呼ばれる）。
/// </summary>
public sealed class MixerEngine
{
    private readonly int _sampleRate;
    private readonly Func<string, IEffect?> _createEffect;
    private readonly IVst3Host _vst3Host;
    private readonly Dictionary<string, IEffect> _effects = new();
    private MixerSnapshot _snapshot = MixerSnapshot.Empty;
    private ChannelRuntime[] _channels = Array.Empty<ChannelRuntime>();
    private float[][] _busBuffers = Array.Empty<float[]>();
    private float[] _channelPeaks = Array.Empty<float>();
    private float[] _busPeaks = Array.Empty<float>();
    private float _masterPeak;
    private long _framesSinceTake;
    private readonly ShortTermLoudness _loudness;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="createEffect">種類のIDからエフェクトを作る（知らない種類は null）。null なら <see cref="EffectFactory.TryCreate"/></param>
    /// <param name="vst3Host">VST3 エフェクトの読み込みに使うホスト（null なら使えない扱いで素通し）</param>
    public MixerEngine(int sampleRate, Func<string, IEffect?>? createEffect = null, IVst3Host? vst3Host = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        _sampleRate = sampleRate;
        _createEffect = createEffect ?? (id => EffectFactory.TryCreate(id));
        _vst3Host = vst3Host ?? UnsupportedVst3Host.Instance;
        _loudness = new ShortTermLoudness(Math.Max(8000, sampleRate));
    }

    /// <summary>現在の設定</summary>
    public MixerSnapshot Snapshot => _snapshot;

    /// <summary>
    /// 設定を差し替える。同じ識別子・同じ種類のインサートは作り直さずに値だけ写す（残響を途切れさせない）。
    /// オートメーションで変えた値は設定の値に戻る。
    /// </summary>
    public void Apply(MixerSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var used = new HashSet<string>();
        foreach (ChannelState channel in snapshot.Channels)
        {
            PrepareInserts(channel.Inserts, used);
        }

        foreach (BusState bus in snapshot.Buses)
        {
            PrepareInserts(bus.Inserts, used);
        }

        // 使われなくなったエフェクトを捨てる（VST3 はプラグインを閉じる）
        string[] stale = _effects.Keys.Except(used).ToArray();
        foreach (string id in stale)
        {
            Release(_effects[id]);
            _effects.Remove(id);
        }

        _snapshot = snapshot;
        _channels = snapshot.Channels.Select(c => new ChannelRuntime(c)).ToArray();
        if (_busBuffers.Length != snapshot.Buses.Count)
        {
            _busBuffers = snapshot.Buses.Select(_ => Array.Empty<float>()).ToArray();
        }

        _channelPeaks = new float[snapshot.Channels.Count];
        _busPeaks = new float[snapshot.Buses.Count];
    }

    /// <summary>識別子のインサートのエフェクト（作れなかった・ないなら null）。</summary>
    public IEffect? FindEffect(string insertId) => _effects.GetValueOrDefault(insertId);

    /// <summary>
    /// トラックの音を混ぜて output に足す。
    /// </summary>
    /// <param name="output">足し込む先（ステレオ・インターリーブ）</param>
    /// <param name="readTrack">トラック番号と書き込み先を受け、そのトラックの音を書いて書いたサンプル数を返す</param>
    /// <param name="temp">作業用（output と同じ長さ以上）</param>
    public void Render(Span<float> output, ReadTrack readTrack, Span<float> temp)
    {
        int length = output.Length;
        Span<float> work = temp[..length];
        for (int b = 0; b < _busBuffers.Length; b++)
        {
            if (_busBuffers[b].Length < length)
            {
                _busBuffers[b] = new float[length];
            }

            _busBuffers[b].AsSpan(0, length).Clear();
        }

        for (int i = 0; i < _channels.Length; i++)
        {
            work.Clear();
            int read = Math.Min(readTrack(i, work), length);
            ChannelRuntime ch = _channels[i];
            ProcessInserts(ch.State.Inserts, work[..read]);
            if (!ch.State.Audible)
            {
                continue;
            }

            // 左右の掛け率（オートメーション中は区間の始めと終わりの間を直線でつなぐ）
            (float left, float right) = MixerMath.PanGains(ch.Pan);
            (float l0, float r0, float l1, float r1) = ch.HasRamp
                ? (ch.RampL0, ch.RampR0, ch.RampL1, ch.RampR1)
                : (ch.Volume * left, ch.Volume * right, ch.Volume * left, ch.Volume * right);
            for (int s = 0; s < ch.State.Sends.Count; s++)
            {
                SendState send = ch.State.Sends[s];
                float level = ch.SendLevels[s];
                if (send.PreFader)
                {
                    AddScaled(work[..read], _busBuffers[send.Bus], level, level);
                }
                else
                {
                    AddRamped(work[..read], _busBuffers[send.Bus], level * l0, level * r0, level * l1, level * r1, length / 2);
                }
            }

            _channelPeaks[i] = Math.Max(_channelPeaks[i], AddRamped(work[..read], output, l0, r0, l1, r1, length / 2));
        }

        for (int b = 0; b < _busBuffers.Length; b++)
        {
            BusState bus = _snapshot.Buses[b];
            Span<float> buffer = _busBuffers[b].AsSpan(0, length);
            ProcessInserts(bus.Inserts, buffer);
            if (bus.Mute)
            {
                continue;
            }

            (float left, float right) = MixerMath.PanGains(bus.Pan);
            _busPeaks[b] = Math.Max(_busPeaks[b], AddScaled(buffer, output, bus.Volume * left, bus.Volume * right));
        }

        float master = _snapshot.MasterVolume;
        float peak = 0;
        for (int s = 0; s < length; s++)
        {
            output[s] *= master;
            peak = Math.Max(peak, Math.Abs(output[s]));
        }

        _masterPeak = Math.Max(_masterPeak, peak);
        _framesSinceTake += length / 2;
        _loudness.Add(output[..length]);
    }

    /// <summary>
    /// 次の <see cref="Render"/> 1回分だけ、トラックの左右の掛け率（音量×パン）を区間の始め→終わりで直線的に変える。
    /// オートメーションの音量・パンに使う（つまみの音量・パンより優先）。範囲外のトラックは何もしない。
    /// </summary>
    public void SetGainRamp(int trackIndex, float left0, float right0, float left1, float right1)
    {
        if (trackIndex >= 0 && trackIndex < _channels.Length)
        {
            ChannelRuntime ch = _channels[trackIndex];
            (ch.HasRamp, ch.RampL0, ch.RampR0, ch.RampL1, ch.RampR1) = (true, left0, right0, left1, right1);
        }
    }

    /// <summary>トラックの掛け率をつまみ（または <see cref="SetNormalized"/>）の値に戻す。範囲外のトラックは何もしない。</summary>
    public void ClearGainRamp(int trackIndex)
    {
        if (trackIndex >= 0 && trackIndex < _channels.Length)
        {
            _channels[trackIndex].HasRamp = false;
        }
    }

    /// <summary>前回読んでからのピークを返し、0 に戻す。</summary>
    public MixerMeters TakeMeters()
    {
        var meters = new MixerMeters((float[])_channelPeaks.Clone(), (float[])_busPeaks.Clone(), _masterPeak, (double)_framesSinceTake / _sampleRate, _loudness.Lufs);
        Array.Clear(_channelPeaks);
        Array.Clear(_busPeaks);
        _masterPeak = 0;
        _framesSinceTake = 0;
        return meters;
    }

    /// <summary>VST3 などのエフェクトを閉じる（使い終わったとき）。閉じた後に Apply すれば作り直す。</summary>
    public void ReleaseEffects()
    {
        foreach (IEffect effect in _effects.Values)
        {
            Release(effect);
        }

        _effects.Clear();
    }

    /// <summary>残響などの内部状態をすべて消す（停止・移動のとき）。</summary>
    public void Reset()
    {
        foreach (IEffect effect in _effects.Values)
        {
            effect.Reset();
        }
    }

    /// <summary>トラックのオートメーションで動かせるパラメーター一覧。</summary>
    public IReadOnlyList<AutomatableParameter> GetAutomatableParameters(int trackIndex)
    {
        if (trackIndex < 0 || trackIndex >= _channels.Length)
        {
            return Array.Empty<AutomatableParameter>();
        }

        var list = new List<AutomatableParameter>
        {
            new(MixerParameterIds.TrackVolume, "音量", 0, 1, 0.8),
            new(MixerParameterIds.TrackPan, "パン", 0, 1, 0.5),
        };
        ChannelState channel = _channels[trackIndex].State;
        foreach (int bus in channel.Sends.Select(s => s.Bus).Distinct().Order())
        {
            list.Add(new(MixerParameterIds.SendLevel(bus), $"送り：{_snapshot.Buses[bus].Name}", 0, 1, 0));
        }

        for (int slot = 0; slot < channel.Inserts.Count; slot++)
        {
            if (FindEffect(channel.Inserts[slot].Id) is { } effect)
            {
                foreach (EffectParameter p in effect.Parameters)
                {
                    list.Add(new(MixerParameterIds.Insert(slot, p.Key), $"{slot + 1}. {effect.Name}：{p.Name}", p.Min, p.Max, p.Default));
                }
            }
        }

        return list;
    }

    /// <summary>正規化値でパラメーターを設定する（次の <see cref="Apply"/> まで有効）。</summary>
    public bool SetNormalized(int trackIndex, string parameterId, double normalized)
    {
        if (trackIndex < 0 || trackIndex >= _channels.Length || parameterId is null)
        {
            return false;
        }

        float value = (float)Math.Clamp(double.IsNaN(normalized) ? 0 : normalized, 0, 1);
        ChannelRuntime ch = _channels[trackIndex];
        if (parameterId == MixerParameterIds.TrackVolume)
        {
            ch.Volume = value;
            return true;
        }

        if (parameterId == MixerParameterIds.TrackPan)
        {
            ch.Pan = value;
            return true;
        }

        if (MixerParameterIds.TryParseSend(parameterId, out int bus))
        {
            bool found = false;
            for (int s = 0; s < ch.State.Sends.Count; s++)
            {
                if (ch.State.Sends[s].Bus == bus)
                {
                    ch.SendLevels[s] = value;
                    found = true;
                }
            }

            return found;
        }

        if (MixerParameterIds.TryParseInsert(parameterId, out int slot, out string key)
            && slot < ch.State.Inserts.Count
            && FindEffect(ch.State.Inserts[slot].Id) is { } effect
            && effect.Parameters.FirstOrDefault(p => p.Key == key) is { } parameter)
        {
            parameter.Value = parameter.Min + (value * (parameter.Max - parameter.Min));
            return true;
        }

        return false;
    }

    /// <summary>
    /// source の左右に掛け率を掛けて target に足し、足した音のピーク（絶対値の最大）を返す。
    /// </summary>
    internal static float AddScaled(ReadOnlySpan<float> source, Span<float> target, float left, float right)
    {
        float peak = 0;
        for (int s = 0; s + 1 < source.Length; s += 2)
        {
            float l = source[s] * left;
            float r = source[s + 1] * right;
            target[s] += l;
            target[s + 1] += r;
            peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r)));
        }

        return peak;
    }

    /// <summary>
    /// 掛け率を始め（l0, r0）から終わり（l1, r1）へ直線的に変えながら source を target に足し、足した音のピークを返す。
    /// frames は区間全体のフレーム数（source が短くても掛け率の進み方は区間に合わせる）。
    /// </summary>
    internal static float AddRamped(ReadOnlySpan<float> source, Span<float> target, float l0, float r0, float l1, float r1, int frames)
    {
        if (l0 == l1 && r0 == r1)
        {
            return AddScaled(source, target, l0, r0);
        }

        float peak = 0;
        for (int s = 0; s + 1 < source.Length; s += 2)
        {
            float k = frames > 1 ? (float)(s / 2) / frames : 0f;
            float l = source[s] * (l0 + ((l1 - l0) * k));
            float r = source[s + 1] * (r0 + ((r1 - r0) * k));
            target[s] += l;
            target[s + 1] += r;
            peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r)));
        }

        return peak;
    }

    private void PrepareInserts(IReadOnlyList<InsertState> inserts, HashSet<string> used)
    {
        foreach (InsertState insert in inserts)
        {
            if (!used.Add(insert.Id))
            {
                continue;
            }

            _effects.TryGetValue(insert.Id, out IEffect? effect);
            if (effect is null || !IsSameEffect(effect, insert))
            {
                if (effect is not null)
                {
                    Release(effect);
                }

                effect = CreateEffect(insert);
                if (effect is null)
                {
                    _effects.Remove(insert.Id);
                    continue;
                }

                effect.Prepare(_sampleRate, 2);
                if (effect is Vst3Effect plugin)
                {
                    // 読み込めなくても素通しで続ける（理由は LastError に残り、画面に出す）
                    plugin.EnsureLoaded(_sampleRate);
                }

                _effects[insert.Id] = effect;
            }

            effect.Enabled = insert.Enabled;
            foreach (EffectParameter p in effect.Parameters)
            {
                p.Value = insert.Parameters.TryGetValue(p.Key, out float v) ? v : p.Default;
            }
        }
    }

    /// <summary>作ってあるエフェクトをそのまま使えるか（種類が同じで、VST3 なら同じプラグイン）。</summary>
    private static bool IsSameEffect(IEffect effect, InsertState insert) =>
        effect.TypeId == insert.TypeId
        && (effect is not Vst3Effect plugin || (insert.Plugin is { } p && plugin.PluginPath == p.Path));

    private static void Release(IEffect effect) => (effect as IDisposable)?.Dispose();

    /// <summary>インサートのエフェクトを作る（VST3 は場所の情報がなければ null）。</summary>
    private IEffect? CreateEffect(InsertState insert)
    {
        if (insert.TypeId != Vst3Effect.Id)
        {
            return _createEffect(insert.TypeId);
        }

        return insert.Plugin is { IsValid: true } p
            ? new Vst3Effect(_vst3Host, p.Path, p.ClassId, p.Name, p.GetStateBytes())
            : null;
    }

    private void ProcessInserts(IReadOnlyList<InsertState> inserts, Span<float> samples)
    {
        foreach (InsertState insert in inserts)
        {
            if (_effects.TryGetValue(insert.Id, out IEffect? effect) && effect.Enabled)
            {
                effect.Process(samples);
            }
        }
    }

    /// <summary>トラックの音を書き込む。</summary>
    /// <param name="track">トラック番号</param>
    /// <param name="buffer">書き込み先（ステレオ・インターリーブ）</param>
    /// <returns>書いたサンプル数</returns>
    public delegate int ReadTrack(int track, Span<float> buffer);

    /// <summary>トラック1つの、オートメーションで変わる値。</summary>
    private sealed class ChannelRuntime
    {
        public ChannelRuntime(ChannelState state)
        {
            State = state;
            Volume = state.Volume;
            Pan = state.Pan;
            SendLevels = state.Sends.Select(s => s.Level).ToArray();
        }

        public ChannelState State { get; }

        public float Volume { get; set; }

        public float Pan { get; set; }

        public float[] SendLevels { get; }

        public bool HasRamp { get; set; }

        public float RampL0 { get; set; }

        public float RampR0 { get; set; }

        public float RampL1 { get; set; }

        public float RampR1 { get; set; }
    }
}
