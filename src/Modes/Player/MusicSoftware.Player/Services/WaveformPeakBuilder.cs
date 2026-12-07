namespace MusicSoftware.Player.Services;

/// <summary>
/// サンプルを順に受け取り、曲全体を points 個の区間に分けて、区間ごとの最大振幅（0～1）を求める。
/// </summary>
public sealed class WaveformPeakBuilder
{
    private readonly long _totalFrames;
    private readonly float[] _peaks;
    private long _frame;

    /// <summary>作成する。</summary>
    /// <param name="totalFrames">曲全体のフレーム数（1以上）</param>
    /// <param name="points">区間の数（1以上）</param>
    public WaveformPeakBuilder(long totalFrames, int points)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(totalFrames, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(points, 1);
        _totalFrames = totalFrames;
        _peaks = new float[points];
    }

    /// <summary>サンプル（インターリーブ）を追加する。</summary>
    public void Add(ReadOnlySpan<float> samples, int channels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);
        for (int i = 0; i + channels <= samples.Length; i += channels)
        {
            float max = 0;
            for (int ch = 0; ch < channels; ch++)
            {
                max = Math.Max(max, Math.Abs(samples[i + ch]));
            }

            // 長さの情報が実際より短い場合でも最後の区間に入れる
            int index = (int)Math.Min(_frame * _peaks.Length / _totalFrames, _peaks.Length - 1);
            _peaks[index] = Math.Max(_peaks[index], Math.Min(max, 1f));
            _frame++;
        }
    }

    /// <summary>結果を返す。</summary>
    public float[] Build() => (float[])_peaks.Clone();
}
