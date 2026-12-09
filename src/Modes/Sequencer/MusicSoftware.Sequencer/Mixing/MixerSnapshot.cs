using MusicSoftware.Audio.Plugins;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Mixing;

/// <summary>インサートエフェクト1つの写し。</summary>
/// <param name="Id">識別子</param>
/// <param name="TypeId">種類のID</param>
/// <param name="Enabled">有効か</param>
/// <param name="Parameters">パラメーターの値（キー → 値）</param>
/// <param name="Plugin">VST3 エフェクトの場所・設定（内蔵エフェクトは null）</param>
public sealed record InsertState(string Id, string TypeId, bool Enabled, IReadOnlyDictionary<string, float> Parameters, Vst3PluginReference? Plugin = null);

/// <summary>バスへの送り1つの写し。</summary>
/// <param name="Bus">送り先のバスの番号</param>
/// <param name="Level">送る量（0～1）</param>
/// <param name="PreFader">フェーダーの前から送るか</param>
public readonly record struct SendState(int Bus, float Level, bool PreFader);

/// <summary>トラック1つのミキサー設定の写し。</summary>
/// <param name="Volume">音量（0～1）</param>
/// <param name="Pan">パン（0～1）</param>
/// <param name="Audible">鳴らすか（ミュート・ソロを反映済み）</param>
/// <param name="Inserts">インサート（上から順）</param>
/// <param name="Sends">送り</param>
public sealed record ChannelState(float Volume, float Pan, bool Audible, IReadOnlyList<InsertState> Inserts, IReadOnlyList<SendState> Sends);

/// <summary>バス1本の写し。</summary>
/// <param name="Name">名前</param>
/// <param name="Volume">音量（0～1）</param>
/// <param name="Pan">パン（0～1）</param>
/// <param name="Mute">ミュート</param>
/// <param name="Inserts">インサート（上から順）</param>
public sealed record BusState(string Name, float Volume, float Pan, bool Mute, IReadOnlyList<InsertState> Inserts);

/// <summary>
/// 再生エンジンに渡すミキサー設定の写し（作成後は変更しない）。
/// 編集のたびに作り直すことで、音声スレッドが編集中のデータに触れないようにする。
/// </summary>
public sealed class MixerSnapshot
{
    private MixerSnapshot(ChannelState[] channels, BusState[] buses, float masterVolume)
    {
        Channels = channels;
        Buses = buses;
        MasterVolume = masterVolume;
    }

    /// <summary>空の写し（トラックもバスもなく、マスターは 0dB）</summary>
    public static MixerSnapshot Empty { get; } = new(Array.Empty<ChannelState>(), Array.Empty<BusState>(), 1f);

    /// <summary>トラックと同じ順のチャンネル</summary>
    public IReadOnlyList<ChannelState> Channels { get; }

    /// <summary>バス</summary>
    public IReadOnlyList<BusState> Buses { get; }

    /// <summary>マスター音量（0～1）</summary>
    public float MasterVolume { get; }

    /// <summary>プロジェクトから作る。</summary>
    /// <param name="project">プロジェクト</param>
    /// <param name="audible">トラックと同じ順の「鳴らすか」</param>
    public static MixerSnapshot Build(SequencerProject project, IReadOnlyList<bool> audible)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(audible);
        if (audible.Count != project.Tracks.Count)
        {
            throw new ArgumentException("「鳴らすか」の数がトラックの数と違います。", nameof(audible));
        }

        MixerSettings mixer = project.Mixer ?? new MixerSettings();
        List<MixerBus> buses = mixer.Buses ?? new List<MixerBus>();
        int busCount = Math.Min(buses.Count, MixerSettings.MaxBuses);
        var channels = new ChannelState[project.Tracks.Count];
        for (int i = 0; i < channels.Length; i++)
        {
            SequencerTrack track = project.Tracks[i];
            SendState[] sends = (track.Sends ?? new List<TrackSend>())
                .Where(s => s is not null && s.Bus >= 0 && s.Bus < busCount && s.Level > 0)
                .Select(s => new SendState(s.Bus, Math.Clamp(s.Level, 0f, 1f), s.PreFader))
                .ToArray();
            channels[i] = new ChannelState(Math.Clamp(track.Volume, 0f, 1f), Math.Clamp(track.Pan, 0f, 1f), audible[i], CopyInserts(track.Inserts), sends);
        }

        var busStates = new BusState[busCount];
        for (int b = 0; b < busCount; b++)
        {
            MixerBus bus = buses[b];
            busStates[b] = new BusState(bus.Name ?? "", Math.Clamp(bus.Volume, 0f, 1f), Math.Clamp(bus.Pan, 0f, 1f), bus.Mute, CopyInserts(bus.Inserts));
        }

        return new MixerSnapshot(channels, busStates, Math.Clamp(mixer.MasterVolume, 0f, 1f));
    }

    private static InsertState[] CopyInserts(List<InsertSlot>? inserts) =>
        (inserts ?? new List<InsertSlot>())
            .Where(s => s is not null && !string.IsNullOrEmpty(s.TypeId))
            .Take(InsertSlot.MaxPerChannel)
            .Select(s => new InsertState(s.Id ?? "", s.TypeId, s.Enabled, new Dictionary<string, float>(s.Parameters ?? new Dictionary<string, float>()), s.Plugin?.Clone()))
            .ToArray();
}
