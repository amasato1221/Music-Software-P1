using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Separation.Slicing;

/// <summary>
/// 分離したパートの音から、1音ずつの切り出しの候補を見つける。
/// ドラムはキック・スネアなどの種類ごとの立ち上がり（<see cref="DrumTranscriber"/>）、
/// ほかのパートは全体の大きさの立ち上がり（<see cref="OnsetDetector"/>）を音の始まりとし、
/// 次の音の手前（または最大の長さ）までのうち、音が十分小さくなったところを終わりとする。
/// </summary>
public static class SliceDetector
{
    /// <summary>調べるときのサンプリング周波数</summary>
    public const int SampleRate = 44100;

    /// <summary>始まりを少し前にずらす秒数（立ち上がりを欠かさないため）</summary>
    public const double PreRollSeconds = 0.005;

    /// <summary>終わりとみなす大きさ（その音のいちばん大きいところからの dB）</summary>
    public const double TailFloorDb = -40;

    /// <summary>候補にする最短の長さ（秒）</summary>
    public const double MinLengthSeconds = 0.03;

    /// <summary>終わりを探すときの区切り（秒）</summary>
    public const double BlockSeconds = 0.01;

    /// <summary>ドラム以外の音の始まりを探す帯（Hz）</summary>
    public static readonly (double Low, double High) OnsetBand = (30, 11000);

    /// <summary>高さを見積もるとき、立ち上がりの雑音を避けて始まりから飛ばす秒数</summary>
    public const double PitchSkipSeconds = 0.03;

    /// <summary>
    /// 見つける。
    /// </summary>
    /// <param name="audio">モノラルの音</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="isDrums">ドラムのパートか</param>
    /// <param name="options">見つけ方</param>
    /// <param name="cancel">中止</param>
    /// <returns>開始の早い順</returns>
    public static IReadOnlyList<SliceCandidate> Detect(ReadOnlySpan<float> audio, int sampleRate, bool isDrums, SliceDetectionOptions options, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        options = options.Normalized();
        List<Onset> onsets = Thin(isDrums ? DrumOnsets(audio, sampleRate, options, cancel) : PitchedOnsets(audio, sampleRate, options, cancel), options.MinGapSeconds);

        float overall = Peak(audio, 0, audio.Length);
        double duration = (double)audio.Length / sampleRate;
        var result = new List<SliceCandidate>();
        for (int i = 0; i < onsets.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            double start = Math.Max(0, onsets[i].Seconds - PreRollSeconds);
            double next = i + 1 < onsets.Count ? Math.Max(0, onsets[i + 1].Seconds - PreRollSeconds) : duration;
            double limit = Math.Min(Math.Min(next, start + options.MaxLengthSeconds), duration);
            (double end, float peak) = TrimTail(audio, sampleRate, start, limit);
            // 無音（peak が 0）なら end = start なので、ここで除かれる
            if (end - start < MinLengthSeconds)
            {
                continue;
            }

            string label = onsets[i].Label;
            string key = onsets[i].GroupKey;
            double strength = onsets[i].Strength;
            if (!isDrums)
            {
                // 長さは MinLengthSeconds（＞PitchSkipSeconds）以上あるので from ≦ to
                int from = (int)((start + PitchSkipSeconds) * sampleRate);
                int to = Math.Max(from, (int)(end * sampleRate));
                int? note = PitchEstimator.EstimateMidi(audio[from..to], sampleRate);
                label = note is { } n ? SliceLabels.Pitch(n) : SliceLabels.Unpitched;
                key = note is { } m ? "pitch:" + m : "pitch:none";
                strength = peak / overall;
            }

            result.Add(new SliceCandidate(start, end, label, key, strength));
        }

        return result;
    }

    /// <summary>
    /// 似た音（<see cref="SliceCandidate.GroupKey"/> が同じもの）から、いちばん強いもの（同じ強さなら早いもの）を1つずつ選ぶ。
    /// </summary>
    /// <returns>開始の早い順</returns>
    public static IReadOnlyList<SliceCandidate> Representatives(IEnumerable<SliceCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        return candidates
            .GroupBy(c => c.GroupKey)
            .Select(g => g.OrderByDescending(c => c.Strength).ThenBy(c => c.StartSeconds).First())
            .OrderBy(c => c.StartSeconds)
            .ToList();
    }

