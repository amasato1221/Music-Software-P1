namespace MusicSoftware.Sequencer.Export;

/// <summary>
/// ステレオ連動のコンプレッサー（ピーク検出、dB 領域でアタック・リリースを平滑化）。
/// しきい値を超えた分を比率で縮める。比率が 1 以下なら何もしない。
/// </summary>
public sealed class Compressor
{
    private readonly double _thresholdDb;
    private readonly double _slope;
    private readonly double _attack;
    private readonly double _release;
    private double _reductionDb;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="thresholdDb">しきい値（dBFS）</param>
    /// <param name="ratio">比率（1 以上）</param>
    /// <param name="attackMs">アタック（ミリ秒）</param>
    /// <param name="releaseMs">リリース（ミリ秒）</param>
    public Compressor(int sampleRate, double thresholdDb, double ratio, double attackMs = 10, double releaseMs = 150)
    {
        _thresholdDb = thresholdDb;
        _slope = ratio > 1 ? 1 - (1 / ratio) : 0;
        _attack = Math.Exp(-1000.0 / (attackMs * sampleRate));
        _release = Math.Exp(-1000.0 / (releaseMs * sampleRate));
    }

    /// <summary>最大の圧縮量（dB、正の値）</summary>
    public double MaxReductionDb { get; private set; }

    /// <summary>ステレオ交互の float をその場で処理する。</summary>
    public void Process(Span<float> samples)
    {
        if (_slope == 0)
        {
            return;
        }

        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            double level = Math.Max(Math.Abs(samples[i]), Math.Abs(samples[i + 1]));
            double levelDb = level > 1e-9 ? 20 * Math.Log10(level) : -180;
            double target = levelDb > _thresholdDb ? (levelDb - _thresholdDb) * _slope : 0;

            // 圧縮を深くするときはアタック、戻すときはリリースの速さで近づける
            double coef = target > _reductionDb ? _attack : _release;
            _reductionDb = target + ((_reductionDb - target) * coef);
            MaxReductionDb = Math.Max(MaxReductionDb, _reductionDb);
            float gain = (float)Math.Pow(10, -_reductionDb / 20);
            samples[i] *= gain;
            samples[i + 1] *= gain;
        }
    }
}
