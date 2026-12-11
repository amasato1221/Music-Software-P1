using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Engine;

/// <summary>
/// チャンネルラックのスイング（ハネ）。ステップ入力の行（<see cref="SequencerTrack.StepNote"/> がある行）で、
/// 裏の 16 分音符（ステップの格子ちょうどで、2 つずつ組にした後ろ側）に始まるノートを遅らせる。
/// 遅らせる量は「ステップの半分 × スイング%」（100% で付点のハネ、約 67% で 3 連のハネ）。
/// </summary>
public static class StepSwing
{
    /// <summary>スイングの最小（まっすぐ）</summary>
    public const int MinPercent = 0;

    /// <summary>スイングの最大</summary>
    public const int MaxPercent = 100;

    /// <summary>スイングを範囲内に丸める。</summary>
    public static int Clamp(int percent) => Math.Clamp(percent, MinPercent, MaxPercent);

    /// <summary>1 ステップ（16 分音符）のティック数。</summary>
    public static long StepTicks(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return Math.Max(1, project.TicksPerQuarter / 4);
    }

    /// <summary>
    /// ノートの始まりを遅らせる量（ティック）。スイングが 0、ステップ入力の行でない、裏のステップちょうどでない、
    /// のいずれかなら 0。
    /// </summary>
    /// <param name="track">トラック</param>
    /// <param name="startTick">ノートの始まり</param>
    /// <param name="stepTicks">1 ステップのティック数（1 以上）</param>
    /// <param name="percent">スイング（範囲外は丸める）</param>
    public static long Delay(SequencerTrack track, long startTick, long stepTicks, int percent)
    {
        ArgumentNullException.ThrowIfNull(track);
        int swing = Clamp(percent);
        if (swing == 0 || track.StepNote is null || stepTicks <= 0 || startTick % (stepTicks * 2) != stepTicks)
        {
            return 0;
        }

        return stepTicks * swing / (2L * MaxPercent);
    }
}
