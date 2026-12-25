namespace MusicSoftware.Synth.Engine;

/// <summary>
/// オシレーター（1ボイス・1基分）。位相は 0～1 で持つ。
/// 矩形波・ノコギリ波は PolyBLEP で折り返しノイズ（エイリアス）を減らす。
/// </summary>
internal sealed class Oscillator
{
    private double _phase;
    private uint _noise;

    /// <summary>作成する。</summary>
    /// <param name="seed">ノイズの種（0 は使えないため 1 に置き換える）</param>
    public Oscillator(uint seed = 0x12345678u)
    {
        _noise = seed == 0 ? 1u : seed;
    }

    /// <summary>波形</summary>
    public OscWaveform Waveform { get; set; } = OscWaveform.Saw;

    /// <summary>現在の位相（0～1）</summary>
    public double Phase => _phase;

    /// <summary>位相を戻す。</summary>
    /// <param name="phase">始めの位相（0～1。範囲外は 0～1 に収める）</param>
    public void Reset(double phase = 0) => _phase = phase - Math.Floor(phase);

    /// <summary>1サンプル分の値（-1～1）を求め、位相を進める。</summary>
    /// <param name="frequency">周波数 (Hz)。0 以下なら位相は進めない</param>
    /// <param name="sampleRate">サンプリング周波数 (Hz)</param>
    public float Next(double frequency, int sampleRate)
    {
        // 1サンプルで進む位相。ナイキスト周波数（0.5）未満に抑える
        double dt = frequency > 0 ? Math.Min(frequency / sampleRate, 0.499) : 0;
        double t = _phase;
        float value = Waveform switch
        {
            OscWaveform.Sine => (float)Math.Sin(2 * Math.PI * t),
            OscWaveform.Square => (float)((t < 0.5 ? 1.0 : -1.0) + PolyBlep(t, dt) - PolyBlep(Wrap(t + 0.5), dt)),
            OscWaveform.Saw => (float)(2 * t - 1 - PolyBlep(t, dt)),
            OscWaveform.Triangle => (float)(1.0 - 4.0 * Math.Abs(t - 0.5)),
            _ => NextNoise(),
        };

        _phase = Wrap(_phase + dt);
        return value;
    }

    /// <summary>
    /// PolyBLEP（波形の段差をなめらかにする補正値）。
    /// </summary>
    /// <param name="t">位相（0～1）</param>
    /// <param name="dt">1サンプルで進む位相</param>
    internal static double PolyBlep(double t, double dt)
    {
        if (dt <= 0)
        {
            return 0;
        }

        if (t < dt)
        {
            double x = t / dt;
            return x + x - x * x - 1;
        }

        if (t > 1 - dt)
        {
            double x = (t - 1) / dt;
            return x * x + x + x + 1;
        }

        return 0;
    }

    /// <summary>位相を 0～1 に収める。</summary>
    internal static double Wrap(double phase) => phase >= 1 ? phase - 1 : phase;

    /// <summary>xorshift32 による疑似乱数のノイズ（-1～1）。</summary>
    private float NextNoise()
    {
        _noise ^= _noise << 13;
        _noise ^= _noise >> 17;
        _noise ^= _noise << 5;
        return (float)(_noise / (double)uint.MaxValue * 2 - 1);
    }
}
