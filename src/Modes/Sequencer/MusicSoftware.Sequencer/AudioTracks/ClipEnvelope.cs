using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>
/// 音声クリップの鳴らし方（ファイルのどこからどれだけ使うか・フェード・音量）。音声スレッドで使うので値の型にしている。
/// フェードは直線（フェードインは 0 から 1、フェードアウトは 1 から 0）。
/// </summary>
/// <param name="OffsetSeconds">ファイルの使い始め（秒）</param>
/// <param name="LengthSeconds">使う長さ（秒）</param>
/// <param name="FadeInSeconds">フェードイン（秒）</param>
/// <param name="FadeOutSeconds">フェードアウト（秒）</param>
/// <param name="Gain">音量の倍率</param>
public readonly record struct ClipEnvelope(double OffsetSeconds, double LengthSeconds, double FadeInSeconds, double FadeOutSeconds, float Gain)
{
    /// <summary>ファイル全体をそのまま鳴らす</summary>
    public static ClipEnvelope Whole { get; } = new(0, double.PositiveInfinity, 0, 0, 1f);

    /// <summary>
    /// クリップの値から作る。長さが 0（分からない）ならファイルの残り全部にする。
    /// </summary>
    public static ClipEnvelope From(AudioClipRegion clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return new ClipEnvelope(
            clip.OffsetSeconds,
            clip.DurationSeconds > 0 ? clip.DurationSeconds : double.PositiveInfinity,
            clip.FadeInSeconds,
            clip.FadeOutSeconds,
            (float)AudioClipRegion.DbToLinear(clip.GainDb));
    }

    /// <summary>
    /// クリップの頭から t 秒の位置の倍率（音量×フェード）。範囲の外（t が負・長さ以上）は 0。
    /// </summary>
    /// <param name="t">クリップの頭からの秒</param>
    /// <param name="length">鳴る長さ（秒。フェードアウトはここで終わる）</param>
    public float GainAt(double t, double length)
    {
        if (t < 0 || t >= length)
        {
            return 0;
        }

        double g = Gain;
        if (FadeInSeconds > 0 && t < FadeInSeconds)
        {
            g *= t / FadeInSeconds;
        }

        double remaining = length - t;
        if (FadeOutSeconds > 0 && remaining < FadeOutSeconds)
        {
            g *= remaining / FadeOutSeconds;
        }

        return (float)g;
    }
}
