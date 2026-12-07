namespace MusicSoftware.Audio.Dsp;

/// <summary>音量レベル（dB）。0dB が最大。</summary>
/// <param name="PeakDb">ピーク（瞬間の最大値）</param>
/// <param name="RmsDb">RMS（平均的な大きさ）</param>
public readonly record struct LevelReading(float PeakDb, float RmsDb)
{
    /// <summary>メーター表示用の割合（0～1）。下限 dB を 0、0dB を 1 とする。</summary>
    public float PeakRatio => LevelMeter.ToRatio(PeakDb);

    /// <summary>メーター表示用の割合（0～1）</summary>
    public float RmsRatio => LevelMeter.ToRatio(RmsDb);
}

/// <summary>サンプル列からチャンネルごとの音量レベルを計算する。</summary>
public static class LevelMeter
{
    /// <summary>表示の下限（これより小さい音は無音扱い）</summary>
    public const float FloorDb = -60f;

    /// <summary>振幅（0～1）を dB にする。0 以下は下限値。</summary>
    public static float ToDb(double amplitude)
    {
        if (amplitude <= 0)
        {
            return FloorDb;
        }

        return (float)Math.Max(FloorDb, 20 * Math.Log10(amplitude));
    }

    /// <summary>dB を 0～1 の割合にする。</summary>
    public static float ToRatio(float db) => Math.Clamp((db - FloorDb) / -FloorDb, 0f, 1f);

    /// <summary>
    /// インターリーブされたサンプル列から、チャンネルごとのレベルを計算する。
    /// </summary>
    public static LevelReading[] Measure(ReadOnlySpan<float> samples, int channels)
    {
        if (channels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(channels));
        }

        var peak = new double[channels];
        var sumSquares = new double[channels];
        int frames = samples.Length / channels;

        for (int frame = 0; frame < frames; frame++)
        {
            for (int ch = 0; ch < channels; ch++)
            {
                double value = Math.Abs(samples[frame * channels + ch]);
                if (value > peak[ch])
                {
                    peak[ch] = value;
                }

                sumSquares[ch] += value * value;
            }
        }

        var result = new LevelReading[channels];
        for (int ch = 0; ch < channels; ch++)
        {
            double rms = frames > 0 ? Math.Sqrt(sumSquares[ch] / frames) : 0;
            result[ch] = new LevelReading(ToDb(peak[ch]), ToDb(rms));
        }

        return result;
    }
}
