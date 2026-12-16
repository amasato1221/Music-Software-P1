using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Export;

/// <summary>書き出す時間の範囲の種類（Issue #179）。</summary>
public enum ExportRangeKind
{
    /// <summary>曲全体（最初から最後のノート・音声クリップの終わりまで）</summary>
    Whole,

    /// <summary>ループ範囲（ループがオフでも、範囲が決まっていれば使える）</summary>
    Loop,

    /// <summary>小節で指定（開始小節～終了小節。どちらも含む）</summary>
    Bars,
}

/// <summary>ティックで表した範囲（開始は含み、終了は含まない）。</summary>
/// <param name="StartTick">開始</param>
/// <param name="EndTick">終了</param>
public readonly record struct TickRange(long StartTick, long EndTick);

/// <summary>
/// 書き出す時間の範囲。<see cref="Resolve"/> で曲に当てはめてティックの範囲にする。
/// 範囲の終わりより後に始まる音は鳴らさず、終わりをまたぐ音は終わりで切る（余韻は残る）。
/// </summary>
/// <param name="Kind">種類</param>
/// <param name="StartBar">開始小節（1 から。Bars のときだけ使う）</param>
/// <param name="EndBar">終了小節（この小節の終わりまで。Bars のときだけ使う）</param>
public sealed record ExportRange(ExportRangeKind Kind, int StartBar = 1, int EndBar = 1)
{
    /// <summary>小節番号の上限</summary>
    public const int MaxBar = 9999;

    /// <summary>曲全体</summary>
    public static ExportRange Whole { get; } = new(ExportRangeKind.Whole);

    /// <summary>ループ範囲</summary>
    public static ExportRange Loop { get; } = new(ExportRangeKind.Loop);

    /// <summary>小節で指定する。</summary>
    public static ExportRange Bars(int startBar, int endBar) => new(ExportRangeKind.Bars, startBar, endBar);

    /// <summary>ループ範囲が決まっているか（開始＜終了。ループのオン・オフは見ない）。</summary>
    public static bool HasLoop(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Loop.EndTick > project.Loop.StartTick && project.Loop.StartTick >= 0;
    }

    /// <summary>曲の小節数（最後の音の終わりを含む小節まで。音がなければ 1）。</summary>
    public static int SongBars(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        // 拍子が途中で変わる曲でも数えられるよう、小節の換算を使う
        Arrangement.BarTimeline timeline = project.BuildTimeline();
        long end = project.EndTick;
        long bars = end <= 0 ? 0 : timeline.BarIndexAt(timeline.CeilingToBar(end) - 1) + 1;
        return (int)Math.Clamp(bars, 1, MaxBar);
    }

    /// <summary>小節番号が正しいか（1 ≦ 開始 ≦ 終了 ≦ 上限）。</summary>
    public static bool AreValidBars(int startBar, int endBar) => startBar >= 1 && endBar >= startBar && endBar <= MaxBar;

    /// <summary>曲に当てはめてティックの範囲にする。使えない範囲（ループ範囲がない・小節がおかしい）なら null。</summary>
    public TickRange? Resolve(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        switch (Kind)
        {
            case ExportRangeKind.Loop:
                return HasLoop(project) ? new TickRange(project.Loop.StartTick, project.Loop.EndTick) : null;
            case ExportRangeKind.Bars:
                return AreValidBars(StartBar, EndBar)
                    ? new TickRange(project.BuildTimeline().BarStart(StartBar - 1), project.BuildTimeline().BarStart(EndBar))
                    : null;
            default:
                return new TickRange(0, project.EndTick);
        }
    }

    /// <summary>
    /// 範囲の外の音を除いた曲の写しを作る（元の曲は変えない）。
    /// 終わり以降に始まるノート・クリップは消し、終わりをまたぐものは終わりで切る。
    /// 切ったクリップには、ぷつっと鳴らないように短いフェードアウトを付ける。
    /// 始まりより前に始まった音は鳴らない（再生を途中から始めるのと同じ）。
    /// </summary>
    public static SequencerProject Trim(SequencerProject project, TickRange range)
    {
        ArgumentNullException.ThrowIfNull(project);
        SequencerProject copy = IO.ProjectSerializer.Deserialize(IO.ProjectSerializer.Serialize(project));
        long end = range.EndTick;
        foreach (SequencerTrack track in copy.Tracks)
        {
            track.Notes.RemoveAll(n => n.StartTick >= end);
            foreach (NoteEvent note in track.Notes.Where(n => n.EndTick > end))
            {
                note.LengthTicks = end - note.StartTick;
            }

            track.Clips.RemoveAll(c => c.StartTick >= end);
            foreach (AudioClipRegion clip in track.Clips.Where(c => copy.ClipEndTick(c) > end))
            {
                // 曲のテンポに合わせるクリップは元のテンポで秒に直す（Issue #166）
                clip.DurationSeconds = ClipClock.For(clip, copy.BuildTempoMap()).SecondsBetween(clip.StartTick, end);
                clip.FadeOutSeconds = Math.Max(clip.FadeOutSeconds, CutFadeSeconds);
                clip.ClampFades();
            }
        }

        return copy;
    }

    /// <summary>範囲の終わりで切ったクリップに付けるフェードアウト（秒）</summary>
    public const double CutFadeSeconds = 0.005;
}
