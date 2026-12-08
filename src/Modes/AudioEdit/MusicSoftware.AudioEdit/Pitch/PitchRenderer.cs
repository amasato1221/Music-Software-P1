using MusicSoftware.AudioEdit.Audio;

namespace MusicSoftware.AudioEdit.Pitch;

/// <summary>
/// 区切りごとの音程の変化（半音）に合わせて音の高さを変え、新しい音を作る（長さは変えない）。
/// 単音向けの TD-PSOLA 方式：調べた音程の 1 周期ごとに音を切り出し（2 周期分の窓）、
/// 新しい音程の周期の間隔で並べ直す。声の響き（フォルマント）が変わりにくく、音程が時間で変わっても音量が落ちない。
/// 音程のない所（子音・息・無音）はそのままの間隔で並べるので変わらない。
/// 変化をかけない所は元の音のままにし、境目は短くクロスフェードする。
/// </summary>
public static class PitchRenderer
{
    /// <summary>これより小さい変化（半音）は「変えない」とみなす</summary>
    public const double MinShift = 0.001;

    /// <summary>変化のある区切りの前後で、作り直した音を使う範囲（区切り数）</summary>
    public const int Reach = 3;

    /// <summary>音程のない所で切り出す間隔（サンプル数）</summary>
    public const int UnvoicedPeriod = PitchAnalyzer.HopSize;

    /// <summary>音を作る。変える所がなければ元の音をそのまま返す。</summary>
    /// <param name="clip">元の音</param>
    /// <param name="track">元の音のピッチの線（<see cref="PitchAnalyzer.Analyze"/> の結果）</param>
    /// <param name="curve">区切り（<see cref="PitchAnalyzer.HopSize"/> サンプル）ごとの変化（半音）</param>
    public static AudioClip Render(AudioClip clip, PitchTrack track, IReadOnlyList<float> curve)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(curve);
        float[] weight = BuildWeight(clip.FrameCount, curve);
        if (Array.TrueForAll(weight, w => w == 0))
        {
            return clip;
        }

        IReadOnlyList<Grain> grains = PlanGrains(clip.FrameCount, track, curve);
        ReadOnlySpan<float> source = clip.AsSpan();
        int frames = clip.FrameCount;
        var result = new float[frames * AudioClip.Channels];
        var sum = new float[frames];
        var windowSum = new float[frames];
        for (int ch = 0; ch < AudioClip.Channels; ch++)
        {
            Array.Clear(sum);
            Array.Clear(windowSum);
            foreach (Grain g in grains)
            {
                // 元の音の g.Source を中心に ±g.Half を切り出し、出力の g.Target を中心に足す
                for (int i = -g.Half + 1; i < g.Half; i++)
                {
                    int to = g.Target + i;
                    if (to < 0 || to >= frames)
                    {
                        continue;
                    }

                    int from = g.Source + i;
                    float x = from >= 0 && from < frames ? source[from * AudioClip.Channels + ch] : 0f;
                    float w = (float)(0.5 + 0.5 * Math.Cos(Math.PI * i / g.Half));
                    sum[to] += x * w;
                    windowSum[to] += w;
                }
            }

            for (int f = 0; f < frames; f++)
            {
                float dry = source[f * AudioClip.Channels + ch];
                // 窓の重なりの合計で割って音量をそろえる（窓は必ず重なるので合計は 0 にならないが、念のため下限を設ける）
                float wet = sum[f] / Math.Max(windowSum[f], 1e-3f);
                result[f * AudioClip.Channels + ch] = dry + (wet - dry) * weight[f];
            }
        }

