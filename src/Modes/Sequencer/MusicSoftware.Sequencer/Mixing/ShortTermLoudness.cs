using MusicSoftware.Sequencer.Export;

namespace MusicSoftware.Sequencer.Mixing;

/// <summary>
/// 再生中のマスターのラウドネス（直近 3 秒、ショートターム LUFS。ITU-R BS.1770 の K 特性）。docs/02_詳細設計書.md 6.7.2。
/// 100ms ごとの平均の二乗和を <see cref="Blocks"/> 個まで輪にためて、たまった分の平均から求める（400ms たまるまでは -∞）。
/// 音のスレッドで <see cref="Add"/> を呼び、画面のスレッドで <see cref="Lufs"/> を読む（値は1つの double を
/// <see cref="Volatile"/> で読み書きするだけなので、ロックはいらない）。<see cref="Add"/> は new しない。
/// </summary>
public sealed class ShortTermLoudness
{
    /// <summary>ためる 100ms のブロックの数（30 個＝3 秒）</summary>
    public const int Blocks = 30;

    /// <summary>値を出すのに最低限いるブロックの数（4 個＝400ms）</summary>
    public const int MinBlocks = 4;

    private readonly Biquad[] _shelf = new Biquad[2];
    private readonly Biquad[] _highPass = new Biquad[2];
    private readonly double[] _ring = new double[Blocks];
    private readonly int _blockFrames;
    private int _ringCount;
    private int _ringNext;
    private double _sum;
    private int _frames;
    private double _lufs = double.NegativeInfinity;

    /// <summary>作成する。</summary>
    public ShortTermLoudness(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
        for (int ch = 0; ch < 2; ch++)
        {
            _shelf[ch] = Biquad.KWeightingShelf(sampleRate);
            _highPass[ch] = Biquad.KWeightingHighPass(sampleRate);
        }

        _blockFrames = sampleRate / 10;
    }

    /// <summary>直近のラウドネス（LUFS。無音・400ms たまる前は -∞）</summary>
    public double Lufs => Volatile.Read(ref _lufs);

    /// <summary>ステレオ交互の float を足す（端の 1 サンプルは捨てる）。</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            double l = _highPass[0].Process(_shelf[0].Process(samples[i]));
            double r = _highPass[1].Process(_shelf[1].Process(samples[i + 1]));
            _sum += (l * l) + (r * r);
            if (++_frames == _blockFrames)
            {
                PushBlock(_sum / _blockFrames);
                _sum = 0;
                _frames = 0;
            }
        }
    }

    /// <summary>ためた分を消す（-∞ に戻す）。</summary>
    public void Reset()
    {
        Array.Clear(_ring);
        _ringCount = 0;
        _ringNext = 0;
        _sum = 0;
        _frames = 0;
        Volatile.Write(ref _lufs, double.NegativeInfinity);
    }

    /// <summary>LUFS を「-14.2 LUFS」の形にする。-∞・NaN は「-- LUFS」。</summary>
    public static string Format(double lufs) =>
        double.IsFinite(lufs) ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{lufs:0.0} LUFS") : "-- LUFS";

    private void PushBlock(double meanSquare)
    {
        _ring[_ringNext] = meanSquare;
        _ringNext = (_ringNext + 1) % Blocks;
        _ringCount = Math.Min(_ringCount + 1, Blocks);
        if (_ringCount < MinBlocks)
        {
            return;
        }

        double total = 0;
        for (int i = 0; i < _ringCount; i++)
        {
            total += _ring[i];
        }

        Volatile.Write(ref _lufs, LoudnessMeter.Loudness(total / _ringCount));
    }
}
