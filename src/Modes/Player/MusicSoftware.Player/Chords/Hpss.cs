namespace MusicSoftware.Player.Chords;

/// <summary>
/// 打楽器の音を弱める（調波・打楽器音分離 HPSS）。
/// 時間方向に続く音（音程のある音）は時間方向の中央値で、周波数方向に広がる音（ドラム）は周波数方向の中央値で取り出し、
/// その比で音程のある音の割合（0〜1）を求めてかける。
/// </summary>
public static class Hpss
{
    /// <summary>既定の中央値を取る幅（前後それぞれ。全体は 2×幅+1）</summary>
    public const int DefaultRadius = 8;

    /// <summary>音程のある音だけを残す。spectrogram[フレーム][周波数] を書き換える。</summary>
    /// <param name="spectrogram">振幅のスペクトログラム（すべてのフレームが同じ長さ）</param>
    /// <param name="timeRadius">時間方向の幅</param>
    /// <param name="frequencyRadius">周波数方向の幅</param>
    /// <param name="cancellationToken">中断</param>
    public static void KeepHarmonic(float[][] spectrogram, int timeRadius = DefaultRadius, int frequencyRadius = DefaultRadius, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spectrogram);
        ArgumentOutOfRangeException.ThrowIfNegative(timeRadius);
        ArgumentOutOfRangeException.ThrowIfNegative(frequencyRadius);
        int frames = spectrogram.Length;
        if (frames == 0)
        {
            return;
        }

        int bins = spectrogram[0].Length;
        var harmonic = new float[frames][];
        var work = new float[2 * Math.Max(timeRadius, frequencyRadius) + 1];

        for (int t = 0; t < frames; t++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            harmonic[t] = new float[bins];
            int from = Math.Max(0, t - timeRadius);
            int to = Math.Min(frames - 1, t + timeRadius);
            for (int b = 0; b < bins; b++)
            {
                int n = 0;
                for (int j = from; j <= to; j++)
                {
                    work[n++] = spectrogram[j][b];
                }

                harmonic[t][b] = Median(work, n);
            }
        }

        var percussive = new float[bins];
        for (int t = 0; t < frames; t++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            float[] row = spectrogram[t];
            for (int b = 0; b < bins; b++)
            {
                int from = Math.Max(0, b - frequencyRadius);
                int to = Math.Min(bins - 1, b + frequencyRadius);
                int n = 0;
                for (int j = from; j <= to; j++)
                {
                    work[n++] = row[j];
                }

                percussive[b] = Median(work, n);
            }

            for (int b = 0; b < bins; b++)
            {
                float h = harmonic[t][b] * harmonic[t][b];
                float p = percussive[b] * percussive[b];
                row[b] = h + p > 0 ? row[b] * h / (h + p) : 0;
            }
        }
    }

    /// <summary>先頭 count 個の中央値（並べ替えるので中身は変わる。偶数個なら上側）。</summary>
    public static float Median(float[] values, int count)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, values.Length);
        Array.Sort(values, 0, count);
        return values[count / 2];
    }
}