        return AudioClip.FromStereo(result);
    }

    /// <summary>切り出し1つ分（元の位置・出力の位置・窓の半分の長さ。単位はサンプル）。</summary>
    /// <param name="Source">元の音の中心</param>
    /// <param name="Target">出力の中心</param>
    /// <param name="Half">窓の長さの半分</param>
    public readonly record struct Grain(int Source, int Target, int Half);

    /// <summary>
    /// 切り出しの計画を作る。元の音の印（1 周期ごと）と、出力の印（新しい周期ごと）を並べ、
    /// 出力の印ごとに一番近い元の印の音を使う。
    /// </summary>
    public static IReadOnlyList<Grain> PlanGrains(int frames, PitchTrack track, IReadOnlyList<float> curve)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(curve);

        // 元の音の印：1 周期ごと（音程のない所は一定の間隔）
        var marks = new List<int>();
        for (double t = 0; t < frames; t += PeriodAt(track, t))
        {
            marks.Add((int)t);
        }

        var grains = new List<Grain>();
        int m = 0;
        for (double t = 0; t < frames; )
        {
            int target = (int)t;
            // 出力の位置に一番近い元の印を探す（印は増える順なので前から進めるだけでよい）
            while (m + 1 < marks.Count && Math.Abs(marks[m + 1] - target) <= Math.Abs(marks[m] - target))
            {
                m++;
            }

            double sourcePeriod = PeriodAt(track, marks[m]);
            bool voiced = track.IsVoiced(marks[m] / PitchAnalyzer.HopSize);
            double ratio = voiced ? Math.Pow(2, CurveAt(curve, t) / 12.0) : 1.0;
            double targetPeriod = sourcePeriod / ratio;
            int half = (int)Math.Ceiling(Math.Max(sourcePeriod, targetPeriod));
            grains.Add(new Grain(marks[m], target, half));
            t += targetPeriod;
        }

        return grains;
    }

    /// <summary>
    /// サンプルごとの「作り直した音を使う割合」（0～1）を作る。変化がある区切りの前後 <see cref="Reach"/> 区切りを 1 にし、
    /// その外側 1 区切りで 0 へなめらかに戻す。
    /// </summary>
    public static float[] BuildWeight(int frames, IReadOnlyList<float> curve)
    {
        ArgumentNullException.ThrowIfNull(curve);
        int hops = (frames + PitchAnalyzer.HopSize - 1) / PitchAnalyzer.HopSize;
        var active = new bool[hops];
        for (int h = 0; h < Math.Min(hops, curve.Count); h++)
        {
            if (Math.Abs(curve[h]) >= MinShift)
            {
                int from = Math.Max(0, h - Reach);
                int to = Math.Min(hops - 1, h + Reach);
                for (int i = from; i <= to; i++)
                {
                    active[i] = true;
                }
            }
        }

        var weight = new float[frames];
        for (int f = 0; f < frames; f++)
        {
            int h = f / PitchAnalyzer.HopSize;
            if (active[h])
            {
                weight[f] = 1;
                continue;
            }

            // 隣の区切りが変える所なら、近づくにつれて 1 に近づける
            float within = (float)(f % PitchAnalyzer.HopSize) / PitchAnalyzer.HopSize;
            bool previous = h > 0 && active[h - 1];
            bool next = h + 1 < hops && active[h + 1];
            weight[f] = Math.Max(previous ? 1 - within : 0, next ? within : 0);
        }

        return weight;
    }

    /// <summary>その位置（サンプル）の元の音の 1 周期の長さ（サンプル）。音程のない所は一定。</summary>
    private static double PeriodAt(PitchTrack track, double sample)
    {
        float note = track[(int)(sample / PitchAnalyzer.HopSize)];
        if (float.IsNaN(note))
        {
            return UnvoicedPeriod;
        }

        return track.SampleRate / (440.0 * Math.Pow(2, (note - 69) / 12.0));
    }

    /// <summary>その位置（サンプル）の変化（半音）。線の外は 0。</summary>
    private static double CurveAt(IReadOnlyList<float> curve, double sample)
    {
        int index = (int)(sample / PitchAnalyzer.HopSize);
        return index < curve.Count ? curve[index] : 0;
    }
}
