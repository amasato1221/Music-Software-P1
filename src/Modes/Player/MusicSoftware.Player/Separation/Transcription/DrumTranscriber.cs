namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>ドラムの音の種類（GM ドラムのノート番号）。</summary>
public static class DrumNotes
{
    /// <summary>キック（バスドラム）</summary>
    public const int Kick = 36;

    /// <summary>スネア</summary>
    public const int Snare = 38;

    /// <summary>ハイハット（閉）</summary>
    public const int ClosedHiHat = 42;
}

/// <summary>見つけたドラムの音1つ。</summary>
/// <param name="Seconds">位置（秒）</param>
/// <param name="Note">GM ドラムのノート番号</param>
/// <param name="Strength">強さ（0～1）</param>
public sealed record DrumHit(double Seconds, int Note, double Strength);

/// <summary>
/// 分離したドラムの音から、キック・スネア・ハイハットの位置を見つける（AI を使わない簡単な方法）。
/// 低い帯（キック）・中くらいの帯（スネア）・高い帯（ハイハット）ごとに大きさの立ち上がりを拾い、
/// その帯のいちばん大きい音に比べて小さすぎるもの、同じ時刻にほかの帯の方がずっと大きいもの（もれ）は捨てる。
/// タム・シンバルは見分けない（近い帯の音として拾われることがある）。
/// </summary>
public static class DrumTranscriber
{
    /// <summary>キックの帯（Hz）</summary>
    public static readonly (double Low, double High) KickBand = (40, 130);

    /// <summary>スネアの帯（Hz）</summary>
    public static readonly (double Low, double High) SnareBand = (1000, 5000);

    /// <summary>ハイハットの帯（Hz）</summary>
    public static readonly (double Low, double High) HiHatBand = (8000, 16000);

    /// <summary>拾う山の高さ（帯の中の最大の増え方を 1 として）</summary>
    public const double PeakThreshold = 0.2;

    /// <summary>
    /// 音として数える大きさ（帯の中のいちばん大きい音に対して。これより小さいのはほかの音のもれとみなす）。
    /// キック・スネアは -11dB、ハイハットはスネアの高い音にうもれやすいので -20dB まで。
    /// </summary>
    public static IReadOnlyList<double> LoudnessRatios { get; } = [0.08, 0.08, 0.01];

    /// <summary>同じ時刻とみなすフレーム数（後ろ）</summary>
    public const int CoincidenceFrames = 2;

    /// <summary>
    /// ほかの音のもれを見分ける決まり：帯 b の音として数えるには、同じ時刻の帯 Other の大きさの Ratio 倍以上が要る。
    /// キックはスネアの 1/10 以上（スネアの低い音のもれを除く）、
    /// スネアはキックの 1/20 以上かつハイハットの 3/100 以上（キックのアタック・ハイハットのもれを除く。ハイハットのもれは 1/100 程度）。
    /// ハイハットはキックと同時に鳴ることが多く、キックとの比では見分けられないため決まりを置かない（<see cref="SilenceRatio"/> だけ）。
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<(int Other, double Ratio)>> LeakRules { get; } =
    [
        [(1, 0.1)],
        [(0, 0.05), (2, 0.03)],
        [],
    ];

    /// <summary>どの帯でも、すべての帯でいちばん大きい音に対してこれより小さい音（-40dB）は数えない（ほぼ無音の帯の揺れを拾わないため）</summary>
    public const double SilenceRatio = 1e-4;

    /// <summary>
    /// 見つける。
    /// </summary>
    /// <param name="audio">モノラルの音</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="cancel">中止</param>
    /// <returns>位置の早い順（同じ位置ならノート番号の小さい順）</returns>
    public static IReadOnlyList<DrumHit> Transcribe(ReadOnlySpan<float> audio, int sampleRate, CancellationToken cancel)
    {
        var detector = new OnsetDetector(sampleRate);
        (double, double)[] bands = [KickBand, SnareBand, HiHatBand];
        int[] notes = [DrumNotes.Kick, DrumNotes.Snare, DrumNotes.ClosedHiHat];
        float[][] energy = detector.BandEnergies(audio, bands, cancel);
        var hits = new List<DrumHit>();
        float overall = energy.Max(e => e.Length == 0 ? 0 : e.Max());
        for (int b = 0; b < bands.Length; b++)
        {
            float[] rise = OnsetDetector.Rise(energy[b]);
            float loudest = energy[b].Length == 0 ? 0 : energy[b].Max();
            foreach ((int frame, double strength) in OnsetDetector.PickPeaks(rise, PeakThreshold, 0.05, minGap: 6))
            {
                // 立ち上がった後の大きさが、この帯のいちばん大きい音に比べて小さければもれとみなす
                float level = After(energy[b], frame);
                if (level < LoudnessRatios[b] * loudest || level < SilenceRatio * overall || IsLeak(energy, b, frame, level))
                {
                    continue;
                }

                hits.Add(new DrumHit(detector.FrameToSeconds(frame), notes[b], Math.Sqrt(level / loudest)));
            }
        }

        return hits.OrderBy(h => h.Seconds).ThenBy(h => h.Note).ToList();
    }

    /// <summary>ほかの帯の音のもれか（<see cref="LeakRules"/>）</summary>
    internal static bool IsLeak(float[][] energy, int band, int frame, float level) =>
        LeakRules[band].Any(rule => level < rule.Ratio * After(energy[rule.Other], frame));

    /// <summary>そのフレームから <see cref="CoincidenceFrames"/> フレーム後までの最大</summary>
    internal static float After(float[] data, int frame)
    {
        float max = 0;
        for (int t = frame; t <= Math.Min(data.Length - 1, frame + CoincidenceFrames); t++)
        {
            max = Math.Max(max, data[t]);
        }

        return max;
    }
}