    /// <summary>
    /// 始まりから <paramref name="limit"/> までのうち、音が十分小さくなったところ（終わり）と、その間のいちばん大きい値。
    /// </summary>
    public static (double EndSeconds, float Peak) TrimTail(ReadOnlySpan<float> audio, int sampleRate, double start, double limit)
    {
        int from = Math.Clamp((int)(start * sampleRate), 0, audio.Length);
        int to = Math.Clamp((int)Math.Ceiling(limit * sampleRate), from, audio.Length);
        int block = Math.Max(1, (int)(BlockSeconds * sampleRate));
        float peak = Peak(audio, from, to);
        if (peak <= 0)
        {
            return (start, 0);
        }

        double floor = peak * Math.Pow(10, TailFloorDb / 20);
        int lastLoud = from;
        for (int b = from; b < to; b += block)
        {
            int blockEnd = Math.Min(to, b + block);
            if (Peak(audio, b, blockEnd) >= floor)
            {
                lastLoud = blockEnd;
            }
        }

        return (Math.Min(limit, (double)lastLoud / sampleRate), peak);
    }

    // ───────────── 内部 ─────────────

    /// <summary>音の始まり（秒・種類・強さ・まとめるときの優先度。小さいほど優先）</summary>
    internal sealed record Onset(double Seconds, string Label, string GroupKey, double Strength, int Priority = 0);

    /// <summary>
    /// ドラムの音の始まり。感度が低いほど弱い音を捨てる（感度 1 で全部、0.5 で強さ 0.15 以上、0 で 0.3 以上）。
    /// 同時に鳴ったときは、キック・スネア・タム（胴の音）をハイハット・シンバルより優先する。
    /// </summary>
    private static IEnumerable<Onset> DrumOnsets(ReadOnlySpan<float> audio, int sampleRate, SliceDetectionOptions options, CancellationToken cancel)
    {
        double minStrength = (1 - options.Sensitivity) * 0.3;
        return DrumTranscriber.Transcribe(audio, sampleRate, cancel)
            .Where(h => h.Strength >= minStrength)
            .Select(h => new Onset(h.Seconds, SliceLabels.Drum(h.Note), "drum:" + h.Note, h.Strength, IsMetal(h.Note) ? 1 : 0))
            .ToList();
    }

    /// <summary>ドラム以外の音の始まり。感度が高いほど低い山も拾う（山の高さ 0.5 - 0.4×感度 以上）。</summary>
    private static IEnumerable<Onset> PitchedOnsets(ReadOnlySpan<float> audio, int sampleRate, SliceDetectionOptions options, CancellationToken cancel)
    {
        var detector = new OnsetDetector(sampleRate);
        float[] rise = OnsetDetector.Rise(detector.BandEnergies(audio, [OnsetBand], cancel)[0]);
        int minGap = Math.Max(1, (int)Math.Ceiling(options.MinGapSeconds / detector.FrameSeconds));
        return OnsetDetector.PickPeaks(rise, 0.5 - 0.4 * options.Sensitivity, 0.05, minGap: minGap)
            .Select(p => new Onset(detector.FrameToSeconds(p.Frame), string.Empty, string.Empty, p.Strength))
            .ToList();
    }

    /// <summary>
    /// 近すぎる始まりを1つにまとめる（時刻は早い方、種類は優先度の高い方、同じ優先度なら強い方）。キックとハイハットが同時に鳴るときなど。
    /// </summary>
    internal static List<Onset> Thin(IEnumerable<Onset> onsets, double minGapSeconds)
    {
        var kept = new List<Onset>();
        foreach (Onset onset in onsets.OrderBy(o => o.Seconds))
        {
            if (kept.Count > 0 && onset.Seconds - kept[^1].Seconds < minGapSeconds)
            {
                if (onset.Priority < kept[^1].Priority || (onset.Priority == kept[^1].Priority && onset.Strength > kept[^1].Strength))
                {
                    kept[^1] = onset with { Seconds = kept[^1].Seconds };
                }

                continue;
            }

            kept.Add(onset);
        }

        return kept;
    }

    /// <summary>ハイハット・シンバル（金物）か</summary>
    internal static bool IsMetal(int note) =>
        note is DrumNotes.ClosedHiHat or DrumNotes.OpenHiHat or DrumNotes.Crash or DrumNotes.Ride;

    private static float Peak(ReadOnlySpan<float> audio, int from, int to)
    {
        float peak = 0;
        for (int i = from; i < to; i++)
        {
            peak = Math.Max(peak, Math.Abs(audio[i]));
        }

        return peak;
    }
}
