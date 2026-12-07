namespace MusicSoftware.Synth.Engine;

/// <summary>LFO（音を揺らすための低い周波数の発振器）。値は -1～1。</summary>
internal sealed class Lfo
{
    private double _phase;
    private float _held;
    private uint _random = 0x9E3779B9u;

    /// <summary>波形</summary>
    public LfoWaveform Waveform { get; set; } = LfoWaveform.Sine;

    /// <summary>位相を 0 に戻す。</summary>
    public void Reset()
    {
        _phase = 0;
        _held = 0;
    }

    /// <summary>1サンプル分の値を求め、位相を進める。</summary>
    /// <param name="rateHz">速さ (Hz)</param>
    /// <param name="sampleRate">サンプリング周波数 (Hz)</param>
    public float Next(double rateHz, int sampleRate)
    {
        double t = _phase;
        float value = Waveform switch
        {
            LfoWaveform.Sine => (float)Math.Sin(2 * Math.PI * t),
            LfoWaveform.Triangle => (float)(1.0 - 4.0 * Math.Abs(t - 0.5)),
            LfoWaveform.Square => t < 0.5 ? 1f : -1f,
            LfoWaveform.Saw => (float)(2 * t - 1),
            _ => _held,
        };

        _phase += Math.Max(rateHz, 0) / sampleRate;
        if (_phase >= 1)
        {
            _phase -= Math.Floor(_phase);

            // ランダムは1周期ごとに新しい値にする
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            _held = (float)(_random / (double)uint.MaxValue * 2 - 1);
        }

        return value;
    }
}
