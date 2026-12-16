using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Engine;

/// <summary>再生用のトラック情報（作成後は変更しない）。</summary>
/// <param name="Synth">鳴らす楽器</param>
/// <param name="Audible">鳴らすか（ミュート・ソロを反映済み）</param>
/// <param name="Volume">音量（0～1）</param>
/// <param name="Pan">パン（0～1）</param>
public sealed record PlaybackTrack(ISynthesizer Synth, bool Audible, float Volume, float Pan)
{
    /// <summary>音量のオートメーション（なければ null、つまみの値を使う）</summary>
    public AutomationPoint[]? VolumeLane { get; init; }

    /// <summary>パンのオートメーション（なければ null、つまみの値を使う）</summary>
    public AutomationPoint[]? PanLane { get; init; }

    /// <summary>音量・パン以外のオートメーション（ミキサーへ渡す）</summary>
    public IReadOnlyList<PlaybackLane> OtherLanes { get; init; } = Array.Empty<PlaybackLane>();

    /// <summary>音声クリップ（音声トラックで、読み込めたものだけ。MIDI トラックは空）</summary>
    public IReadOnlyList<PlaybackClip> Clips { get; init; } = Array.Empty<PlaybackClip>();

    /// <summary>オートメーションがあるか</summary>
    public bool HasAutomation => VolumeLane is not null || PanLane is not null || OtherLanes.Count > 0;
}

/// <summary>再生用の音声クリップ1つ（作成後は変更しない）。</summary>
/// <param name="StartTick">置いた位置（ティック）</param>
/// <param name="Data">音声</param>
public sealed record PlaybackClip(long StartTick, AudioClipData Data)
{
    /// <summary>使う範囲・フェード・音量（既定はファイル全体をそのまま）</summary>
    public ClipEnvelope Envelope { get; init; } = ClipEnvelope.Whole;

    /// <summary>鳴る長さ（秒）。使う長さとファイルの残りの短いほう</summary>
    public double LengthSeconds => Math.Max(0, Math.Min(Envelope.LengthSeconds, Data.DurationSeconds - Envelope.OffsetSeconds));
}

/// <summary>再生用のオートメーション1本（作成後は点を変更しない）。</summary>
/// <param name="ParameterId">パラメーターの ID</param>
/// <param name="Points">位置の順に並んだ点（1つ以上）</param>
public sealed record PlaybackLane(string ParameterId, AutomationPoint[] Points)
{
    /// <summary>楽器へ直接送るレーン（ペダル・ピッチベンド・モジュレーション、Issue #165）か</summary>
    public bool IsMidi { get; } = MidiControllerLanes.IsMidiLane(ParameterId);

