namespace MusicSoftware.Audio.Dsp;

/// <summary>フィルターの種類</summary>
public enum BiQuadType
{
    /// <summary>ローパス（高い音を削る）</summary>
    LowPass,

    /// <summary>ハイパス（低い音を削る）</summary>
    HighPass,

    /// <summary>バンドパス（中心周波数付近だけ通す）</summary>
    BandPass,

    /// <summary>ピーキング（中心周波数付近を増減。イコライザー用）</summary>
    Peaking,

    /// <summary>ローシェルフ（低域全体を増減）</summary>
    LowShelf,

    /// <summary>ハイシェルフ（高域全体を増減）</summary>
    HighShelf,
}

/// <summary>
/// 2次 IIR フィルター。係数は RBJ「Audio EQ Cookbook」の式に基づく。
/// 1つのインスタンスは1チャンネル分（内部に過去のサンプルを持つ）。
/// </summary>
public sealed class BiQuadFilter
{
    private double _b0, _b1, _b2, _a1, _a2;
    private double _x1, _x2, _y1, _y2;

    /// <summary>フィルターを作成する。</summary>
    /// <param name="type">種類</param>
    /// <param name="sampleRate">サンプリング周波数 (Hz)</param>
    /// <param name="frequency">中心（または遮断）周波数 (Hz)</param>
    /// <param name="q">Q値（0.707 で平坦な肩）</param>
    /// <param name="gainDb">増減量 (dB)。ピーキング・シェルフのみ使う</param>
    public BiQuadFilter(BiQuadType type, int sampleRate, double frequency, double q, double gainDb = 0)
    {
        Configure(type, sampleRate, frequency, q, gainDb);
    }

    /// <summary>種類</summary>
    public BiQuadType Type { get; private set; }

    /// <summary>
    /// 係数を設定し直す。内部状態は保持する（パラメーター変更時の音切れ防止）。
    /// 周波数はナイキスト周波数の 99% までに丸める。
    /// </summary>
    public void Configure(BiQuadType type, int sampleRate, double frequency, double q, double gainDb = 0)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        if (frequency <= 0 || q <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frequency), "周波数とQ値は正の値にしてください。");
        }

        Type = type;
        double f = Math.Min(frequency, sampleRate / 2.0 * 0.99);
        double w0 = 2 * Math.PI * f / sampleRate;
        double cos = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2 * q);
        double a = Math.Pow(10, gainDb / 40.0);
        double b0, b1, b2, a0, a1, a2;

        switch (type)
        {
            case BiQuadType.LowPass:
                b0 = (1 - cos) / 2; b1 = 1 - cos; b2 = (1 - cos) / 2;
                a0 = 1 + alpha; a1 = -2 * cos; a2 = 1 - alpha;
                break;
            case BiQuadType.HighPass:
                b0 = (1 + cos) / 2; b1 = -(1 + cos); b2 = (1 + cos) / 2;
                a0 = 1 + alpha; a1 = -2 * cos; a2 = 1 - alpha;
                break;
            case BiQuadType.BandPass:
                b0 = alpha; b1 = 0; b2 = -alpha;
                a0 = 1 + alpha; a1 = -2 * cos; a2 = 1 - alpha;
                break;
            case BiQuadType.Peaking:
                b0 = 1 + alpha * a; b1 = -2 * cos; b2 = 1 - alpha * a;
                a0 = 1 + alpha / a; a1 = -2 * cos; a2 = 1 - alpha / a;
                break;
            case BiQuadType.LowShelf:
            {
                double s = 2 * Math.Sqrt(a) * alpha;
                b0 = a * ((a + 1) - (a - 1) * cos + s);
                b1 = 2 * a * ((a - 1) - (a + 1) * cos);
                b2 = a * ((a + 1) - (a - 1) * cos - s);
                a0 = (a + 1) + (a - 1) * cos + s;
                a1 = -2 * ((a - 1) + (a + 1) * cos);
                a2 = (a + 1) + (a - 1) * cos - s;
                break;
            }

            case BiQuadType.HighShelf:
            {
                double s = 2 * Math.Sqrt(a) * alpha;
                b0 = a * ((a + 1) + (a - 1) * cos + s);
                b1 = -2 * a * ((a - 1) + (a + 1) * cos);
                b2 = a * ((a + 1) + (a - 1) * cos - s);
                a0 = (a + 1) - (a - 1) * cos + s;
                a1 = 2 * ((a - 1) - (a + 1) * cos);
                a2 = (a + 1) - (a - 1) * cos - s;
                break;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(type));
        }

        _b0 = b0 / a0;
        _b1 = b1 / a0;
        _b2 = b2 / a0;
        _a1 = a1 / a0;
        _a2 = a2 / a0;
    }

    /// <summary>1サンプルを処理する。</summary>
    public float Transform(float input)
    {
        double output = _b0 * input + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
        _x2 = _x1;
        _x1 = input;
        _y2 = _y1;
        _y1 = output;
        return (float)output;
    }

    /// <summary>内部状態（過去のサンプル）を消去する。</summary>
    public void Reset()
    {
        _x1 = _x2 = _y1 = _y2 = 0;
    }
}
