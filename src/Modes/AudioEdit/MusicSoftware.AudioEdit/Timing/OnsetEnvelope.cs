using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.AudioEdit.Timing;

/// <summary>
/// 音の頭（打点）らしさの時間変化（スペクトルフラックス）。
/// 短い区間ごとに周波数成分を出し、前の区間より大きくなった分を足し合わせる。音が鳴り始めた所で大きくなる。
/// </summary>
public sealed class OnsetEnvelope
{
    /// <summary>1区間の長さ（サンプル）</summary>
    public const int FrameSize = 1024;

    /// <summary>区間の間隔（サンプル、48kHz で約 10.7ms）</summary>
    public const int HopSize = 512;

    private OnsetEnvelope(float[] values, int sampleRate)
    {
        Values = values;
        SampleRate = sampleRate;
    }

    /// <summary>区間ごとの値（0 以上）。i 番目は先頭から i×<see cref="HopSize"/> サンプルの位置。</summary>
    public IReadOnlyList<float> Values { get; }

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; }

    /// <summary>1区間あたりの秒数</summary>
    public double SecondsPerValue => (double)HopSize / SampleRate;

    /// <summary>値を直接指定して作る（テスト用）。</summary>
    internal static OnsetEnvelope FromValues(float[] values, int sampleRate) => new(values, sampleRate);

    /// <summary>モノラルの音から作る。</summary>
    /// <param name="mono">モノラルのサンプル</param>
    /// <param name="sampleRate">サンプリング周波数（1 以上）</param>
    public static OnsetEnvelope Compute(ReadOnlySpan<float> mono, int sampleRate)
    {
        if (sampleRate < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "サンプリング周波数は 1 以上にしてください。");
        }

        int count = mono.Length / HopSize;
        var values = new float[count];
        var window = new float[FrameSize];
        for (int i = 0; i < FrameSize; i++)
        {
            window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / FrameSize));
        }

        const int bins = FrameSize / 2;
        var previous = new float[bins];
        var current = new float[bins];
        var real = new float[FrameSize];
        var imaginary = new float[FrameSize];
        for (int n = 0; n < count; n++)
        {
            // 区間の中心が n×HopSize になるよう、前半分は手前から取る（先頭より前は 0）。
            // 区間の数を 長さ÷HopSize にしているので、後ろは必ず音の中に収まる
            int start = n * HopSize - FrameSize / 2;
            for (int i = 0; i < FrameSize; i++)
            {
                int s = start + i;
                real[i] = s >= 0 ? mono[s] * window[i] : 0f;
                imaginary[i] = 0f;
            }

            Fft.Transform(real, imaginary);
            float flux = 0f;
            for (int k = 1; k < bins; k++)
            {
                // 対数で圧縮して、小さな音の打点も拾えるようにする
                current[k] = MathF.Log(1f + 10f * MathF.Sqrt(real[k] * real[k] + imaginary[k] * imaginary[k]));
                flux += Math.Max(0f, current[k] - previous[k]);
            }

            values[n] = flux;
            (previous, current) = (current, previous);
        }

        return new OnsetEnvelope(values, sampleRate);
    }

    /// <summary>
    /// 打点を選ぶ。周りの平均より十分大きく、近くで一番大きい所を打点にする。
    /// </summary>
    /// <param name="sensitivity">感度（0～1。大きいほど小さな打点も拾う）</param>
    /// <param name="minIntervalSeconds">打点どうしの最小の間隔（秒）</param>
    /// <returns>打点の位置（サンプル）。小さい順。</returns>
    public IReadOnlyList<int> PickOnsets(double sensitivity, double minIntervalSeconds = 0.05)
    {
        double s = Math.Clamp(sensitivity, 0, 1);
        int n = Values.Count;
        var result = new List<int>();
        if (n == 0)
        {
            return result;
        }

        float max = Values.Max();
        if (max <= 0f)
        {
            return result;
        }

        // 感度 0 で最大値の 50%、感度 1 で 2% を下限にする
        double floor = max * (0.5 - 0.48 * s);

        // 周りの平均の何倍以上か（感度 0 で 2.0 倍、感度 1 で 1.1 倍）
        double ratio = 2.0 - 0.9 * s;
        const int Around = 8;
        int minGap = Math.Max(1, (int)Math.Round(minIntervalSeconds / SecondsPerValue));
        int last = -minGap;
        for (int i = 0; i < n; i++)
        {
            float v = Values[i];
            if (v < floor || i - last < minGap || !IsLocalMax(i, Around / 2))
            {
                continue;
            }

            double mean = MeanAround(i, Around);
            if (v >= mean * ratio)
            {
                result.Add(i * HopSize);
                last = i;
            }
        }

        return result;
    }

    private bool IsLocalMax(int index, int radius)
    {
        int from = Math.Max(0, index - radius);
        int to = Math.Min(Values.Count - 1, index + radius);
        for (int j = from; j <= to; j++)
        {
            // 同じ値が並ぶときは最初の所を山とする
            if (Values[j] > Values[index] || (j < index && Values[j] == Values[index]))
            {
                return false;
            }
        }

        return true;
    }

    private double MeanAround(int index, int radius)
    {
        int from = Math.Max(0, index - radius);
        int to = Math.Min(Values.Count - 1, index + radius);
        double sum = 0;
        for (int j = from; j <= to; j++)
        {
            sum += Values[j];
        }

        return sum / (to - from + 1);
    }
}
