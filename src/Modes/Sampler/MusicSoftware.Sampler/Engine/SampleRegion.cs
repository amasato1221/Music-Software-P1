namespace MusicSoftware.Sampler.Engine;

/// <summary>
/// 切り出し範囲。音の長さに対する割合（0～1）で持つため、音を差し替えても形が保たれる。
/// </summary>
/// <param name="Start">鳴らし始める位置</param>
/// <param name="End">鳴らし終わる位置</param>
/// <param name="LoopStart">ループの始まり</param>
/// <param name="LoopEnd">ループの終わり</param>
/// <param name="LoopEnabled">ループするか</param>
public sealed record SampleRegion(double Start, double End, double LoopStart, double LoopEnd, bool LoopEnabled)
{
    /// <summary>範囲の最小の幅（割合）</summary>
    public const double MinGap = 0.001;

    /// <summary>全体を鳴らし、ループしない範囲</summary>
    public static SampleRegion Full { get; } = new(0, 1, 0, 1, false);

    /// <summary>
    /// 値を正しい範囲に直す。0～1 に収め、開始＜終了、ループは開始～終了の内側にする。
    /// </summary>
    public SampleRegion Normalize()
    {
        double start = Clamp01(Start);
        double end = Clamp01(End);
        if (end < start + MinGap)
        {
            if (start + MinGap <= 1)
            {
                end = start + MinGap;
            }
            else
            {
                start = 1 - MinGap;
                end = 1;
            }
        }

        double loopStart = Math.Clamp(Clamp01(LoopStart), start, end);
        double loopEnd = Math.Clamp(Clamp01(LoopEnd), start, end);
        if (loopEnd < loopStart + MinGap)
        {
            if (loopStart + MinGap <= end)
            {
                loopEnd = loopStart + MinGap;
            }
            else
            {
                loopStart = end - MinGap;
                loopEnd = end;
            }
        }

        return new SampleRegion(start, end, loopStart, loopEnd, LoopEnabled);
    }

    /// <summary>割合をフレーム位置にする。</summary>
    public static int ToFrame(double ratio, int frameCount) => (int)Math.Round(Clamp01(ratio) * frameCount);

    private static double Clamp01(double value) => double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);
}
