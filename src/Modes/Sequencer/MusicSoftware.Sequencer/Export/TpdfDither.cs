namespace MusicSoftware.Sequencer.Export;

/// <summary>
/// TPDF（三角分布）ディザ。16bit に落とすとき、量子化の誤差がひずみとして聞こえないように、
/// ±1 LSB の三角分布の雑音を足す。乱数の種を固定すれば同じ結果になる（テスト用）。
/// </summary>
public sealed class TpdfDither
{
    private readonly Random _random;

    /// <summary>作成する。</summary>
    /// <param name="seed">乱数の種（null なら毎回変わる）</param>
    public TpdfDither(int? seed = null)
    {
        _random = seed is int s ? new Random(s) : new Random();
    }

    /// <summary>1 サンプル分の雑音（-1～1 の範囲を 16bit の LSB 単位にしたもの）。</summary>
    public float NextNoise()
    {
        // 一様乱数2つの差は -1～1 の三角分布になる
        double lsb = 1.0 / short.MaxValue;
        return (float)((_random.NextDouble() - _random.NextDouble()) * lsb);
    }
}
