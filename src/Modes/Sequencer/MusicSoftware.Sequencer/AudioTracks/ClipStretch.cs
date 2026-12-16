using System.Globalization;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>
/// 曲のテンポに合わせて伸び縮みさせたクリップの音（Issue #166）。
/// <see cref="Data"/> はクリップの使う範囲だけを曲の時間（秒）に並べ直したもので、<see cref="Envelope"/> はその頭から使う。
/// </summary>
/// <param name="Data">伸び縮みさせた音</param>
/// <param name="Envelope">使う範囲・フェード・音量（使い始めは 0、長さとフェードは曲の時間の秒）</param>
public sealed record StretchedClip(AudioClipData Data, ClipEnvelope Envelope);

/// <summary>
/// 音声クリップを、元のテンポから曲のテンポ（途中の変化点を含む）へ伸び縮みさせる（音の高さは変えない。Issue #166）。
/// 伸び縮みの本体はオーディオ編集と共用の <see cref="WsolaStretch"/>。
/// </summary>
public static class ClipStretch
{
    /// <summary>
    /// クリップの使う範囲の、ファイルの位置（フレーム）と曲の時間の位置（フレーム）の対応を作る。
    /// クリップの中にあるテンポの変化点ごとに点を置く。使う範囲が 1 フレームもなければ null。
    /// </summary>
    /// <param name="clip">曲のテンポに合わせるクリップ（元のテンポがあること）</param>
    /// <param name="map">曲のテンポの換算</param>
    /// <param name="sampleRate">音の周波数</param>
    /// <param name="lengthSeconds">使う範囲の長さ（ファイルの秒）</param>
    internal static TimeMap? BuildMap(AudioClipRegion clip, TempoMap map, int sampleRate, double lengthSeconds) =>
        BuildPoints(clip, map, sampleRate, lengthSeconds) is { } points ? new TimeMap(points) : null;

    private static List<(double Source, double Target)>? BuildPoints(AudioClipRegion clip, TempoMap map, int sampleRate, double lengthSeconds)
    {
        double ticksPerSecond = clip.SourceTempo!.Value / 60.0 * SequencerProject.Ppq;
        double sourceFrames = Math.Floor(lengthSeconds * sampleRate);
        if (sourceFrames < 1)
        {
            return null;
        }

        double start = clip.StartTick;
        double end = start + (lengthSeconds * ticksPerSecond);
        var points = new List<(double Source, double Target)> { (0, 0) };
        for (double tick = map.NextChangeAfter(start); tick < end; tick = map.NextChangeAfter(tick))
        {
            double source = (tick - start) / ticksPerSecond * sampleRate;
            if (source >= sourceFrames)
            {
                // 最後のフレームより後の変化点は使わない（終わりの点と重ならないように）
                break;
            }

            points.Add((source, map.SecondsBetween(start, tick) * sampleRate));
        }

        points.Add((sourceFrames, map.SecondsBetween(start, end) * sampleRate));
        return points;
    }

    /// <summary>
    /// 伸び縮みさせた音を作る。曲のテンポが元のテンポと同じ（伸び縮みしない）なら、元の音をそのまま使う。
    /// </summary>
    /// <param name="data">クリップの音（ファイル全体）</param>
    /// <param name="clip">曲のテンポに合わせるクリップ</param>
    /// <param name="map">曲のテンポの換算</param>
    /// <param name="cancellationToken">中止</param>
    public static StretchedClip Render(AudioClipData data, AudioClipRegion clip, TempoMap map, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(map);
        if (!clip.IsTempoSynced)
        {
            throw new ArgumentException("曲のテンポに合わせるクリップではありません。", nameof(clip));
        }

        TimeMap? frames = BuildMap(clip, map, data.SampleRate, UsedSeconds(data, clip));
        if (frames is null || frames.IsIdentity)
        {
            return new StretchedClip(data, ClipEnvelope.From(clip));
        }

        int offset = (int)Math.Min(data.Frames, Math.Round(clip.OffsetSeconds * data.SampleRate));
        int count = (int)Math.Min(frames.SourceLength, data.Frames - offset);
        float[] stretched = WsolaStretch.Render(data.Samples.Slice(offset * 2, count * 2), frames, cancellationToken);
        return WithEnvelope(new AudioClipData(stretched, data.SampleRate), clip, map);
    }

    /// <summary>
    /// 伸び縮みさせた音に、クリップのフェード・音量を曲の時間に直して付ける（フェードアウトは終わりから数える）。
    /// </summary>
    /// <param name="stretched">伸び縮みさせた音（使う範囲だけ）</param>
    /// <param name="clip">クリップ</param>
    /// <param name="map">曲のテンポの換算</param>
    internal static StretchedClip WithEnvelope(AudioClipData stretched, AudioClipRegion clip, TempoMap map)
    {
        ClipClock clock = ClipClock.For(clip, map);
        double start = clip.StartTick;
        double target = stretched.DurationSeconds;
        double length = clip.DurationSeconds > 0 ? clip.DurationSeconds : double.PositiveInfinity;
        double TargetOf(double sourceSeconds) => map.SecondsBetween(start, clock.TickAfter(start, sourceSeconds));
        double fadeIn = TargetOf(Math.Min(clip.FadeInSeconds, length));
        double fadeOut = clip.FadeOutSeconds > 0 && double.IsFinite(length) ? target - TargetOf(length - clip.FadeOutSeconds) : 0;
        return new StretchedClip(stretched, ClipEnvelope.From(clip) with
        {
            OffsetSeconds = 0,
            LengthSeconds = target,
            FadeInSeconds = Math.Clamp(fadeIn, 0, target),
            FadeOutSeconds = Math.Clamp(fadeOut, 0, target),
        });
    }

    /// <summary>
    /// 伸び縮みの結果を覚えておくための鍵（音・使い始め・対応の点が同じなら同じ結果になる）。使う範囲がなければ空の文字。
    /// </summary>
    internal static string KeyOf(AudioClipData data, AudioClipRegion clip, TempoMap map)
    {
        if (BuildPoints(clip, map, data.SampleRate, UsedSeconds(data, clip)) is not { } points)
        {
            return string.Empty;
        }

        var key = new System.Text.StringBuilder();
        key.Append(Math.Round(clip.OffsetSeconds * data.SampleRate).ToString(CultureInfo.InvariantCulture));
        foreach ((double source, double target) in points)
        {
            key.Append(';').Append(source.ToString("0.###", CultureInfo.InvariantCulture))
               .Append(',').Append(target.ToString("0.###", CultureInfo.InvariantCulture));
        }

        return key.ToString();
    }

    /// <summary>使う範囲の長さ（秒）。長さ 0（分からない）はファイルの残り全部、ファイルより長ければ残りまで。</summary>
    internal static double UsedSeconds(AudioClipData data, AudioClipRegion clip)
    {
        double rest = Math.Max(0, data.DurationSeconds - clip.OffsetSeconds);
        return clip.DurationSeconds > 0 ? Math.Min(clip.DurationSeconds, rest) : rest;
    }
}
