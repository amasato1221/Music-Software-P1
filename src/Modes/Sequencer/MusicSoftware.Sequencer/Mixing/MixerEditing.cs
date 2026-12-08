using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Mixing;

/// <summary>ミキサーの設定の編集（バスの追加・削除、送り、インサートの並べ替え）と、読み込み時の値の修正。</summary>
public static class MixerEditing
{
    /// <summary>バスを追加する。上限なら追加せず -1。</summary>
    /// <returns>追加したバスの番号</returns>
    public static int AddBus(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        List<MixerBus> buses = project.Mixer.Buses;
        if (buses.Count >= MixerSettings.MaxBuses)
        {
            return -1;
        }

        buses.Add(new MixerBus { Name = $"バス {buses.Count + 1}" });
        return buses.Count - 1;
    }

    /// <summary>
    /// バスを削除する。そのバスへの送りも消し、後ろのバスへの送りは番号を1つ詰める。
    /// </summary>
    /// <returns>削除できたら true</returns>
    public static bool RemoveBus(SequencerProject project, int index)
    {
        ArgumentNullException.ThrowIfNull(project);
        List<MixerBus> buses = project.Mixer.Buses;
        if (index < 0 || index >= buses.Count)
        {
            return false;
        }

        buses.RemoveAt(index);
        foreach (SequencerTrack track in project.Tracks)
        {
            track.Sends.RemoveAll(s => s.Bus == index);
            foreach (TrackSend send in track.Sends.Where(s => s.Bus > index))
            {
                send.Bus--;
            }
        }

        return true;
    }

    /// <summary>トラックのバスへの送りを探す（なければ null）。</summary>
    public static TrackSend? FindSend(SequencerTrack track, int bus)
    {
        ArgumentNullException.ThrowIfNull(track);
        return track.Sends.FirstOrDefault(s => s.Bus == bus);
    }

    /// <summary>送る量を設定する。送りがなければ作る。</summary>
    /// <returns>値が変わったら true</returns>
    public static bool SetSendLevel(SequencerTrack track, int bus, float level)
    {
        ArgumentNullException.ThrowIfNull(track);
        float value = Math.Clamp(level, 0f, 1f);
        TrackSend? send = FindSend(track, bus);
        if (send is null)
        {
            if (value <= 0f)
            {
                return false;
            }

            track.Sends.Add(new TrackSend { Bus = bus, Level = value });
            return true;
        }

        if (Math.Abs(send.Level - value) <= 1e-6f)
        {
            return false;
        }

        send.Level = value;
        return true;
    }

    /// <summary>フェーダーの前から送るかを設定する。送りがなければ量 0 で作る。</summary>
    /// <returns>値が変わったら true</returns>
    public static bool SetSendPreFader(SequencerTrack track, int bus, bool preFader)
    {
        ArgumentNullException.ThrowIfNull(track);
        TrackSend? send = FindSend(track, bus);
        if (send is null)
        {
            track.Sends.Add(new TrackSend { Bus = bus, PreFader = preFader });
            return true;
        }

        if (send.PreFader == preFader)
        {
            return false;
        }

        send.PreFader = preFader;
        return true;
    }

    /// <summary>インサートを末尾に追加する。上限か、種類が空なら追加せず null。</summary>
    public static InsertSlot? AddInsert(List<InsertSlot> inserts, string typeId)
    {
        ArgumentNullException.ThrowIfNull(inserts);
        if (inserts.Count >= InsertSlot.MaxPerChannel || string.IsNullOrEmpty(typeId))
        {
            return null;
        }

        var slot = new InsertSlot { TypeId = typeId };
        inserts.Add(slot);
        return slot;
    }

    /// <summary>インサートの順番を入れ替える（from の位置のものを to の位置へ移す）。</summary>
    /// <returns>動かせたら true</returns>
    public static bool MoveInsert(List<InsertSlot> inserts, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(inserts);
        if (from < 0 || from >= inserts.Count || to < 0 || to >= inserts.Count || from == to)
        {
            return false;
        }

        InsertSlot slot = inserts[from];
        inserts.RemoveAt(from);
        inserts.Insert(to, slot);
        return true;
    }

    /// <summary>
    /// 読み込んだミキサーの設定を直す：null を空に、範囲外の値を範囲内に、上限を超えた分・壊れた送りやインサートを取り除く。
    /// </summary>
    public static void Normalize(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.Mixer ??= new MixerSettings();
        MixerSettings mixer = project.Mixer;
        mixer.MasterVolume = Math.Clamp(float.IsNaN(mixer.MasterVolume) ? 1f : mixer.MasterVolume, 0f, 1f);
        mixer.Buses = (mixer.Buses ?? new List<MixerBus>()).Where(b => b is not null).Take(MixerSettings.MaxBuses).ToList();
        var ids = new HashSet<string>();
        foreach (MixerBus bus in mixer.Buses)
        {
            bus.Name ??= "バス";
            bus.Volume = Math.Clamp(bus.Volume, 0f, 1f);
            bus.Pan = Math.Clamp(bus.Pan, 0f, 1f);
            bus.Inserts = NormalizeInserts(bus.Inserts, ids);
        }

        int busCount = mixer.Buses.Count;
        foreach (SequencerTrack track in project.Tracks)
        {
            track.Group = MixerGroups.ClampGroup(track.Group);
            track.Inserts = NormalizeInserts(track.Inserts, ids);
            var seen = new HashSet<int>();
            track.Sends = (track.Sends ?? new List<TrackSend>())
                .Where(s => s is not null && s.Bus >= 0 && s.Bus < busCount && seen.Add(s.Bus))
                .ToList();
            foreach (TrackSend send in track.Sends)
            {
                send.Level = Math.Clamp(send.Level, 0f, 1f);
            }
        }
    }

    private static List<InsertSlot> NormalizeInserts(List<InsertSlot>? inserts, HashSet<string> ids)
    {
        List<InsertSlot> result = (inserts ?? new List<InsertSlot>())
            .Where(s => s is not null && !string.IsNullOrEmpty(s.TypeId))
            .Take(InsertSlot.MaxPerChannel)
            .ToList();
        foreach (InsertSlot slot in result)
        {
            // 識別子が空・重複しているときは振り直す（残響の引き継ぎがほかのインサートと混ざらないように）
            if (string.IsNullOrEmpty(slot.Id) || !ids.Add(slot.Id))
            {
                slot.Id = Guid.NewGuid().ToString("N");
                ids.Add(slot.Id);
            }

            slot.Parameters ??= new Dictionary<string, float>();
        }

        return result;
    }
}
