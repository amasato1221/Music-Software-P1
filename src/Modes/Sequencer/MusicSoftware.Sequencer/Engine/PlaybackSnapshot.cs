using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Engine;

/// <summary>再生用のトラック情報（作成後は変更しない）。</summary>
/// <param name="Synth">鳴らす楽器</param>
/// <param name="Audible">鳴らすか（ミュート・ソロを反映済み）</param>
/// <param name="Volume">音量（0～1）</param>
/// <param name="Pan">パン（0～1）</param>
public sealed record PlaybackTrack(ISynthesizer Synth, bool Audible, float Volume, float Pan);

/// <summary>再生で送るイベント（ノートオン／オフ）。</summary>
/// <param name="Tick">位置</param>
/// <param name="Track">トラック番号</param>
/// <param name="Note">ノート番号</param>
/// <param name="Velocity">強さ（0～1）</param>
/// <param name="IsOn">ノートオンなら true</param>
public readonly record struct ScheduledEvent(long Tick, int Track, int Note, float Velocity, bool IsOn);

/// <summary>
/// 再生エンジンに渡すソングデータの写し。編集のたびに作り直して差し替えることで、
/// 音声スレッドが編集中のデータに触れないようにする。
/// </summary>
public sealed class PlaybackSnapshot
{
    private PlaybackSnapshot(PlaybackTrack[] tracks, ScheduledEvent[] events, long endTick, bool loopActive, long loopStart, long loopEnd, MixerSnapshot mixer)
    {
        Tracks = tracks;
        Mixer = mixer;
        Events = events;
        EndTick = endTick;
        LoopActive = loopActive;
        LoopStart = loopStart;
        LoopEnd = loopEnd;
    }

    /// <summary>空の写し</summary>
    public static PlaybackSnapshot Empty { get; } = new(Array.Empty<PlaybackTrack>(), Array.Empty<ScheduledEvent>(), 0, false, 0, 0, MixerSnapshot.Empty);

    /// <summary>トラック</summary>
    public IReadOnlyList<PlaybackTrack> Tracks { get; }

    /// <summary>ミキサーの設定（トラックと同じ順のチャンネル、バス、マスター）</summary>
    public MixerSnapshot Mixer { get; }

    /// <summary>位置順のイベント（同じ位置ではノートオフが先）</summary>
    public IReadOnlyList<ScheduledEvent> Events { get; }

    /// <summary>最後のノートの終わり</summary>
    public long EndTick { get; }

    /// <summary>ループするか</summary>
    public bool LoopActive { get; }

    /// <summary>ループの開始</summary>
    public long LoopStart { get; }

    /// <summary>ループの終了</summary>
    public long LoopEnd { get; }

    /// <summary>ミュートとソロからトラックを鳴らすか決める。ミュートはソロより優先。</summary>
    /// <param name="mute">ミュート</param>
    /// <param name="anySolo">ソロのトラックが1つでもあるか</param>
    /// <param name="solo">このトラックがソロか</param>
    public static bool IsAudible(bool mute, bool anySolo, bool solo) => !mute && (!anySolo || solo);

    /// <summary>プロジェクトから作る。</summary>
    /// <param name="project">プロジェクト</param>
    /// <param name="synths">トラックと同じ順の楽器</param>
    /// <param name="ignoreLoop">ループを無視するか（WAV 書き出し用）</param>
    public static PlaybackSnapshot Build(SequencerProject project, IReadOnlyList<ISynthesizer> synths, bool ignoreLoop = false)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(synths);
        if (synths.Count != project.Tracks.Count)
        {
            throw new ArgumentException("楽器の数がトラックの数と違います。", nameof(synths));
        }

        bool anySolo = project.Tracks.Any(t => t.Solo);
        var tracks = new PlaybackTrack[project.Tracks.Count];
        var events = new List<ScheduledEvent>();
        for (int i = 0; i < tracks.Length; i++)
        {
            SequencerTrack track = project.Tracks[i];
            tracks[i] = new PlaybackTrack(synths[i], IsAudible(track.Mute, anySolo, track.Solo), track.Volume, track.Pan);
            foreach (NoteEvent note in track.Notes)
            {
                if (note.LengthTicks <= 0 || note.StartTick < 0 || note.Note < 0 || note.Note > 127)
                {
                    continue;
                }

                float velocity = Math.Clamp(note.Velocity, 1, 127) / 127f;
                events.Add(new ScheduledEvent(note.StartTick, i, note.Note, velocity, true));
                events.Add(new ScheduledEvent(note.EndTick, i, note.Note, 0, false));
            }
        }

        // 位置順。同じ位置ではノートオフを先にして、同じ音の連続が切れないようにする
        events.Sort((a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.IsOn.CompareTo(b.IsOn));

        LoopRange loop = project.Loop;
        bool loopActive = !ignoreLoop && loop.IsActive;
        MixerSnapshot mixer = MixerSnapshot.Build(project, tracks.Select(t => t.Audible).ToArray());
        return new PlaybackSnapshot(tracks, events.ToArray(), project.EndTick, loopActive, loop.StartTick, loop.EndTick, mixer);
    }

    /// <summary>tick 以上の位置にある最初のイベントの番号（なければ件数）。</summary>
    public int FindFirstIndex(double tick)
    {
        int lo = 0;
        int hi = Events.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (Events[mid].Tick < tick)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}
