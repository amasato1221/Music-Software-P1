using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Mixing;

/// <summary>
/// グループの連動。同じグループ番号（1以上）のトラックは、音量を同じ比率で動かし、ミュート・ソロを揃える。
/// グループ番号 0 のトラックは自分だけが変わる。
/// </summary>
public static class MixerGroups
{
    /// <summary>index のトラックと連動するトラックの番号（自分を含む、番号順）。</summary>
    public static IReadOnlyList<int> Members(IReadOnlyList<SequencerTrack> tracks, int index)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, tracks.Count);
        int group = tracks[index].Group;
        if (group <= 0)
        {
            return new[] { index };
        }

        var result = new List<int>();
        for (int i = 0; i < tracks.Count; i++)
        {
            if (tracks[i].Group == group)
            {
                result.Add(i);
            }
        }

        return result;
    }

    /// <summary>
    /// 音量を変える。連動するトラックは同じ比率（dB で同じ量）だけ動かす。
    /// 元の音量が 0 のときは比率が決まらないため、連動するトラックも同じ値にする。
    /// </summary>
    /// <returns>変わったトラックの番号</returns>
    public static IReadOnlyList<int> SetVolume(IReadOnlyList<SequencerTrack> tracks, int index, float volume)
    {
        IReadOnlyList<int> members = Members(tracks, index);
        float oldValue = tracks[index].Volume;
        float newValue = Math.Clamp(volume, 0f, 1f);
        var changed = new List<int>();
        foreach (int i in members)
        {
            SequencerTrack track = tracks[i];
            float next = i == index || oldValue <= 0f ? newValue : Math.Clamp(track.Volume * newValue / oldValue, 0f, 1f);
            if (Math.Abs(track.Volume - next) > 1e-6f)
            {
                track.Volume = next;
                changed.Add(i);
            }
        }

        return changed;
    }

    /// <summary>ミュートを揃える。</summary>
    /// <returns>変わったトラックの番号</returns>
    public static IReadOnlyList<int> SetMute(IReadOnlyList<SequencerTrack> tracks, int index, bool mute) =>
        Apply(tracks, index, t => t.Mute != mute, t => t.Mute = mute);

    /// <summary>ソロを揃える。</summary>
    /// <returns>変わったトラックの番号</returns>
    public static IReadOnlyList<int> SetSolo(IReadOnlyList<SequencerTrack> tracks, int index, bool solo) =>
        Apply(tracks, index, t => t.Solo != solo, t => t.Solo = solo);

    /// <summary>グループ番号を範囲内（0～上限）に収める。</summary>
    public static int ClampGroup(int group) => Math.Clamp(group, 0, SequencerTrack.MaxGroup);

    private static List<int> Apply(IReadOnlyList<SequencerTrack> tracks, int index, Func<SequencerTrack, bool> differs, Action<SequencerTrack> apply)
    {
        var changed = new List<int>();
        foreach (int i in Members(tracks, index))
        {
            if (differs(tracks[i]))
            {
                apply(tracks[i]);
                changed.Add(i);
            }
        }

        return changed;
    }
}
