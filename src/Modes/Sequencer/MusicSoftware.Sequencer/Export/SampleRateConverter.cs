namespace MusicSoftware.Sequencer.Export;

/// <summary>
/// サンプリング周波数を変える（書き出しで 48kHz → 44.1kHz にするため。Issue #179）。
/// 窓付き sinc（カイザー窓）の多相フィルターで、少しずつ渡しながら変換できる。
/// 遅れはない（出力の n 番目は入力の n×入力/出力 の位置の値）。出力のフレーム数は 切り上げ(入力×出力/入力周波数)。
/// 曲の頭の前と終わりの後は無音として扱う。
/// </summary>
public sealed class SampleRateConverter
{
    /// <summary>フィルターの片側の長さ（入力のサンプル数）</summary>
    public const int HalfTaps = 32;

    private const double KaiserBeta = 8.6;

    /// <summary>通す帯域の上限（出力の周波数の半分に対する割合）</summary>
    private const double PassRatio = 0.97;

    private readonly int _channels;
    private readonly long _up;
    private readonly long _down;
    private readonly float[][] _phases;
    private float[] _buffer;

    // _buffer[0] が入力の何フレーム目か（頭の前の無音の分だけ負から始まる）
    private long _bufferStart;
    private int _bufferFrames;
    private long _received;
    private long _produced;
    private bool _flushed;
    private float[] _out = Array.Empty<float>();

    /// <summary>作成する。</summary>
    /// <param name="inputRate">入力の周波数</param>
    /// <param name="outputRate">出力の周波数</param>
    /// <param name="channels">チャンネル数</param>
    public SampleRateConverter(int inputRate, int outputRate, int channels = 2)
    {
        if (inputRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(inputRate));
        }

