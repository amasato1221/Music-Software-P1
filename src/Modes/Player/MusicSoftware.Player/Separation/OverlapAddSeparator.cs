namespace MusicSoftware.Player.Separation;

/// <summary>ステレオの音の読み出し口（左右を別々の配列で受け取る）。</summary>
public interface IStereoSource
{
    /// <summary>読み出す。戻り値は読んだフレーム数（0 なら終わり）。</summary>
    int Read(Span<float> left, Span<float> right);
}

/// <summary>分離したパートの書き込み口。</summary>
public interface IStemSink
{
    /// <summary>パート1つ分の、続きのフレームを書く。</summary>
    /// <param name="stem">パートの番号（モデルの出力の順）</param>
    /// <param name="left">左</param>
    /// <param name="right">右</param>
    void Write(int stem, ReadOnlySpan<float> left, ReadOnlySpan<float> right);
}

/// <summary>
/// 長い曲を、モデルの決まった長さの区間に分けて分離し、つなぎ目を重ねて足し合わせる（overlap-add）。
/// 区間は 1/4 ずつ重ね、重なりは三角の窓で入れ替える（Demucs と同じ方式）。
/// 曲全体をメモリに置かず、確定した部分から順に書き出す。
/// </summary>
public static class OverlapAddSeparator
{
    /// <summary>扱える区間の長さの最小（窓を作るため）</summary>
    public const int MinSegmentLength = 8;

    /// <summary>
    /// 三角の窓を作る。先頭と末尾の 1/4 を 0→1、1→0 に変え、間は 1。
    /// </summary>
    internal static float[] CreateWindow(int segmentLength)
    {
        int transition = segmentLength / 4;
        var window = new float[segmentLength];
        Array.Fill(window, 1f);
        for (int k = 0; k < transition; k++)
        {
            float fade = (float)k / (transition - 1);
            window[k] = fade;
            window[segmentLength - 1 - k] = fade;
        }

        return window;
    }

    /// <summary>
    /// 分離する。
    /// </summary>
    /// <param name="model">AI モデル</param>
    /// <param name="source">入力（モデルのサンプリング周波数のステレオ）</param>
    /// <param name="sink">出力先</param>
    /// <param name="progress">書き出し終えたフレーム数を受け取る（null 可）</param>
    /// <param name="cancellationToken">中止</param>
    /// <returns>書き出したフレーム数（＝入力の長さ）</returns>
    public static long Separate(IStemModel model, IStereoSource source, IStemSink sink, Action<long>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sink);

        int n = model.SegmentLength;
        if (n < MinSegmentLength)
        {
            throw new ArgumentException($"区間の長さが短すぎます（{n}）。", nameof(model));
        }

        int stems = model.StemCount;
        int overlap = n / 4;
        int stride = n - overlap;
        float[] window = CreateWindow(n);

        var mix = new float[2 * n];
        var output = new float[stems * 2 * n];
        var acc = new float[stems * 2 * n];   // パートごとに左 n、右 n
        var weight = new float[n];
        var outLeft = new float[n];
        var outRight = new float[n];

        int valid = Fill(source, mix, n, 0);
        long written = 0;
        while (valid > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 足りない部分は 0（Fill が前回の続きを入れ、残りは 0 のまま）
            model.Run(mix, output);
            for (int s = 0; s < stems; s++)
            {
                int baseIndex = s * 2 * n;
                for (int j = 0; j < valid; j++)
                {
                    acc[baseIndex + j] += output[baseIndex + j] * window[j];
                    acc[baseIndex + n + j] += output[baseIndex + n + j] * window[j];
                }
            }

            for (int j = 0; j < valid; j++)
            {
                weight[j] += window[j];
            }

            // 区間が満杯なら次の区間が必ずある（重なりの部分が残っている）。満杯でなければ、重なりより先まであるときだけ次がある。
            bool hasNext = valid == n || valid > stride;
            int emit = hasNext ? stride : valid;
            for (int s = 0; s < stems; s++)
            {
                int baseIndex = s * 2 * n;
                for (int j = 0; j < emit; j++)
                {
                    float w = weight[j];
                    outLeft[j] = w > 1e-8f ? acc[baseIndex + j] / w : 0f;
                    outRight[j] = w > 1e-8f ? acc[baseIndex + n + j] / w : 0f;
                }

                sink.Write(s, outLeft.AsSpan(0, emit), outRight.AsSpan(0, emit));
            }

            written += emit;
            progress?.Invoke(written);
            if (!hasNext)
            {
                break;
            }

            // 重なりの部分を先頭へ寄せ、続きを読む（満杯でなかった区間では、残っているのは valid - stride フレームだけ）
            ShiftLeft(acc, stems * 2, n, stride);
            ShiftLeft(weight, 1, n, stride);
            ShiftLeft(mix, 2, n, stride);
            int carried = valid - stride;
            valid = carried + Fill(source, mix, n, carried);
        }

        return written;
    }

    /// <summary>長さ n の列を count 本、それぞれ shift だけ左へずらし、空いたところを 0 にする。</summary>
    private static void ShiftLeft(float[] data, int count, int n, int shift)
    {
        for (int c = 0; c < count; c++)
        {
            Span<float> row = data.AsSpan(c * n, n);
            row[shift..].CopyTo(row);
            row[(n - shift)..].Clear();
        }
    }

    /// <summary>mix の offset 以降を、読めるだけ埋める（読み出しが途中で少なく返しても続けて読む）。戻り値は読んだフレーム数。</summary>
    private static int Fill(IStereoSource source, float[] mix, int n, int offset)
    {
        int total = 0;
        while (offset + total < n)
        {
            int read = source.Read(mix.AsSpan(offset + total, n - offset - total), mix.AsSpan(n + offset + total, n - offset - total));
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
