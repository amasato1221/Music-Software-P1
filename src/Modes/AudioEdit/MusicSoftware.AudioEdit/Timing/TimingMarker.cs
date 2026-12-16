using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.AudioEdit.Timing;

/// <summary>打点の印。元の位置と、動かした先の位置（どちらもフレーム、伸縮をかける前）。</summary>
/// <param name="SourceFrame">元の位置</param>
/// <param name="TargetFrame">動かした先の位置</param>
public readonly record struct TimingMarker(int SourceFrame, int TargetFrame)
{
    /// <summary>動かしたか</summary>
    public bool IsMoved => SourceFrame != TargetFrame;
}

/// <summary>グリッドの細かさ（音符）</summary>
public enum GridDivision
{
    /// <summary>4分音符</summary>
    Quarter = 4,

    /// <summary>8分音符</summary>
    Eighth = 8,

    /// <summary>16分音符</summary>
    Sixteenth = 16,

    /// <summary>32分音符</summary>
    ThirtySecond = 32,
}

/// <summary>拍のグリッド（テンポと最初の拍の位置）</summary>
/// <param name="Bpm">テンポ（0 より大きい）</param>
/// <param name="FirstBeatSeconds">最初の拍の位置（秒）</param>
public readonly record struct BeatGrid(double Bpm, double FirstBeatSeconds)
{
    /// <summary>1拍の秒数</summary>
    public double BeatSeconds => 60.0 / Bpm;

    /// <summary>グリッド1つ分の秒数</summary>
    /// <param name="division">細かさ</param>
    /// <param name="triplet">3連符（2/3 にする）</param>
    public double StepSeconds(GridDivision division, bool triplet) => BeatSeconds * 4 / (int)division * (triplet ? 2.0 / 3.0 : 1.0);

    /// <summary>一番近いグリッドの位置（秒）</summary>
    public double Nearest(double seconds, GridDivision division, bool triplet)
    {
        double step = StepSeconds(division, triplet);
        return FirstBeatSeconds + Math.Round((seconds - FirstBeatSeconds) / step) * step;
    }
}

/// <summary>打点の印の計算（動かす・クオンタイズ・対応の作成）。</summary>
public static class TimingMath
{
    /// <summary>印どうし・端との最小の間隔（フレーム、48kHz で 10ms）</summary>
    public const int MinGapFrames = 480;

    /// <summary>
    /// 印を動かす先を、前後の印（なければ先頭・末尾）から <see cref="MinGapFrames"/> 以上離れた範囲に収める。
    /// </summary>
    /// <param name="markers">印（元の位置の小さい順）</param>
    /// <param name="index">動かす印</param>
    /// <param name="desiredTarget">動かしたい先</param>
    /// <param name="totalFrames">音の長さ</param>
    public static int ClampTarget(IReadOnlyList<TimingMarker> markers, int index, int desiredTarget, int totalFrames)
    {
        ArgumentNullException.ThrowIfNull(markers);
        int low = (index > 0 ? markers[index - 1].TargetFrame : 0) + MinGapFrames;
        int high = (index < markers.Count - 1 ? markers[index + 1].TargetFrame : totalFrames) - MinGapFrames;

        // 前後が詰まっていて動ける幅がないときは、今の位置のまま
        return low > high ? markers[index].TargetFrame : Math.Clamp(desiredTarget, low, high);
    }

    /// <summary>
    /// クオンタイズする。対象の印の動かした先を、元の位置に一番近いグリッドへ強さの割合だけ寄せる。
    /// 対象外の印はそのまま。寄せた結果、順番が入れ替わったり近づき過ぎたりする印は、間隔を空けて後ろへずらす。
    /// </summary>
    /// <param name="markers">印（元の位置の小さい順）</param>
    /// <param name="grid">拍のグリッド</param>
    /// <param name="division">細かさ</param>
    /// <param name="triplet">3連符</param>
    /// <param name="strength">強さ（0～1）</param>
    /// <param name="isTarget">対象の印か（null なら全部）</param>
    /// <param name="totalFrames">音の長さ</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    public static TimingMarker[] Quantize(
        IReadOnlyList<TimingMarker> markers,
        BeatGrid grid,
        GridDivision division,
        bool triplet,
        double strength,
        Func<int, bool>? isTarget,
        int totalFrames,
        int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(markers);
        double s = Math.Clamp(strength, 0, 1);
        var result = new TimingMarker[markers.Count];
        int previous = 0;
        for (int i = 0; i < markers.Count; i++)
        {
            TimingMarker m = markers[i];
            int target = m.TargetFrame;
            if (isTarget is null || isTarget(i))
            {
                double seconds = (double)m.SourceFrame / sampleRate;
                double snapped = grid.Nearest(seconds, division, triplet);
                target = (int)Math.Round((seconds + (snapped - seconds) * s) * sampleRate);
            }

            // 前の印・先頭から間隔を空け、後ろに残る印の分だけ末尾から間隔を残す
            int remaining = markers.Count - i;
            target = Math.Max(target, previous + MinGapFrames);
            target = Math.Min(target, totalFrames - MinGapFrames * remaining);
            result[i] = m with { TargetFrame = target };
            previous = target;
        }

        return result;
    }

    /// <summary>
    /// 印と全体の伸縮から、元の位置 → 編集後の位置の対応を作る。
    /// </summary>
    /// <param name="markers">印（元の位置の小さい順、元の位置も動かした先も増えていく）</param>
    /// <param name="totalFrames">音の長さ（1 以上）</param>
    /// <param name="lengthRatio">全体の長さの倍率（0 より大きい）</param>
    public static TimeMap BuildMap(IReadOnlyList<TimingMarker> markers, int totalFrames, double lengthRatio)
    {
        ArgumentNullException.ThrowIfNull(markers);
        if (totalFrames < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(totalFrames), "長さは 1 以上にしてください。");
        }

        if (lengthRatio <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthRatio), "倍率は 0 より大きくしてください。");
        }

        var points = new List<(double, double)> { (0, 0) };
        foreach (TimingMarker m in markers)
        {
            // 先頭・末尾にある印は対応点にしない（両端は動かさない）
            if (m.SourceFrame <= 0 || m.SourceFrame >= totalFrames)
            {
                continue;
            }

            points.Add((m.SourceFrame, m.TargetFrame * lengthRatio));
        }

        points.Add((totalFrames, totalFrames * lengthRatio));
        return new TimeMap(points);
    }
}
