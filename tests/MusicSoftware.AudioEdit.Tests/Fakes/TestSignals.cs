using MusicSoftware.AudioEdit.Audio;

namespace MusicSoftware.AudioEdit.Tests.Fakes;

/// <summary>解析・伸縮のテスト用の音を作る（48kHz）。</summary>
internal static class TestSignals
{
    /// <summary>指定した時刻（秒）に短い打音（減衰する 1kHz＋雑音）を置いたモノラルの音。</summary>
    public static float[] Clicks(double totalSeconds, IEnumerable<double> times, int seed = 1)
    {
        var data = new float[(int)(totalSeconds * AudioClip.SampleRate)];
        var random = new Random(seed);
        foreach (double t in times)
        {
            int start = (int)Math.Round(t * AudioClip.SampleRate);
            for (int i = 0; i < 2400 && start + i < data.Length; i++)
            {
                double env = Math.Exp(-i / 300.0);
                data[start + i] += (float)(env * (0.6 * Math.Sin(2 * Math.PI * 1000 * i / AudioClip.SampleRate) + 0.3 * (random.NextDouble() * 2 - 1)));
            }
        }

        return data;
    }

    /// <summary>一定のテンポの打音の時刻（秒）。</summary>
    public static IEnumerable<double> Beats(double bpm, double first, double totalSeconds)
    {
        for (double t = first; t < totalSeconds - 0.1; t += 60 / bpm)
        {
            yield return t;
        }
    }

    /// <summary>モノラルの音を AudioClip にする。</summary>
    public static AudioClip ToClip(float[] mono) => AudioClip.FromInterleaved(mono, 1, AudioClip.SampleRate);

    /// <summary>サイン波。</summary>
    public static float[] Sine(double frequency, double seconds, double amplitude = 0.5)
    {
        var data = new float[(int)(seconds * AudioClip.SampleRate)];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / AudioClip.SampleRate));
        }

        return data;
    }

    /// <summary>上向きに 0 をまたぐ回数（周波数の確認用）。</summary>
    public static int ZeroCrossings(ReadOnlySpan<float> data, int from, int to)
    {
        int count = 0;
        for (int i = Math.Max(1, from); i < to; i++)
        {
            if (data[i - 1] < 0 && data[i] >= 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>ステレオの左だけ取り出す。</summary>
    public static float[] Left(AudioClip clip)
    {
        var left = new float[clip.FrameCount];
        for (int i = 0; i < left.Length; i++)
        {
            left[i] = clip.Get(i, 0);
        }

        return left;
    }
}
