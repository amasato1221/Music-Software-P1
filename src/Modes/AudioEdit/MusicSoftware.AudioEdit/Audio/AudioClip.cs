namespace MusicSoftware.AudioEdit.Audio;

/// <summary>
/// 編集する音のデータ。常に 48kHz・ステレオ・float（左右交互）で持つ。
/// 作成後は変更しないため、音声スレッド・計算用のスレッド・UIスレッドで共有してよい。
/// </summary>
public sealed class AudioClip
{
    /// <summary>サンプリング周波数（共通ミキサーと同じ 48kHz）</summary>
    public const int SampleRate = 48000;

    /// <summary>チャンネル数（ステレオ）</summary>
    public const int Channels = 2;

    /// <summary>長さの上限（秒）。メモリを使い過ぎないよう 10 分までにする。</summary>
    public const int MaxSeconds = 600;

    /// <summary>長さの上限（フレーム数）</summary>
    public const int MaxFrames = SampleRate * MaxSeconds;

    private readonly float[] _data;

    private AudioClip(float[] data, bool truncated)
    {
        _data = data;
        IsTruncated = truncated;
    }

    /// <summary>フレーム数（左右1組で1フレーム）</summary>
    public int FrameCount => _data.Length / Channels;

    /// <summary>長さ（秒）</summary>
    public double DurationSeconds => (double)FrameCount / SampleRate;

    /// <summary>上限を超えたため後ろを切ったか</summary>
    public bool IsTruncated { get; }

    /// <summary>
    /// 任意の形式のサンプルから作る。チャンネル数とサンプリング周波数を変換し、上限を超えた分は切る。
    /// </summary>
    /// <param name="samples">サンプル（チャンネルは交互に並ぶ）</param>
    /// <param name="channels">チャンネル数（1 以上。3 以上なら最初の2つを使う）</param>
    /// <param name="sampleRate">サンプリング周波数（1 以上）</param>
    public static AudioClip FromInterleaved(ReadOnlySpan<float> samples, int channels, int sampleRate)
    {
        if (channels < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(channels), "チャンネル数は 1 以上にしてください。");
        }

        if (sampleRate < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "サンプリング周波数は 1 以上にしてください。");
        }

        int sourceFrames = samples.Length / channels;

        // まずステレオに揃える（モノラルは左右に同じ値、3ch 以上は最初の2つ）
        var stereo = new float[sourceFrames * Channels];
        for (int f = 0; f < sourceFrames; f++)
        {
            int s = f * channels;
            stereo[f * 2] = samples[s];
            stereo[f * 2 + 1] = channels == 1 ? samples[s] : samples[s + 1];
        }

        float[] converted = sampleRate == SampleRate ? stereo : Resample(stereo, sampleRate);
        return FromStereo(converted);
    }

    /// <summary>48kHz・ステレオ（左右交互）のデータからそのまま作る。上限を超えた分は切る。</summary>
    public static AudioClip FromStereo(float[] stereo)
    {
        ArgumentNullException.ThrowIfNull(stereo);
        int frames = stereo.Length / Channels;
        if (frames > MaxFrames)
        {
            return new AudioClip(stereo.AsSpan(0, MaxFrames * Channels).ToArray(), truncated: true);
        }

        if (stereo.Length % Channels != 0)
        {
            // 端数（左だけのサンプル）は捨てる
            return new AudioClip(stereo.AsSpan(0, frames * Channels).ToArray(), truncated: false);
        }

        return new AudioClip(stereo, truncated: false);
    }

    /// <summary>無音のデータを作る（初期化・テスト用）。</summary>
    public static AudioClip Silence(int frames) => new(new float[Math.Clamp(frames, 0, MaxFrames) * Channels], false);

    /// <summary>左右交互のデータ（読み取り専用）</summary>
    public ReadOnlySpan<float> AsSpan() => _data;

    /// <summary>指定したフレーム・チャンネルの値（範囲外は 0）</summary>
    public float Get(int frame, int channel)
    {
        if (frame < 0 || frame >= FrameCount)
        {
            return 0f;
        }

        return _data[frame * Channels + Math.Clamp(channel, 0, Channels - 1)];
    }

    /// <summary>左右を平均したモノラルのデータ（解析用）。</summary>
    public float[] ToMono()
    {
        var mono = new float[FrameCount];
        for (int f = 0; f < mono.Length; f++)
        {
            mono[f] = (_data[f * 2] + _data[f * 2 + 1]) * 0.5f;
        }

        return mono;
    }

    /// <summary>
    /// 波形表示用に、全体を <paramref name="count"/> 個の区間に分けて各区間の最大振幅（0～1）を返す。
    /// </summary>
    public float[] ComputePeaks(int count) => ComputePeaks(0, FrameCount, count);

    /// <summary>
    /// 波形表示用に、指定範囲を <paramref name="count"/> 個の区間に分けて各区間の最大振幅（0～1）を返す。
    /// 範囲は自動で全体の中に収める。
    /// </summary>
    /// <param name="startFrame">開始フレーム</param>
    /// <param name="endFrame">終了フレーム（含まない）</param>
    /// <param name="count">区間の数（0 以下なら空）</param>
    public float[] ComputePeaks(int startFrame, int endFrame, int count)
    {
        int start = Math.Clamp(startFrame, 0, FrameCount);
        int end = Math.Clamp(endFrame, start, FrameCount);
        if (count <= 0 || end == start)
        {
            return Array.Empty<float>();
        }

        var peaks = new float[count];
        double perPeak = (double)(end - start) / count;
        for (int i = 0; i < count; i++)
        {
            int from = start + (int)(i * perPeak);
            // to は end を超えない（from は end より前、(i+1)×幅は end−start 以下）
            int to = Math.Max(from + 1, start + (int)((i + 1) * perPeak));
            float max = 0f;
            for (int f = from; f < to; f++)
            {
                max = Math.Max(max, Math.Max(Math.Abs(_data[f * 2]), Math.Abs(_data[f * 2 + 1])));
            }

            peaks[i] = Math.Min(1f, max);
        }

        return peaks;
    }

    /// <summary>線形補間で 48kHz に変換する（ステレオ）。</summary>
    private static float[] Resample(float[] stereo, int sourceRate)
    {
        int sourceFrames = stereo.Length / Channels;
        long targetFrames = (long)Math.Round((double)sourceFrames * SampleRate / sourceRate);

        // 上限＋1 フレームまで作れば、切ったかどうか分かる
        targetFrames = Math.Min(targetFrames, (long)MaxFrames + 1);
        var result = new float[targetFrames * Channels];
        double step = (double)sourceRate / SampleRate;
        for (long f = 0; f < targetFrames; f++)
        {
            double pos = f * step;
            int i = (int)pos;
            double frac = pos - i;
            int next = Math.Min(i + 1, sourceFrames - 1);
            for (int c = 0; c < Channels; c++)
            {
                float a = stereo[i * Channels + c];
                float b = stereo[next * Channels + c];
                result[f * Channels + c] = (float)(a + (b - a) * frac);
            }
        }

        return result;
    }
}
