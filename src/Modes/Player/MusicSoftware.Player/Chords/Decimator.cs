namespace MusicSoftware.Player.Chords;

/// <summary>
/// サンプリング周波数を整数分の1に下げる（低い音域だけを細かく見るため）。
/// 折り返し雑音を防ぐため、窓をかけた sinc の FIR で高い音を落としてから間引く。少しずつ渡しても続けて処理できる。
/// </summary>
public sealed class Decimator
{
    private readonly float[] _taps;
    private readonly float[] _history;   // 直前に渡された末尾（_taps.Length - 1 個）
    private long _position;              // これまでに受け取った数

    /// <summary>作成する。</summary>
    /// <param name="factor">間引く割合（1 なら何もしない）</param>
    public Decimator(int factor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(factor);
        Factor = factor;
        if (factor == 1)
        {
            _taps = [1f];
        }
        else
        {
            int length = 16 * factor + 1;
            double cutoff = 0.45 / factor;   // 間引いた後のナイキスト周波数の 9 割
            _taps = new float[length];
            int center = length / 2;
            double sum = 0;
            for (int i = 0; i < length; i++)
            {
                int n = i - center;
                double sinc = n == 0 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * n) / (Math.PI * n);
                double window = 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / (length - 1)) + 0.08 * Math.Cos(4 * Math.PI * i / (length - 1));
                _taps[i] = (float)(sinc * window);
                sum += _taps[i];
            }

            for (int i = 0; i < length; i++)
            {
                _taps[i] = (float)(_taps[i] / sum);
            }
        }

        _history = new float[_taps.Length - 1];
    }

    /// <summary>間引く割合</summary>
    public int Factor { get; }

    /// <summary>サンプリング周波数に合う間引く割合（下げた後が 11025Hz 以上になる最大の整数、最低 1）。</summary>
    public static int FactorFor(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        return Math.Max(1, sampleRate / 11025);
    }

    /// <summary>受け取ったサンプルを処理し、間引いた結果を output に足す。</summary>
    public void Process(ReadOnlySpan<float> input, List<float> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        int historyLength = _history.Length;
        var joined = new float[historyLength + input.Length];
        _history.CopyTo(joined, 0);
        input.CopyTo(joined.AsSpan(historyLength));

        for (int i = 0; i < input.Length; i++)
        {
            long absolute = _position + i;
            if (absolute % Factor != 0)
            {
                continue;
            }

            // joined[i + historyLength] が今のサンプル。そこから過去へ畳み込む
            float sum = 0;
            int end = i + historyLength;
            for (int k = 0; k < _taps.Length; k++)
            {
                sum += _taps[k] * joined[end - k];
            }

            output.Add(sum);
        }

        _position += input.Length;
        Array.Copy(joined, joined.Length - historyLength, _history, 0, historyLength);
    }
}
