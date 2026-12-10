namespace MusicSoftware.Player.Tests.Separation.Slicing;

/// <summary>テスト用の音を作る（44.1kHz・モノラル）。</summary>
internal static class SliceTone
{
    public const int SampleRate = 44100;

    /// <summary>倍音を少し含む音を、ゆっくり消えるように足す</summary>
    public static void Note(float[] buffer, double seconds, double hz, double length, float gain = 0.6f, double decay = 3)
    {
        int start = (int)(seconds * SampleRate);
        for (int i = 0; i < length * SampleRate && start + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            double attack = Math.Min(1, t / 0.003);
            double v = Math.Sin(2 * Math.PI * hz * t) + 0.3 * Math.Sin(4 * Math.PI * hz * t);
            buffer[start + i] += (float)(gain * attack * v * Math.Exp(-t * decay));
        }
    }

    /// <summary>雑音（高さのない音）</summary>
    public static void Noise(float[] buffer, double seconds, double length, float gain, int seed = 3)
    {
        var random = new Random(seed);
        int start = (int)(seconds * SampleRate);
        for (int i = 0; i < length * SampleRate && start + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            buffer[start + i] += (float)(gain * (random.NextDouble() * 2 - 1) * Math.Exp(-t * 8));
        }
    }

    /// <summary>無音の入れ物</summary>
    public static float[] Silence(double seconds) => new float[(int)(seconds * SampleRate)];
}
