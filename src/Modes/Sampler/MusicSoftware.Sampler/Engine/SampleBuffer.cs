namespace MusicSoftware.Sampler.Engine;

/// <summary>
/// サンプラーで鳴らす音のデータ。常に 48kHz・ステレオ・float（左右交互）で持つ。
/// 作成後は変更しないため、音声スレッドとUIスレッドで共有してよい。
/// </summary>
public sealed class SampleBuffer
{
    /// <summary>サンプリング周波数（共通ミキサーと同じ 48kHz）</summary>
    public const int SampleRate = 48000;

    /// <summary>チャンネル数（ステレオ）</summary>
    public const int Channels = 2;

    /// <summary>1つの音の長さの上限（秒）。長いファイルはここで切る。</summary>
    public const int MaxSeconds = 30;

    /// <summary>長さの上限（フレーム数）</summary>
    public const int MaxFrames = SampleRate * MaxSeconds;

    private readonly float[] _data;

    private SampleBuffer(float[] data, bool truncated)
    {
        _data = data;
        IsTruncated = truncated;
    }

    /// <summary>フレーム数（左右1組で1フレーム）</summary>
    public int FrameCount => _data.Length / Channels;

    /// <summary>長さ</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds((double)FrameCount / SampleRate);

    /// <summary>上限を超えたため後ろを切ったか</summary>
    public bool IsTruncated { get; }

    /// <summary>
    /// 任意の形式のサンプルから作る。チャンネル数とサンプリング周波数を変換し、上限を超えた分は切る。
    /// </summary>
    /// <param name="samples">サンプル（チャンネルは交互に並ぶ）</param>
    /// <param name="channels">チャンネル数（1 以上。3 以上なら最初の2つを使う）</param>
    /// <param name="sampleRate">サンプリング周波数（1 以上）</param>
    public static SampleBuffer FromInterleaved(ReadOnlySpan<float> samples, int channels, int sampleRate)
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
        int frames = converted.Length / Channels;
        if (frames > MaxFrames)
        {
            return new SampleBuffer(converted.AsSpan(0, MaxFrames * Channels).ToArray(), truncated: true);
        }

        return new SampleBuffer(converted, truncated: false);
    }

    /// <summary>無音のデータを作る（テスト・初期化用）。</summary>
    public static SampleBuffer Silence(int frames) => new(new float[Math.Clamp(frames, 0, MaxFrames) * Channels], false);

    /// <summary>指定したフレーム・チャンネルの値（範囲外は 0）</summary>
    public float Get(int frame, int channel) =>
        frame < 0 || frame >= FrameCount ? 0f : _data[frame * Channels + channel];

    /// <summary>左右交互のデータ（保存用）。</summary>
    public ReadOnlySpan<float> AsSpan() => _data;

    /// <summary>
    /// 波形表示用に、区間ごとの最大振幅（0～1）を求める。
    /// </summary>
    /// <param name="count">区間の数（1 以上）</param>
    public float[] BuildPeaks(int count)
    {
        if (count < 1 || FrameCount == 0)
        {
            return Array.Empty<float>();
        }

        var peaks = new float[count];
        for (int i = 0; i < count; i++)
        {
            int from = (int)((long)FrameCount * i / count);
            int to = Math.Max(from + 1, (int)((long)FrameCount * (i + 1) / count));
            float max = 0f;
            for (int f = from; f < to; f++)
            {
                max = Math.Max(max, Math.Max(Math.Abs(_data[f * 2]), Math.Abs(_data[f * 2 + 1])));
            }

            peaks[i] = Math.Min(1f, max);
        }

        return peaks;
    }

    /// <summary>線形補間で 48kHz に変換する。</summary>
    private static float[] Resample(float[] stereo, int sourceRate)
    {
        int sourceFrames = stereo.Length / Channels;
        long targetFrames = (long)sourceFrames * SampleRate / sourceRate;

        // 上限＋1フレーム分だけ作れば切り詰めの判定ができる
        int frames = (int)Math.Min(targetFrames, MaxFrames + 1L);
        var result = new float[frames * Channels];
        double step = (double)sourceRate / SampleRate;
        for (int f = 0; f < frames; f++)
        {
            double pos = f * step;
            int i = (int)pos;
            double frac = pos - i;
            int j = Math.Min(i + 1, sourceFrames - 1);
            for (int c = 0; c < Channels; c++)
            {
                float a = stereo[i * 2 + c];
                float b = stereo[j * 2 + c];
                result[f * 2 + c] = (float)(a + (b - a) * frac);
            }
        }

        return result;
    }
}
