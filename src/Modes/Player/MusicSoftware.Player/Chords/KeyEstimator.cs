namespace MusicSoftware.Player.Chords;

/// <summary>曲のキー。</summary>
/// <param name="Tonic">主音の音名（0=C … 11=B）</param>
/// <param name="IsMinor">マイナーキーか</param>
public sealed record MusicalKey(int Tonic, bool IsMinor)
{
    private static readonly int[] MajorScale = [0, 2, 4, 5, 7, 9, 11];

    // ナチュラルマイナーに和声的短音階の導音（11）を加える
    private static readonly int[] MinorScale = [0, 2, 3, 5, 7, 8, 10, 11];

    /// <summary>キーの音階に含まれる音名か。</summary>
    public bool Contains(int pitchClass)
    {
        int degree = (((pitchClass - Tonic) % 12) + 12) % 12;
        return Array.IndexOf(IsMinor ? MinorScale : MajorScale, degree) >= 0;
    }
}

/// <summary>
/// 曲全体のクロマからキーを推定する（Krumhansl–Schmuckler 法。キーごとの音名の重要度との相関が一番高いキー）。
/// </summary>
public static class KeyEstimator
{
    /// <summary>メジャーキーの音名の重要度（Krumhansl–Kessler）</summary>
    public static readonly double[] MajorProfile = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];

    /// <summary>マイナーキーの音名の重要度（Krumhansl–Kessler）</summary>
    public static readonly double[] MinorProfile = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];

    /// <summary>キーを推定する。音がない（全部同じ値）ときは null。</summary>
    /// <param name="totalChroma">曲全体で足し合わせたクロマ（12個）</param>
    public static MusicalKey? Estimate(IReadOnlyList<double> totalChroma)
    {
        ArgumentNullException.ThrowIfNull(totalChroma);
        if (totalChroma.Count != 12)
        {
            throw new ArgumentException("クロマは12個にしてください。", nameof(totalChroma));
        }

        MusicalKey? best = null;
        double bestScore = double.NegativeInfinity;
        for (int mode = 0; mode < 2; mode++)
        {
            double[] profile = mode == 0 ? MajorProfile : MinorProfile;
            for (int tonic = 0; tonic < 12; tonic++)
            {
                double score = Correlation(totalChroma, profile, tonic);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = new MusicalKey(tonic, mode == 1);
                }
            }
        }

        // 音が平らなら相関はすべて NaN で、NaN は比べると常に偽のため best は null のまま
        return best;
    }

    /// <summary>ピアソンの相関（profile を tonic だけ回して比べる。分散が 0 なら NaN）。</summary>
    public static double Correlation(IReadOnlyList<double> chroma, IReadOnlyList<double> profile, int tonic)
    {
        double meanA = chroma.Average();
        double meanB = profile.Average();
        double covariance = 0, varianceA = 0, varianceB = 0;
        for (int i = 0; i < 12; i++)
        {
            double a = chroma[i] - meanA;
            double b = profile[(((i - tonic) % 12) + 12) % 12] - meanB;
            covariance += a * b;
            varianceA += a * a;
            varianceB += b * b;
        }

        return varianceA == 0 ? double.NaN : covariance / Math.Sqrt(varianceA * varianceB);
    }
}
