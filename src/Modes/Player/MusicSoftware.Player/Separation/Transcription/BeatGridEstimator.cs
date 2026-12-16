
namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>曲の拍の並び（テンポと、拍の頭の位置）。</summary>
/// <param name="Tempo">テンポ（BPM、小数第2位まで）</param>
/// <param name="FirstBeatSeconds">曲の頭からいちばん近い拍の頭の位置（秒、0 以上で1拍より短い）</param>
public sealed record BeatGrid(double Tempo, double FirstBeatSeconds)
{
    /// <summary>
    /// 曲の頭の前に足す拍数（0 以上 1 未満）。秒を拍にするとき（拍 = 秒 × テンポ / 60 ＋ この値）に足すと、
    /// 曲の拍の頭がちょうど整数の拍になり、グリッドが曲の拍に合う。拍の頭が 0 秒ならば 0。
    /// </summary>
    /// <param name="tempo">テンポ（BPM）</param>
    /// <param name="firstBeatSeconds">拍の頭の位置（秒）</param>
    public static double LeadInBeats(double tempo, double firstBeatSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tempo);
        double phase = BeatGridEstimator.Wrap(firstBeatSeconds * tempo / 60);
        return phase < BeatGridEstimator.ZeroPhaseBeats ? 0 : 1 - phase;
    }
}

/// <summary>
/// おおよそのテンポのまわりを細かく探して、テンポ（0.01 BPM 単位）と拍の頭の位置を同時に求める。
/// 立ち上がりの強さの並びに等間隔の「くし」を当て、くしの歯の位置の強さの平均がいちばん大きいテンポと位置を選ぶ。
/// テンポを整数に丸めると曲の後半ほど原曲とずれ、拍の頭の位置を見ないとグリッドが拍からずれるため。
/// </summary>
public static class BeatGridEstimator
{
    /// <summary>おおよそのテンポから探す幅（±、割合）</summary>
    public const double SearchRatio = 0.03;

    /// <summary>テンポを探す刻み（BPM）</summary>
    public const double TempoStep = 0.01;

    /// <summary>拍の頭の位置を探す刻み（フレーム）</summary>
    public const double PhaseStep = 0.5;

    /// <summary>この拍数より拍の頭が曲の頭に近ければ 0 とみなす（1拍近い空白を足さないため）</summary>
    public const double ZeroPhaseBeats = 0.02;

    /// <summary>
    /// 求める。立ち上がりがほとんどなければ、おおよそのテンポ（小数第2位に丸める）と 0 秒を返す。
    /// </summary>
    /// <param name="novelty">立ち上がりの強さ（フレームごと）</param>
    /// <param name="frameSeconds">1フレームの秒数</param>
    /// <param name="frameOffsetSeconds">フレーム 0 の位置（秒）</param>
    /// <param name="roughTempo">おおよそのテンポ（<see cref="TempoEstimator.Estimate"/>）</param>
    /// <param name="cancel">中止</param>
    public static BeatGrid Fit(IReadOnlyList<float> novelty, double frameSeconds, double frameOffsetSeconds, double roughTempo, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(novelty);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameSeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roughTempo);
        double fallbackTempo = Math.Round(roughTempo, 2);
        double[] data = TempoEstimator.Smooth(novelty);
        if (data.Length == 0 || data.Max() <= 0)
        {
            return new BeatGrid(fallbackTempo, 0);
        }

        double bestScore = double.NegativeInfinity;
        double bestTempo = fallbackTempo;
        double bestPhase = 0;
        int steps = (int)Math.Round(roughTempo * SearchRatio / TempoStep);
        for (int s = -steps; s <= steps; s++)
        {
            cancel.ThrowIfCancellationRequested();
            double tempo = Math.Round(roughTempo + s * TempoStep, 2);
            double period = 60 / tempo / frameSeconds;
            for (double phase = 0; phase < period; phase += PhaseStep)
            {
                double score = CombScore(data, phase, period);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestTempo = tempo;
                    bestPhase = phase;
                }
            }
        }

        double beatSeconds = 60 / bestTempo;
        double first = Wrap((bestPhase * frameSeconds + frameOffsetSeconds) / beatSeconds) * beatSeconds;
        return new BeatGrid(bestTempo, first);
    }

    /// <summary>くしの歯（phase, phase+period, …）の位置の強さの平均（間は直線でつなぐ）。</summary>
    internal static double CombScore(double[] data, double phase, double period)
    {
        double sum = 0;
        int count = 0;
        for (double x = phase; x <= data.Length - 1; x += period)
        {
            int i = (int)x;
            double frac = x - i;
            double next = i + 1 < data.Length ? data[i + 1] : data[i];
            sum += data[i] * (1 - frac) + next * frac;
            count++;
        }

        return count == 0 ? 0 : sum / count;
    }

    /// <summary>0 以上 1 未満に折り返す</summary>
    internal static double Wrap(double value)
    {
        double wrapped = value - Math.Floor(value);
        return wrapped >= 1 ? 0 : wrapped;
    }
}