        if (outputRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(outputRate));
        }

        if (channels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(channels));
        }

        InputRate = inputRate;
        OutputRate = outputRate;
        _channels = channels;
        long gcd = Gcd(inputRate, outputRate);
        _up = outputRate / gcd;
        _down = inputRate / gcd;
        _phases = IsPassThrough ? Array.Empty<float[]>() : BuildPhases((int)_up, Math.Min(1.0, (double)outputRate / inputRate));

        // 頭の前の無音（フィルターの片側分）を置いておく
        _buffer = new float[(HalfTaps + 4096) * channels];
        _bufferStart = -HalfTaps;
        _bufferFrames = HalfTaps;
    }

    /// <summary>入力の周波数</summary>
    public int InputRate { get; }

    /// <summary>出力の周波数</summary>
    public int OutputRate { get; }

    /// <summary>周波数が同じで、そのまま渡すか</summary>
    public bool IsPassThrough => InputRate == OutputRate;

    /// <summary>入力のフレーム数に対する出力のフレーム数（切り上げ）。</summary>
    public static long OutputFrames(long inputFrames, int inputRate, int outputRate)
    {
        if (inputFrames <= 0)
        {
            return 0;
        }

        return ((inputFrames * outputRate) + inputRate - 1) / inputRate;
    }

    /// <summary>入力を渡す。出せるようになった分を sink に渡す（sink に渡した領域は次の呼び出しで書き換わる）。</summary>
    public void Process(ReadOnlySpan<float> input, Action<Span<float>> sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        if (_flushed)
        {
            throw new InvalidOperationException("Flush の後には渡せません。");
        }

        if (input.Length % _channels != 0)
        {
            throw new ArgumentException("チャンネル数の倍数で渡してください。", nameof(input));
        }

        if (IsPassThrough)
        {
            if (input.Length > 0)
            {
                EnsureOut(input.Length);
                input.CopyTo(_out);
                sink(_out.AsSpan(0, input.Length));
            }

            return;
        }

        Append(input);
        _received += input.Length / _channels;

        // 右側に HalfTaps 分の入力がそろった出力まで出す（最後の係数は 中心＋HalfTaps の入力に掛ける）
        Emit(_received - HalfTaps - 1, sink);
    }

    /// <summary>終わりの後を無音として残りを出す。</summary>
    public void Flush(Action<Span<float>> sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        if (_flushed)
        {
            return;
        }

        _flushed = true;
        if (IsPassThrough)
        {
            return;
        }

        Append(new float[HalfTaps * _channels]);
        Emit(long.MaxValue, sink);
    }

    /// <summary>出力の n 番目に使う入力の中心（整数部）と位相。</summary>
    private (long Center, int Phase) Position(long n)
    {
        long numerator = n * _down;
        return (numerator / _up, (int)(numerator % _up));
    }

    /// <summary>入力の中心が maxCenter 以下の出力を、出すべき数まで出す。</summary>
    private void Emit(long maxCenter, Action<Span<float>> sink)
    {
        long total = OutputFrames(_received, InputRate, OutputRate);
        int count = 0;
        EnsureOut(1024 * _channels);
        while (_produced < total)
        {
            (long center, int phase) = Position(_produced);
            if (center > maxCenter)
            {
                break;
            }

            float[] taps = _phases[phase];
            int first = (int)(center - HalfTaps + 1 - _bufferStart);
            for (int ch = 0; ch < _channels; ch++)
            {
                double sum = 0;
                int index = (first * _channels) + ch;
                for (int k = 0; k < taps.Length; k++)
                {
                    sum += taps[k] * _buffer[index];
                    index += _channels;
                }

                _out[(count * _channels) + ch] = (float)sum;
            }

            count++;
            _produced++;
            if (count * _channels == _out.Length)
            {
                sink(_out.AsSpan(0, count * _channels));
                count = 0;
            }
        }

        if (count > 0)
        {
            sink(_out.AsSpan(0, count * _channels));
        }

        Discard();
    }

    /// <summary>もう使わない古い入力を捨てる。</summary>
    private void Discard()
    {
        (long center, _) = Position(_produced);
        long keepFrom = Math.Min(center - HalfTaps + 1, _bufferStart + _bufferFrames);
        int drop = (int)Math.Max(0, keepFrom - _bufferStart);
        if (drop == 0)
        {
            return;
        }

        Array.Copy(_buffer, drop * _channels, _buffer, 0, (_bufferFrames - drop) * _channels);
        _bufferFrames -= drop;
        _bufferStart += drop;
    }

    private void Append(ReadOnlySpan<float> input)
    {
        int needed = (_bufferFrames * _channels) + input.Length;
        if (_buffer.Length < needed)
        {
            Array.Resize(ref _buffer, Math.Max(needed, _buffer.Length * 2));
        }

        input.CopyTo(_buffer.AsSpan(_bufferFrames * _channels));
        _bufferFrames += input.Length / _channels;
    }

    private void EnsureOut(int length)
    {
        if (_out.Length < length)
        {
            _out = new float[length];
        }
    }

    /// <summary>
    /// 位相ごとのフィルター係数を作る。位相 p は入力の中心から p/up だけ後ろの位置。
    /// 係数の k 番目は入力の (中心 − HalfTaps + 1 + k) に掛ける。直流が変わらないよう、位相ごとに合計を 1 にそろえる。
    /// </summary>
    internal static float[][] BuildPhases(int up, double ratio)
    {
        double cutoff = 0.5 * ratio * PassRatio; // 入力のサンプルあたりの周波数
        double i0Beta = BesselI0(KaiserBeta);
        var phases = new float[up][];
        for (int p = 0; p < up; p++)
        {
            double frac = (double)p / up;
            var taps = new double[2 * HalfTaps];
            double sum = 0;
            for (int k = 0; k < taps.Length; k++)
            {
                double t = (k - HalfTaps + 1) - frac;
                double x = t / HalfTaps;
                double window = Math.Abs(x) >= 1 ? 0 : BesselI0(KaiserBeta * Math.Sqrt(1 - (x * x))) / i0Beta;
                double arg = 2 * cutoff * t;
                double sinc = Math.Abs(arg) < 1e-12 ? 1 : Math.Sin(Math.PI * arg) / (Math.PI * arg);
                taps[k] = 2 * cutoff * sinc * window;
                sum += taps[k];
            }

            phases[p] = taps.Select(v => (float)(v / sum)).ToArray();
        }

        return phases;
    }

    /// <summary>第1種変形ベッセル関数 I0（級数）。</summary>
    internal static double BesselI0(double x)
    {
        double sum = 1;
        double term = 1;
        double half = x / 2;
        for (int k = 1; k < 50; k++)
        {
            term *= half / k;
            double add = term * term;
            sum += add;
            if (add < sum * 1e-16)
            {
                break;
            }
        }

        return sum;
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }
}
