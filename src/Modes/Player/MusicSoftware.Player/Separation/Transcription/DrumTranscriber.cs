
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

    /// <summary>低いタム</summary>
    public const int LowTom = 45;

    /// <summary>ハイハット（開）</summary>
    public const int OpenHiHat = 46;

    /// <summary>高いタム</summary>
    public const int HighTom = 48;

    /// <summary>クラッシュシンバル</summary>
    public const int Crash = 49;

    /// <summary>ライドシンバル</summary>
    public const int Ride = 51;
}

/// <summary>見つけたドラムの音1つ。</summary>
/// <param name="Seconds">位置（秒）</param>
/// <param name="Note">GM ドラムのノート番号</param>
/// <param name="Strength">強さ（0～1）</param>
public sealed record DrumHit(double Seconds, int Note, double Strength);

/// <summary>
/// 分離したドラムの音から、キック・スネア・ハイハット・タム・シンバルの位置を見つける（AI を使わない簡単な方法）。
/// 低い帯（キック）・中くらいの帯（スネア）・高い帯（ハイハット・シンバル）・タムの帯ごとに大きさの立ち上がりを拾い、
/// その帯のいちばん大きい音に比べて小さすぎるもの、同じ時刻にほかの帯の方がずっと大きいもの（もれ）は捨てる。
/// 高い帯の音は減り方の速さで、閉じたハイハット（すぐ消える）・開いたハイハット・シンバル（長く残る）に分け、
/// シンバルは近くに続けて鳴るもの（刻み）をライド、ぽつんと鳴るものをクラッシュとする。
/// タムは帯の中の低い側と高い側のどちらが大きいかで、低いタム・高いタムに分ける。どれも目安。
/// </summary>
public static class DrumTranscriber
{
    /// <summary>キックの帯（Hz）</summary>
    public static readonly (double Low, double High) KickBand = (40, 130);

    /// <summary>スネアの帯（Hz）</summary>
    public static readonly (double Low, double High) SnareBand = (1000, 5000);

    /// <summary>ハイハット・シンバルの帯（Hz）</summary>
    public static readonly (double Low, double High) HiHatBand = (8000, 16000);

    /// <summary>タムの帯（Hz）</summary>
    public static readonly (double Low, double High) TomBand = (140, 400);

    /// <summary>低いタムと高いタムの境（Hz）</summary>
    public const double TomSplitHz = 220;

    /// <summary>帯の番号（<see cref="Transcribe"/> の中の並び）</summary>
    internal const int Kick = 0, Snare = 1, HiHat = 2, Tom = 3, TomLow = 4, TomHigh = 5;

    /// <summary>拾う山の高さ（帯の中の最大の増え方を 1 として）</summary>
    public const double PeakThreshold = 0.2;

    /// <summary>
    /// 音として数える大きさ（帯の中のいちばん大きい音に対して。これより小さいのはほかの音のもれとみなす）。
    /// キック・スネア・タムは -11dB、ハイハットはスネアの高い音にうもれやすいので -20dB まで。
    /// </summary>
    public static IReadOnlyList<double> LoudnessRatios { get; } = [0.08, 0.08, 0.01, 0.08];

    /// <summary>同じ時刻とみなすフレーム数（後ろ）</summary>
    public const int CoincidenceFrames = 2;

    /// <summary>
    /// ほかの音のもれを見分ける決まり：帯 b の音として数えるには、同じ時刻の帯 Other の大きさの Ratio 倍以上が要る。
    /// キックはスネアの 1/10 以上かつタムの 1/2 以上（スネアの低い音・タムの低い音のもれを除く）、
    /// スネアはキックの 1/20 以上かつハイハットの 3/100 以上（キックのアタック・ハイハットのもれを除く。スネアは胴鳴りがタムの帯にも出るため、タムとの比は見ない）。
    /// ハイハットはキックと同時に鳴ることが多く、キックとの比では見分けられないため決まりを置かない（<see cref="SilenceRatio"/> だけ）。
    /// タムはキックの 2 倍以上かつスネアと同じ以上かつハイハットの 10 倍以上（キックの高い音・スネアの胴鳴りを除く。スネアは高い帯にも大きく鳴るがタムはほとんど鳴らない）。
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<(int Other, double Ratio)>> LeakRules { get; } =
    [
        [(Snare, 0.1), (Tom, 0.5)],
        [(Kick, 0.05), (HiHat, 0.03)],
        [],
        [(Kick, 2.0), (Snare, 1.0), (HiHat, 10.0)],
    ];

    /// <summary>どの帯でも、すべての帯でいちばん大きい音に対してこれより小さい音（-40dB）は数えない（ほぼ無音の帯の揺れを拾わないため）</summary>
    public const double SilenceRatio = 1e-4;

    /// <summary>減り方を測るのは、立ち上がりからこの秒数後まで（次の音が先に来ればその手前まで）</summary>
    public const double DecaySeconds = 0.2;

