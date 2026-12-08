namespace MusicSoftware.Recorder.Comping;

/// <summary>
/// 選んだ区間をつないで完成版の音を作る。テイクが切り替わる所は短くクロスフェードしてプツッという音を防ぐ。
/// </summary>
public static class CompRenderer
{
    /// <summary>クロスフェードの既定の長さ（ミリ秒）</summary>
    public const int DefaultCrossfadeMs = 10;

    /// <summary>完成版を作る。</summary>
    /// <param name="takes">テイク番号 → サンプル（channels のインターリーブ）。テイクより先は無音として扱う。</param>
    /// <param name="channels">チャンネル数</param>
    /// <param name="selection">区間の選択</param>
    /// <param name="crossfadeFrames">クロスフェードの長さ（フレーム、0 でなし）</param>
    public static float[] Render(IReadOnlyDictionary<int, float[]> takes, int channels, CompSelection selection, long crossfadeFrames)
    {
        ArgumentNullException.ThrowIfNull(takes);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(crossfadeFrames);

        var output = new float[selection.Length * channels];
        IReadOnlyList<CompSegment> segments = selection.Segments;
        foreach (CompSegment s in segments)
        {
            for (long f = s.StartFrame; f < s.EndFrame; f++)
            {
                for (int ch = 0; ch < channels; ch++)
                {
                    output[f * channels + ch] = Sample(takes, s.Take, channels, f, ch);
                }
            }
        }

        // 境目のクロスフェード。片側は隣の区間の半分までにして、となりの境目と重ならないようにする
        for (int i = 1; i < segments.Count && crossfadeFrames > 1; i++)
        {
            CompSegment a = segments[i - 1];
            CompSegment b = segments[i];
            long half = Math.Min(crossfadeFrames / 2, Math.Min(a.Length / 2, b.Length / 2));
            if (half <= 0)
            {
                continue;
            }

            long from = b.StartFrame - half;
            long span = half * 2;
            for (long k = 0; k < span; k++)
            {
                long f = from + k;
                float t = (k + 0.5f) / span;
                for (int ch = 0; ch < channels; ch++)
                {
                    float va = Sample(takes, a.Take, channels, f, ch);
                    float vb = Sample(takes, b.Take, channels, f, ch);
                    output[f * channels + ch] = (va * (1 - t)) + (vb * t);
                }
            }
        }

        return output;
    }

    /// <summary>ミリ秒をフレーム数にする。</summary>
    public static long MsToFrames(int ms, int sampleRate) => (long)Math.Round(Math.Max(0, ms) / 1000.0 * sampleRate);

    private static float Sample(IReadOnlyDictionary<int, float[]> takes, int take, int channels, long frame, int channel)
    {
        if (!takes.TryGetValue(take, out float[]? data))
        {
            return 0;
        }

        long index = frame * channels + channel;
        return index < data.Length ? data[index] : 0;
    }
}

/// <summary>波形表示用の値を作る。</summary>
public static class WaveformPeaks
{
    /// <summary>
    /// サンプル（インターリーブ）を、全体の長さ totalFrames を bins 個に分けた区間ごとの最大振幅（0～1）にする。
    /// サンプルが totalFrames より短いときは、残りの区間は 0。
    /// </summary>
    public static float[] Compute(float[] samples, int channels, long totalFrames, int bins)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(bins, 0);
        var peaks = new float[bins];
        if (totalFrames <= 0)
        {
            return peaks;
        }

        long frames = samples.Length / channels;
        for (long f = 0; f < frames && f < totalFrames; f++)
        {
            int bin = (int)(f * bins / totalFrames);
            for (int ch = 0; ch < channels; ch++)
            {
                float v = Math.Abs(samples[f * channels + ch]);
                if (v > peaks[bin])
                {
                    peaks[bin] = Math.Min(1f, v);
                }
            }
        }

        return peaks;
    }
}

/// <summary>画面の位置（0～1）とフレームの変換。</summary>
public static class CompGrid
{
    /// <summary>位置（0～1）をフレームにする。snapFrames が 1 より大きければ、いちばん近いその倍数にそろえる。</summary>
    public static long RatioToFrame(double ratio, long length, long snapFrames)
    {
        long frame = (long)Math.Round(Math.Clamp(ratio, 0, 1) * length);
        if (snapFrames > 1)
        {
            frame = (long)Math.Round(frame / (double)snapFrames) * snapFrames;
        }

        return Math.Clamp(frame, 0, length);
    }
}
