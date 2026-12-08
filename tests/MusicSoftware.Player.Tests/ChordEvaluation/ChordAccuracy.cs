using MusicSoftware.Audio.Music;
using MusicSoftware.Player.Chords;

namespace MusicSoftware.Player.Tests.ChordEvaluation;

/// <summary>正解率（コードがある時間のうち、判定が合っていた時間の割合）。</summary>
/// <param name="Exact">コード名まで一致した割合</param>
/// <param name="Root">根音が一致した割合</param>
/// <param name="MajMin">根音とメジャー/マイナーの区別が一致した割合（3度の音で比べる）</param>
public sealed record ChordAccuracyResult(double Exact, double Root, double MajMin);

/// <summary>判定結果を正解と比べる。</summary>
public static class ChordAccuracy
{
    /// <summary>0.05 秒ごとに比べる。</summary>
    public static ChordAccuracyResult Measure(SyntheticSong song, ChordTimeline timeline)
    {
        int total = 0, exact = 0, root = 0, majMin = 0;
        for (double t = 0; t < song.Seconds; t += 0.05)
        {
            ChordSymbol? truth = song.TruthAt(t);
            if (truth is null)
            {
                continue;
            }

            total++;
            if (timeline.At(TimeSpan.FromSeconds(t))?.Chord?.Source is not ChordSymbol predicted)
            {
                continue;
            }

            if (predicted.Name == truth.Name)
            {
                exact++;
            }

            if (predicted.Root == truth.Root)
            {
                root++;
                if (IsMinorish(predicted.Type) == IsMinorish(truth.Type))
                {
                    majMin++;
                }
            }
        }

        return total == 0 ? new ChordAccuracyResult(0, 0, 0) : new ChordAccuracyResult((double)exact / total, (double)root / total, (double)majMin / total);
    }

    private static bool IsMinorish(ChordType type) => type.Intervals.Contains(3) && !type.Intervals.Contains(4);
}
