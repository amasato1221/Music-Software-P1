namespace MusicSoftware.Synth.Engine;

/// <summary>
/// ステートバリアブルフィルター（TPT 方式。カットオフを素早く動かしても安定する）。
/// 1つのインスタンスは1ボイス・1チャンネル分。
/// </summary>
internal sealed class StateVariableFilter
{
    /// <summary>カットオフの最小値 (Hz)</summary>
    public const double MinCutoff = 20;

    private double _ic1, _ic2;
    private double _k = 2, _a1 = 1, _a2, _a3;

    /// <summary>種類</summary>
    public FilterMode Mode { get; set; } = FilterMode.LowPass;

    /// <summary>カットオフとレゾナンスを設定する。</summary>
    /// <param name="cutoff">カットオフ (Hz)。20Hz ～ サンプリング周波数の 45% に丸める</param>
    /// <param name="resonance">レゾナンス（0～1。Q 0.5～20 に対応）</param>
    /// <param name="sampleRate">サンプリング周波数 (Hz)</param>
    public void SetParameters(double cutoff, double resonance, int sampleRate)
    {
        double fc = Math.Clamp(cutoff, MinCutoff, sampleRate * 0.45);
        double g = Math.Tan(Math.PI * fc / sampleRate);
        double q = 0.5 + Math.Clamp(resonance, 0, 1) * 19.5;
        _k = 1 / q;
        _a1 = 1 / (1 + g * (g + _k));
        _a2 = g * _a1;
        _a3 = g * _a2;
    }

    /// <summary>1サンプル処理する。</summary>
    public float Process(float input)
    {
        double v3 = input - _ic2;
        double v1 = _a1 * _ic1 + _a2 * v3;
        double v2 = _ic2 + _a2 * _ic1 + _a3 * v3;
        _ic1 = 2 * v1 - _ic1;
        _ic2 = 2 * v2 - _ic2;
        return Mode switch
        {
            FilterMode.LowPass => (float)v2,
            FilterMode.BandPass => (float)v1,
            _ => (float)(input - _k * v1 - v2),
        };
    }

    /// <summary>内部状態を消す。</summary>
    public void Reset()
    {
        _ic1 = 0;
        _ic2 = 0;
    }
}