    /// <summary>最後に楽器へ送った値（同じ値を何度も送らないため。まだ送っていなければ NaN。再生のスレッドだけが使う）</summary>
    internal double LastSent { get; set; } = double.NaN;
}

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

    /// <summary>オートメーションのあるトラックが1つでもあるか</summary>
    public bool HasAutomation => Tracks.Any(t => t.HasAutomation);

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
    /// <param name="isTouched">つまみの動きを記録中のパラメーターか（そのレーンは使わず、つまみの値で鳴らす）</param>
    /// <param name="clipData">音声クリップのファイルの音を返す（読めなければ null。null を渡すと音声クリップは鳴らさない）</param>
    /// <param name="stretched">
    /// 曲のテンポに合わせるクリップの伸び縮みさせた音を返す（Issue #166。まだできていなければ null で、そのときは元の速さのまま鳴らす。
    /// null を渡すと伸び縮みさせない）
    /// </param>
    public static PlaybackSnapshot Build(
        SequencerProject project,
        IReadOnlyList<ISynthesizer> synths,
        bool ignoreLoop = false,
        Func<SequencerTrack, string, bool>? isTouched = null,
        Func<string, AudioClipData?>? clipData = null,
        Func<AudioClipRegion, AudioClipData, StretchedClip?>? stretched = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(synths);
        if (synths.Count != project.Tracks.Count)
        {
            throw new ArgumentException("楽器の数がトラックの数と違います。", nameof(synths));
        }

        bool anySolo = project.Tracks.Any(t => t.Solo);
        long stepTicks = StepSwing.StepTicks(project);
        var tracks = new PlaybackTrack[project.Tracks.Count];
        var events = new List<ScheduledEvent>();
        for (int i = 0; i < tracks.Length; i++)
        {
            SequencerTrack track = project.Tracks[i];
            tracks[i] = BuildTrack(track, synths[i], IsAudible(track.Mute, anySolo, track.Solo), isTouched) with { Clips = BuildClips(track, clipData, stretched) };
            foreach (NoteEvent note in track.Notes)
            {
                if (note.LengthTicks <= 0 || note.StartTick < 0 || note.Note < 0 || note.Note > 127)
                {
                    continue;
                }

                // チャンネルラックのスイング：ステップ入力の行の裏の 16 分音符を、長さを保ったまま遅らせる
                long delay = StepSwing.Delay(track, note.StartTick, stepTicks, project.Swing);
                float velocity = Math.Clamp(note.Velocity, 1, 127) / 127f;
                events.Add(new ScheduledEvent(note.StartTick + delay, i, note.Note, velocity, true));
                events.Add(new ScheduledEvent(note.EndTick + delay, i, note.Note, 0, false));
            }
        }

        // 位置順。同じ位置ではノートオフを先にして、同じ音の連続が切れないようにする
        events.Sort((a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.IsOn.CompareTo(b.IsOn));

        LoopRange loop = project.Loop;
        bool loopActive = !ignoreLoop && loop.IsActive;
        MixerSnapshot mixer = MixerSnapshot.Build(project, tracks.Select(t => t.Audible).ToArray());
        // スイングで遅らせたノートが曲の終わりを越える場合は、そこまでを曲の長さにする
        long endTick = events.Count == 0 ? project.EndTick : Math.Max(project.EndTick, events[^1].Tick);
        return new PlaybackSnapshot(tracks, events.ToArray(), endTick, loopActive, loop.StartTick, loop.EndTick, mixer);
    }

    /// <summary>
    /// 音声トラックのクリップのうち、読み込めたものを位置の順に並べる（MIDI トラック・読み込み手段がなければ空）。
    /// 曲のテンポに合わせるクリップは、伸び縮みさせた音ができていればそれを使う（Issue #166）。
    /// </summary>
    private static PlaybackClip[] BuildClips(SequencerTrack track, Func<string, AudioClipData?>? clipData, Func<AudioClipRegion, AudioClipData, StretchedClip?>? stretched)
    {
        if (!track.IsAudio || clipData is null)
        {
            return Array.Empty<PlaybackClip>();
        }

        var clips = new List<PlaybackClip>();
        foreach (AudioClipRegion clip in track.Clips)
        {
            if (clipData(clip.FilePath) is not { } data)
            {
                continue;
            }

            clips.Add(clip.IsTempoSynced && stretched?.Invoke(clip, data) is { } synced
                ? new PlaybackClip(clip.StartTick, synced.Data) { Envelope = synced.Envelope }
                : new PlaybackClip(clip.StartTick, data) { Envelope = ClipEnvelope.From(clip) });
        }

        return clips.OrderBy(c => c.StartTick).ToArray();
    }

    /// <summary>トラック1つ分を作る。点のないレーンと記録中のレーンは使わない。</summary>
    private static PlaybackTrack BuildTrack(SequencerTrack track, ISynthesizer synth, bool audible, Func<SequencerTrack, string, bool>? isTouched)
    {
        AutomationPoint[]? volume = null;
        AutomationPoint[]? pan = null;
        var others = new List<PlaybackLane>();
        foreach (AutomationLane lane in track.Automation)
        {
            if (lane.Points.Count == 0 || (isTouched is not null && isTouched(track, lane.ParameterId)))
            {
                continue;
            }

            AutomationPoint[] points = lane.Points.ToArray();
            switch (lane.ParameterId)
            {
                case AutomationParameters.Volume:
                    volume = points;
                    break;
                case AutomationParameters.Pan:
                    pan = points;
                    break;
                default:
                    others.Add(new PlaybackLane(lane.ParameterId, points));
                    break;
            }
        }

        return new PlaybackTrack(synth, audible, track.Volume, track.Pan)
        {
            VolumeLane = volume,
            PanLane = pan,
            OtherLanes = others.ToArray(),
        };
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