    /// <summary>減り方を測るのに要る最短のフレーム数（これより早く次の音が来れば閉じたハイハットとみなす）</summary>
    public const int MinDecayFrames = 4;

    /// <summary>これより速く減る（dB/秒）高い帯の音は閉じたハイハット</summary>
    public const double ClosedDecayDbPerSecond = 100;

    /// <summary>これより遅く減る（dB/秒）高い帯の音はシンバル</summary>
    public const double CymbalDecayDbPerSecond = 25;

    /// <summary>シンバルの前後この秒数以内に別のシンバルがあればライド（刻み）、なければクラッシュ</summary>
    public const double RideGapSeconds = 0.6;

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
        (double, double)[] bands = [KickBand, SnareBand, HiHatBand, TomBand, (TomBand.Low, TomSplitHz), (TomSplitHz, TomBand.High)];
        float[][] energy = detector.BandEnergies(audio, bands, cancel);
        var hits = new List<DrumHit>();
        var cymbals = new List<(double Seconds, double Strength)>();
        float overall = energy.Take(TomLow).Max(e => e.Length == 0 ? 0 : e.Max());
        int decayFrames = (int)Math.Ceiling(DecaySeconds / detector.FrameSeconds);
        for (int b = Kick; b <= Tom; b++)
        {
            float[] rise = OnsetDetector.Rise(energy[b]);
            float loudest = energy[b].Length == 0 ? 0 : energy[b].Max();
            IReadOnlyList<(int Frame, double Strength)> peaks = OnsetDetector.PickPeaks(rise, PeakThreshold, 0.05, minGap: 6);
            for (int p = 0; p < peaks.Count; p++)
            {
                int frame = peaks[p].Frame;

                // 立ち上がった後の大きさが、この帯のいちばん大きい音に比べて小さければもれとみなす
                float level = After(energy[b], frame);
                if (level < LoudnessRatios[b] * loudest || level < SilenceRatio * overall || IsLeak(energy, b, frame, level))
                {
                    continue;
                }

                double seconds = detector.FrameToSeconds(frame);
                double strength = Math.Sqrt(level / loudest);
                int note;
                if (b == HiHat)
                {
                    int next = p + 1 < peaks.Count ? peaks[p + 1].Frame : int.MaxValue;
                    double rate = DecayRate(energy[b], frame, Math.Min(frame + decayFrames, next - 1), detector.FrameSeconds);
                    if (rate < CymbalDecayDbPerSecond)
                    {
                        cymbals.Add((seconds, strength));
                        continue;
                    }

                    note = rate > ClosedDecayDbPerSecond ? DrumNotes.ClosedHiHat : DrumNotes.OpenHiHat;
                }
                else if (b == Tom)
                {
                    note = After(energy[TomHigh], frame) >= After(energy[TomLow], frame) ? DrumNotes.HighTom : DrumNotes.LowTom;
                }
                else
                {
                    note = b == Kick ? DrumNotes.Kick : DrumNotes.Snare;
                }

                hits.Add(new DrumHit(seconds, note, strength));
            }
        }

        hits.AddRange(ClassifyCymbals(cymbals));
        return hits.OrderBy(h => h.Seconds).ThenBy(h => h.Note).ToList();
    }

    /// <summary>立ち上がる前の大きさにこの倍率以内まで戻ったら、その音はもう消えた（閉じたハイハット）とみなす</summary>
    public const double BackToBeforeRatio = 1.2;

    /// <summary>
    /// 立ち上がりから <paramref name="until"/> フレームまでの減り方（dB/秒、正の値ほど速く消える）。
    /// 測る間が <see cref="MinDecayFrames"/> より短いとき、または立ち上がる前の大きさ（シンバルの残りなど）まで戻ったときは、
    /// とても速い（閉じたハイハット）とみなして無限大を返す。
    /// </summary>
    internal static double DecayRate(float[] energy, int frame, int until, double frameSeconds)
    {
        int end = Math.Min(until, energy.Length - 1);
        double before = frame >= 2 ? energy[frame - 2] : 0;
        if (end - frame < MinDecayFrames || energy[end] <= before * BackToBeforeRatio)
        {
            return double.PositiveInfinity;
        }

        double peak = After(energy, frame);
        return 10 * Math.Log10(peak / energy[end]) / ((end - frame) * frameSeconds);
    }

    /// <summary>シンバルを、近くに別のシンバルがあればライド、なければクラッシュにする。</summary>
    internal static IEnumerable<DrumHit> ClassifyCymbals(IReadOnlyList<(double Seconds, double Strength)> cymbals) =>
        cymbals.Select((c, i) =>
        {
            bool near = (i > 0 && c.Seconds - cymbals[i - 1].Seconds <= RideGapSeconds)
                || (i + 1 < cymbals.Count && cymbals[i + 1].Seconds - c.Seconds <= RideGapSeconds);
            return new DrumHit(c.Seconds, near ? DrumNotes.Ride : DrumNotes.Crash, c.Strength);
        });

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
