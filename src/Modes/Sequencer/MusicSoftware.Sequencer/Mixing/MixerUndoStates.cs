using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Mixing;

/// <summary>送り1つの値（元に戻す用に、送りの中身を値として覚える）。</summary>
/// <param name="Bus">送り先のバスの番号</param>
/// <param name="Level">送る量</param>
/// <param name="PreFader">フェーダーの前から送るか</param>
public readonly record struct SendValue(int Bus, float Level, bool PreFader);

/// <summary>トラック1本の送りの状態（元に戻す・やり直しで書き戻す）。</summary>
public sealed class TrackSendsState
{
    private readonly SendValue[] _sends;

    private TrackSendsState(SequencerTrack track, SendValue[] sends)
    {
        Track = track;
        _sends = sends;
    }

    /// <summary>トラック</summary>
    public SequencerTrack Track { get; }

    /// <summary>覚えた送り（並びもそのまま）</summary>
    public IReadOnlyList<SendValue> Sends => _sends;

    /// <summary>今の送りを覚える。</summary>
    public static TrackSendsState Capture(SequencerTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return new TrackSendsState(track, track.Sends.Select(s => new SendValue(s.Bus, s.Level, s.PreFader)).ToArray());
    }

    /// <summary>覚えた送りに戻す（送りの一覧を作り直す）。</summary>
    public void Restore() =>
        Track.Sends = _sends.Select(s => new TrackSend { Bus = s.Bus, Level = s.Level, PreFader = s.PreFader }).ToList();
}

/// <summary>
/// バスの並びと全トラックの送りの状態（バスの追加・削除を元に戻す用）。
/// バスの削除では送りの消去・番号の詰め直しも起きるため、まとめて覚えて書き戻す。
/// バスは同じもの（設定・インサートを含む）を並べ直すので、削除を元に戻すと元の設定のバスが戻る。
/// </summary>
public sealed class MixerRouting
{
    private readonly SequencerProject _project;
    private readonly MixerBus[] _buses;
    private readonly TrackSendsState[] _sends;

    private MixerRouting(SequencerProject project, MixerBus[] buses, TrackSendsState[] sends)
    {
        _project = project;
        _buses = buses;
        _sends = sends;
    }

    /// <summary>覚えたバス（並び順）</summary>
    public IReadOnlyList<MixerBus> Buses => _buses;

    /// <summary>今のバスの並びと全トラックの送りを覚える。</summary>
    public static MixerRouting Capture(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new MixerRouting(project, project.Mixer.Buses.ToArray(), project.Tracks.Select(TrackSendsState.Capture).ToArray());
    }

    /// <summary>覚えた状態に戻す。</summary>
    public void Restore()
    {
        List<MixerBus> buses = _project.Mixer.Buses;
        buses.Clear();
        buses.AddRange(_buses);
        foreach (TrackSendsState sends in _sends)
        {
            sends.Restore();
        }
    }
}
