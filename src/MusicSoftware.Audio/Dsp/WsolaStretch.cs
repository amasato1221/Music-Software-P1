namespace MusicSoftware.Audio.Dsp;

/// <summary>
/// 音の高さを変えずに伸び縮みさせる（WSOLA：波形が似ている所を探してつなぐ重ね合わせ）。
/// <see cref="TimeMap"/> に従い、場所ごとに違う割合で伸び縮みできる。ステレオ（左右交互）の float を扱い、周波数は問わない。
/// オーディオ編集のタイミング補正とシーケンサーの音声クリップのテンポ合わせ（Issue #166）で共用する。
/// </summary>
public static class WsolaStretch
{
    /// <summary>1つの切れ端の長さ（フレーム、48kHz で約 21ms）</summary>
    public const int WindowSize = 1024;

    /// <summary>切れ端を置く間隔（窓の半分）</summary>
    public const int Hop = WindowSize / 2;

    /// <summary>似ている所を探す幅（前後それぞれ、フレーム）</summary>
    public const int Tolerance = 256;

    /// <summary>似ているかを比べるときの間引き（計算を軽くする）</summary>
    private const int CompareStep = 4;

    /// <summary>
    /// 伸び縮みさせた音（ステレオの左右交互、長さは <see cref="TimeMap.TargetLength"/> を丸めたフレーム数）を作る。
    /// </summary>
    /// <param name="stereo">元の音（ステレオの左右交互。長さは偶数）</param>
    /// <param name="map">対応（フレーム単位。元の長さは音の長さと同じにすること）</param>
    /// <param name="cancellationToken">中止</param>
    public static float[] Render(ReadOnlySpan<float> stereo, TimeMap map, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(map);
        int frameCount = stereo.Length / 2;
        int outFrames = (int)Math.Round(map.TargetLength);
        var mono = new float[frameCount];
        for (int f = 0; f < frameCount; f++)
        {
            mono[f] = (stereo[f * 2] + stereo[(f * 2) + 1]) * 0.5f;
        }

        var output = new float[outFrames * 2];
        float[] window = CreateWindow();

        // 先頭も窓が2枚重なるよう、半分手前から始める
        int previousStart = int.MinValue;
        for (int outPos = -Hop; outPos < outFrames; outPos += Hop)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int ideal = (int)Math.Round(map.ToSource(outPos));
            int start = previousStart == int.MinValue ? ideal : FindBestStart(mono, previousStart + Hop, ideal);
            for (int i = 0; i < WindowSize; i++)
            {
                int o = outPos + i;
                int s = start + i;
                if (o < 0 || o >= outFrames || s < 0 || s >= frameCount)
                {
                    continue;
                }

                output[o * 2] += stereo[s * 2] * window[i];
                output[(o * 2) + 1] += stereo[(s * 2) + 1] * window[i];
            }

            previousStart = start;
        }

        return output;
    }

    /// <summary>重ねると合計が 1 になる窓（周期的なハン窓）</summary>
    private static float[] CreateWindow()
    {
        var window = new float[WindowSize];
        for (int i = 0; i < WindowSize; i++)
        {
            window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / WindowSize));
        }

        return window;
    }

    /// <summary>
    /// 前の切れ端の自然な続き（<paramref name="natural"/>）と一番似ている切れ端の始まりを、
    /// <paramref name="ideal"/> の前後 <see cref="Tolerance"/> の中から探す。
    /// </summary>
    private static int FindBestStart(float[] mono, int natural, int ideal)
    {
        // 続きがちょうど理想の位置なら（伸び縮みしない所）そのまま使う
        if (natural == ideal)
        {
            return ideal;
        }

        double best = double.NegativeInfinity;
        int bestStart = ideal;
        for (int candidate = ideal - Tolerance; candidate <= ideal + Tolerance; candidate++)
        {
            double dot = 0;
            double energy = 1e-9;
            for (int i = 0; i < Hop; i += CompareStep)
            {
                float a = Sample(mono, natural + i);
                float b = Sample(mono, candidate + i);
                dot += a * b;
                energy += b * b;
            }

            double score = dot / Math.Sqrt(energy);
            if (score > best)
            {
                best = score;
                bestStart = candidate;
            }
        }

        return bestStart;
    }

    private static float Sample(float[] mono, int index) => index >= 0 && index < mono.Length ? mono[index] : 0f;
}
