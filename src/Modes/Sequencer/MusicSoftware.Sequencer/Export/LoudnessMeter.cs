namespace MusicSoftware.Sequencer.Export;

/// <summary>
/// ITU-R BS.1770-4 のラウドネス（LUFS、ゲート付きの積分値）と、サンプルピーク、
/// 帯域ごとのエネルギー（低域 250Hz 未満・中域・高域 4kHz 以上）を測る。ステレオ交互の float を順に渡す。
/// </summary>
public sealed class LoudnessMeter
{
    /// <summary>低域と中域の境目（Hz）</summary>
    public const double LowSplitHz = 250;

    /// <summary>中域と高域の境目（Hz）</summary>
    public const double HighSplitHz = 4000;

    private const double AbsoluteGate = -70;
    private const double RelativeGate = -10;

    private readonly Biquad[] _kShelf = new Biquad[2];
    private readonly Biquad[] _kHighPass = new Biquad[2];
    private readonly Biquad _lowPass;
    private readonly Biquad _midHighPass;
    private readonly Biquad _midLowPass;
    private readonly Biquad _highPass;
    private readonly int _subBlockFrames;
    private readonly List<double> _subBlocks = new();
    private double _subBlockSum;
    private int _subBlockCount;
    private double _peak;
    private double _low;
    private double _mid;
    private double _high;

    /// <summary>作成する。</summary>
    public LoudnessMeter(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
        for (int ch = 0; ch < 2; ch++)
        {
            _kShelf[ch] = Biquad.KWeightingShelf(sampleRate);
            _kHighPass[ch] = Biquad.KWeightingHighPass(sampleRate);
        }

        _lowPass = Biquad.LowPass(sampleRate, LowSplitHz);
        _midHighPass = Biquad.HighPass(sampleRate, LowSplitHz);
        _midLowPass = Biquad.LowPass(sampleRate, HighSplitHz);
        _highPass = Biquad.HighPass(sampleRate, HighSplitHz);
        _subBlockFrames = sampleRate / 10;
    }

    /// <summary>測ったフレーム数</summary>
    public long Frames { get; private set; }

    /// <summary>ステレオ交互の float を足す。</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            double l = samples[i];
            double r = samples[i + 1];
            _peak = Math.Max(_peak, Math.Max(Math.Abs(l), Math.Abs(r)));

            double kl = _kHighPass[0].Process(_kShelf[0].Process(l));
            double kr = _kHighPass[1].Process(_kShelf[1].Process(r));
            _subBlockSum += (kl * kl) + (kr * kr);
            if (++_subBlockCount == _subBlockFrames)
            {
                _subBlocks.Add(_subBlockSum / _subBlockFrames);
                _subBlockSum = 0;
                _subBlockCount = 0;
            }

            double mono = (l + r) * 0.5;
            double lo = _lowPass.Process(mono);
            double mi = _midLowPass.Process(_midHighPass.Process(mono));
            double hi = _highPass.Process(mono);
            _low += lo * lo;
            _mid += mi * mi;
            _high += hi * hi;
            Frames++;
        }
    }

    /// <summary>結果を求める。</summary>
    public AudioAnalysis GetResult() => new(IntegratedLufs(), ToDb(_peak), RatioDb(_low, _mid), RatioDb(_high, _mid));

    /// <summary>振幅を dB にする（0 以下は -∞）。</summary>
    internal static double ToDb(double amplitude) => amplitude > 0 ? 20 * Math.Log10(amplitude) : double.NegativeInfinity;

    /// <summary>エネルギーの比を dB にする（どちらかが 0 なら 0dB とみなす）。</summary>
    internal static double RatioDb(double energy, double reference) =>
        energy > 0 && reference > 0 ? 10 * Math.Log10(energy / reference) : 0;

    /// <summary>平均の二乗和からラウドネスを求める。</summary>
    internal static double Loudness(double meanSquare) => meanSquare > 0 ? -0.691 + (10 * Math.Log10(meanSquare)) : double.NegativeInfinity;

    private double IntegratedLufs()
    {
        // 400ms のブロック（100ms ずつずらす＝75% 重ね）
        var blocks = new List<double>();
        for (int i = 3; i < _subBlocks.Count; i++)
        {
            blocks.Add((_subBlocks[i - 3] + _subBlocks[i - 2] + _subBlocks[i - 1] + _subBlocks[i]) / 4);
        }

        // 絶対ゲート（-70 LUFS）
        var gated = blocks.Where(z => Loudness(z) > AbsoluteGate).ToList();
        if (gated.Count == 0)
        {
            return double.NegativeInfinity;
        }

        // 相対ゲート（絶対ゲート後の平均 -10 LU）
        double threshold = Loudness(gated.Average()) + RelativeGate;
        var relative = gated.Where(z => Loudness(z) > threshold).ToList();
        return Loudness(relative.Average());
    }
}

/// <summary>解析の結果。</summary>
/// <param name="IntegratedLufs">ラウドネス（LUFS。無音なら -∞）</param>
/// <param name="PeakDb">サンプルピーク（dBFS。無音なら -∞）</param>
/// <param name="LowMinusMidDb">低域と中域のエネルギーの差（dB）</param>
/// <param name="HighMinusMidDb">高域と中域のエネルギーの差（dB）</param>
public sealed record AudioAnalysis(double IntegratedLufs, double PeakDb, double LowMinusMidDb, double HighMinusMidDb)
{
    /// <summary>無音か（ゲートを通るブロックがない）</summary>
    public bool IsSilent => double.IsNegativeInfinity(IntegratedLufs);
}
