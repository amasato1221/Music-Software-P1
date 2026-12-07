namespace MusicSoftware.Audio.Dsp;

/// <summary>高速フーリエ変換（基数2、その場計算）。</summary>
public static class Fft
{
    /// <summary>2のべき乗かどうかを判定する。</summary>
    public static bool IsPowerOfTwo(int n) => n > 0 && (n & (n - 1)) == 0;

    /// <summary>
    /// 実部・虚部の配列をその場で周波数領域に変換する。
    /// </summary>
    public static void Transform(float[] real, float[] imaginary)
    {
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imaginary);
        int n = real.Length;
        if (imaginary.Length != n || !IsPowerOfTwo(n))
        {
            throw new ArgumentException("配列の長さは等しく、2のべき乗である必要があります。");
        }

        // ビット反転による並べ替え
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (real[i], real[j]) = (real[j], real[i]);
                (imaginary[i], imaginary[j]) = (imaginary[j], imaginary[i]);
            }
        }

        // バタフライ演算
        for (int length = 2; length <= n; length <<= 1)
        {
            double angle = -2 * Math.PI / length;
            double wr = Math.Cos(angle);
            double wi = Math.Sin(angle);
            for (int start = 0; start < n; start += length)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < length / 2; k++)
                {
                    int a = start + k;
                    int b = a + length / 2;
                    double tr = real[b] * cr - imaginary[b] * ci;
                    double ti = real[b] * ci + imaginary[b] * cr;
                    real[b] = (float)(real[a] - tr);
                    imaginary[b] = (float)(imaginary[a] - ti);
                    real[a] = (float)(real[a] + tr);
                    imaginary[a] = (float)(imaginary[a] + ti);
                    double next = cr * wr - ci * wi;
                    ci = cr * wi + ci * wr;
                    cr = next;
                }
            }
        }
    }
}
