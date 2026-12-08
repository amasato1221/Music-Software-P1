namespace MusicSoftware.Sequencer.Export;

/// <summary>
/// 2次 IIR フィルター（直接形 II 転置、倍精度）。係数は RBJ の Audio EQ Cookbook と BS.1770 による。
/// 1 チャンネル分の状態を持つ。
/// </summary>
public sealed class Biquad
{
    private readonly double _b0;
    private readonly double _b1;
    private readonly double _b2;
    private readonly double _a1;
    private readonly double _a2;
    private double _z1;
    private double _z2;

    private Biquad(double b0, double b1, double b2, double a0, double a1, double a2)
    {
        _b0 = b0 / a0;
        _b1 = b1 / a0;
        _b2 = b2 / a0;
        _a1 = a1 / a0;
        _a2 = a2 / a0;
    }

    /// <summary>1 サンプル処理する。</summary>
    public double Process(double x)
    {
        double y = (_b0 * x) + _z1;
        _z1 = (_b1 * x) - (_a1 * y) + _z2;
        _z2 = (_b2 * x) - (_a2 * y);
        return y;
    }

    /// <summary>ローパス（Q=1/√2）</summary>
    public static Biquad LowPass(int sampleRate, double frequency)
    {
        (double cos, double alpha) = Prepare(sampleRate, frequency, Math.Sqrt(0.5));
        return new Biquad((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
    }

    /// <summary>ハイパス（Q=1/√2）</summary>
    public static Biquad HighPass(int sampleRate, double frequency)
    {
        (double cos, double alpha) = Prepare(sampleRate, frequency, Math.Sqrt(0.5));
        return new Biquad((1 + cos) / 2, -(1 + cos), (1 + cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
    }

    /// <summary>ローシェルフ（傾き S=1）</summary>
    public static Biquad LowShelf(int sampleRate, double frequency, double gainDb)
    {
        double a = Math.Pow(10, gainDb / 40);
        (double cos, double alpha) = Prepare(sampleRate, frequency, Math.Sqrt(0.5));
        double sq = 2 * Math.Sqrt(a) * alpha;
        return new Biquad(
            a * ((a + 1) - ((a - 1) * cos) + sq),
            2 * a * ((a - 1) - ((a + 1) * cos)),
            a * ((a + 1) - ((a - 1) * cos) - sq),
            (a + 1) + ((a - 1) * cos) + sq,
            -2 * ((a - 1) + ((a + 1) * cos)),
            (a + 1) + ((a - 1) * cos) - sq);
    }

    /// <summary>ハイシェルフ（傾き S=1）</summary>
    public static Biquad HighShelf(int sampleRate, double frequency, double gainDb)
    {
        double a = Math.Pow(10, gainDb / 40);
        (double cos, double alpha) = Prepare(sampleRate, frequency, Math.Sqrt(0.5));
        double sq = 2 * Math.Sqrt(a) * alpha;
        return new Biquad(
            a * ((a + 1) + ((a - 1) * cos) + sq),
            -2 * a * ((a - 1) + ((a + 1) * cos)),
            a * ((a + 1) + ((a - 1) * cos) - sq),
            (a + 1) - ((a - 1) * cos) + sq,
            2 * ((a - 1) - ((a + 1) * cos)),
            (a + 1) - ((a - 1) * cos) - sq);
    }

    /// <summary>BS.1770 の K 特性 1段目（頭部の影響を表す高域シェルフ）</summary>
    public static Biquad KWeightingShelf(int sampleRate)
    {
        const double f0 = 1681.974450955533;
        const double gain = 3.999843853973347;
        const double q = 0.7071752369554196;
        double k = Math.Tan(Math.PI * f0 / sampleRate);
        double vh = Math.Pow(10, gain / 20);
        double vb = Math.Pow(vh, 0.4996667741545416);
        double a0 = 1 + (k / q) + (k * k);
        return new Biquad(vh + (vb * k / q) + (k * k), 2 * ((k * k) - vh), vh - (vb * k / q) + (k * k), a0, 2 * ((k * k) - 1), 1 - (k / q) + (k * k));
    }

    /// <summary>BS.1770 の K 特性 2段目（RLB ハイパス）</summary>
    public static Biquad KWeightingHighPass(int sampleRate)
    {
        const double f0 = 38.13547087602444;
        const double q = 0.5003270373238773;
        double k = Math.Tan(Math.PI * f0 / sampleRate);
        double a0 = 1 + (k / q) + (k * k);
        // 分子は 1, -2, 1 のまま（正規化しない）。分母だけ a0 で割る
        return new Biquad(1, -2, 1, 1, 2 * ((k * k) - 1) / a0, (1 - (k / q) + (k * k)) / a0);
    }

    private static (double Cos, double Alpha) Prepare(int sampleRate, double frequency, double q)
    {
        double w0 = 2 * Math.PI * Math.Min(frequency, sampleRate * 0.49) / sampleRate;
        return (Math.Cos(w0), Math.Sin(w0) / (2 * q));
    }
}
