namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>
/// 読み込んだ音声（ステレオ・float の交互並び）。作成後は変更しない（音声スレッドから読むため）。
/// </summary>
public sealed class AudioClipData
{
    /// <summary>波形表示用のピーク1つあたりのフレーム数</summary>
    public const int PeakBlockFrames = 256;

    private readonly float[] _samples;
    private readonly float[] _peaks;

    /// <summary>作成する。</summary>
    /// <param name="stereo">ステレオの交互並び（長さは偶数）</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    public AudioClipData(float[] stereo, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(stereo);
        if (stereo.Length % 2 != 0)
        {
            throw new ArgumentException("ステレオのデータの長さが奇数です。", nameof(stereo));
        }

        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        _samples = stereo;
        SampleRate = sampleRate;
        _peaks = BuildPeaks(stereo);
    }

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; }

    /// <summary>フレーム数</summary>
    public int Frames => _samples.Length / 2;

    /// <summary>長さ（秒）</summary>
    public double DurationSeconds => (double)Frames / SampleRate;

    /// <summary>ステレオの交互並び</summary>
    public ReadOnlySpan<float> Samples => _samples;

    /// <summary>波形表示用のピーク（<see cref="PeakBlockFrames"/> フレームごとの左右の絶対値の最大、0～1）</summary>
    public ReadOnlySpan<float> Peaks => _peaks;

    /// <summary>
    /// 時間の範囲 [fromSeconds, toSeconds) のピーク（0～1）。範囲がデータの外なら 0。
    /// </summary>
    public float PeakBetween(double fromSeconds, double toSeconds)
    {
        if (_peaks.Length == 0 || toSeconds <= fromSeconds)
        {
            return 0;
        }

        double perPeak = (double)PeakBlockFrames / SampleRate;
        int first = (int)Math.Max(0, Math.Floor(fromSeconds / perPeak));
        int last = (int)Math.Min(_peaks.Length - 1, Math.Ceiling(toSeconds / perPeak) - 1);
        float max = 0;
        for (int i = first; i <= last; i++)
        {
            max = Math.Max(max, _peaks[i]);
        }

        return max;
    }

    /// <summary>
    /// クリップの音を output（ステレオの交互並び）に足す。
    /// </summary>
    /// <param name="output">足し込む先</param>
    /// <param name="startSeconds">output の先頭が、クリップの頭から何秒の位置か（負なら途中から始まる）</param>
    /// <param name="outputRate">output のサンプリング周波数</param>
    public void MixInto(Span<float> output, double startSeconds, int outputRate)
    {
        int frames = output.Length / 2;
        if (frames == 0 || Frames == 0 || outputRate <= 0)
        {
            return;
        }

        double step = (double)SampleRate / outputRate;
        double position = startSeconds * SampleRate;
        if (step == 1 && position == Math.Floor(position))
        {
            // 同じ周波数で位置が整数なら、そのまま足す（書き出しなどの普通の場合）
            long start = (long)position;
            for (int i = 0; i < frames; i++)
            {
                long src = start + i;
                if (src < 0)
                {
                    continue;
                }

                if (src >= Frames)
                {
                    break;
                }

                output[i * 2] += _samples[src * 2];
                output[(i * 2) + 1] += _samples[(src * 2) + 1];
            }

            return;
        }

        // 周波数が違う・位置が半端なら直線で補う
        for (int i = 0; i < frames; i++)
        {
            double p = position + (i * step);
            if (p < 0)
            {
                continue;
            }

            long a = (long)Math.Floor(p);
            if (a >= Frames)
            {
                break;
            }

            float t = (float)(p - a);
            long b = Math.Min(a + 1, Frames - 1);
            output[i * 2] += _samples[a * 2] + ((_samples[b * 2] - _samples[a * 2]) * t);
            output[(i * 2) + 1] += _samples[(a * 2) + 1] + ((_samples[(b * 2) + 1] - _samples[(a * 2) + 1]) * t);
        }
    }

    /// <summary>
    /// クリップの使う範囲の音を、音量とフェードを掛けて output（ステレオの交互並び）に足す。
    /// </summary>
    /// <param name="output">足し込む先</param>
    /// <param name="startSeconds">output の先頭が、使う範囲の頭から何秒の位置か（負なら途中から始まる）</param>
    /// <param name="outputRate">output のサンプリング周波数</param>
    /// <param name="envelope">使う範囲・フェード・音量</param>
    public void MixRegion(Span<float> output, double startSeconds, int outputRate, ClipEnvelope envelope)
    {
        int frames = output.Length / 2;
        if (frames == 0 || Frames == 0 || outputRate <= 0)
        {
            return;
        }

        double length = Math.Max(0, Math.Min(envelope.LengthSeconds, DurationSeconds - envelope.OffsetSeconds));
        for (int i = 0; i < frames; i++)
        {
            double t = startSeconds + ((double)i / outputRate);
            if (t < 0)
            {
                continue;
            }

            if (t >= length)
            {
                break;
            }

            float gain = envelope.GainAt(t, length);
            double p = (envelope.OffsetSeconds + t) * SampleRate;
            long a = Math.Min((long)Math.Floor(p), Frames - 1);
            float frac = (float)(p - a);
            long b = Math.Min(a + 1, Frames - 1);
            float left = _samples[a * 2] + ((_samples[b * 2] - _samples[a * 2]) * frac);
            float right = _samples[(a * 2) + 1] + ((_samples[(b * 2) + 1] - _samples[(a * 2) + 1]) * frac);
            output[i * 2] += left * gain;
            output[(i * 2) + 1] += right * gain;
        }
    }

    private static float[] BuildPeaks(float[] stereo)
    {
        int frames = stereo.Length / 2;
        var peaks = new float[(frames + PeakBlockFrames - 1) / PeakBlockFrames];
        for (int f = 0; f < frames; f++)
        {
            float v = Math.Max(Math.Abs(stereo[f * 2]), Math.Abs(stereo[(f * 2) + 1]));
            int index = f / PeakBlockFrames;
            if (v > peaks[index])
            {
                peaks[index] = Math.Min(1f, v);
            }
        }

        return peaks;
    }
}
