namespace MusicSoftware.Sequencer.Export;

/// <summary>
/// 先読みつきのブリックウォール・リミッター。出力のピークが上限を超えないように音量を下げる。
/// 先読みの分（<see cref="Latency"/> フレーム）だけ音が遅れるので、最後に <see cref="Flush"/> で残りを出す。
/// </summary>
/// <remarks>
/// 各フレームに必要な倍率 h を求め、直前 L フレームの最小値 m を取り、リリースで戻す r を作り、
/// さらに L フレームの移動平均 a を取る。ピークのフレーム k が出るとき（時刻 k+L-1）の a は、
/// 平均する r がすべて h[k] 以下なので、出力は必ず上限以下になる。
/// </remarks>
public sealed class Limiter
{
    private readonly float _ceiling;
    private readonly int _length;
    private readonly double _releaseStep;
    private readonly float[] _delay;
    private readonly double[] _released;
    private readonly LinkedList<(long Index, double Value)> _minQueue = new();
    private long _index;
    private double _lastReleased = 1;
    private double _sum;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="ceilingDb">上限（dBFS）</param>
    /// <param name="lookaheadMs">先読み（ミリ秒）</param>
    /// <param name="releaseMs">リリース（倍率が 0 から 1 に戻るまでのミリ秒）</param>
    public Limiter(int sampleRate, double ceilingDb, double lookaheadMs = 5, double releaseMs = 80)
    {
        _ceiling = (float)Math.Pow(10, ceilingDb / 20);
        _length = Math.Max(1, (int)(sampleRate * lookaheadMs / 1000));
        _releaseStep = 1.0 / Math.Max(1, sampleRate * releaseMs / 1000);
        _delay = new float[_length * 2];
        _released = new double[_length];
        Array.Fill(_released, 1.0);
        _sum = _length;
    }

    /// <summary>遅れるフレーム数</summary>
    public int Latency => _length - 1;

    /// <summary>上限（振幅）</summary>
    public float Ceiling => _ceiling;

    /// <summary>最大の音量の下げ幅（dB、正の値）</summary>
    public double MaxReductionDb { get; private set; }

    /// <summary>
    /// ステレオ交互の float をその場で処理する。出力は <see cref="Latency"/> フレーム遅れる
    /// （最初の Latency フレームは無音）。
    /// </summary>
    public void Process(Span<float> samples)
    {
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            (samples[i], samples[i + 1]) = Step(samples[i], samples[i + 1]);
        }
    }

    /// <summary>遅れて残っている分を出す（Latency フレーム、ステレオ交互）。</summary>
    public float[] Flush()
    {
        var tail = new float[Latency * 2];
        Process(tail);
        return tail;
    }

    private (float L, float R) Step(float l, float r)
    {
        int slot = (int)(_index % _length);

        // 遅延線：書いてから L-1 フレーム前の音を取り出す（L=1 なら今の音）
        _delay[slot * 2] = l;
        _delay[(slot * 2) + 1] = r;
        int readSlot = (int)((_index + 1) % _length);
        float outL = _delay[readSlot * 2];
        float outR = _delay[(readSlot * 2) + 1];

        // このフレームに必要な倍率
        double peak = Math.Max(Math.Abs(l), Math.Abs(r));
        double h = peak > _ceiling ? _ceiling / peak : 1;

        // 直前 L フレームの最小値（単調キュー）
        while (_minQueue.Count > 0 && _minQueue.Last!.Value.Value >= h)
        {
            _minQueue.RemoveLast();
        }

        _minQueue.AddLast((_index, h));
        while (_minQueue.First!.Value.Index <= _index - _length)
        {
            _minQueue.RemoveFirst();
        }

        double m = _minQueue.First.Value.Value;

        // リリース（ゆっくり 1 に戻す。下げるのはすぐ）
        double released = Math.Min(m, _lastReleased + _releaseStep);
        _lastReleased = released;

        // L フレームの移動平均
        _sum += released - _released[slot];
        _released[slot] = released;
        double gain = Math.Min(1, _sum / _length);
        if (gain < 1)
        {
            MaxReductionDb = Math.Max(MaxReductionDb, -20 * Math.Log10(gain));
        }

        _index++;

        // 計算の丸めで上限をわずかに超えないように最後に抑える
        return (Math.Clamp(outL * (float)gain, -_ceiling, _ceiling), Math.Clamp(outR * (float)gain, -_ceiling, _ceiling));
    }
}
