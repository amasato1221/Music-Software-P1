namespace MusicSoftware.Player.Tests.Separation.Transcription;

/// <summary>テスト用にドラムの音を合成する（キック・スネア・ハイハット）。</summary>
internal static class DrumSynth
{
    public const int SampleRate = 44100;

    /// <summary>キック：120Hz→45Hz に下がるサイン波</summary>
    public static void Kick(float[] buffer, double seconds, float gain = 0.9f)
    {
        int start = (int)(seconds * SampleRate);
        double phase = 0;
        for (int i = 0; i < SampleRate * 0.35 && start + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            double f = 45 + 75 * Math.Exp(-t * 25);
            phase += 2 * Math.PI * f / SampleRate;
            buffer[start + i] += (float)(gain * Math.Sin(phase) * Math.Exp(-t * 9));
        }
    }

    /// <summary>スネア：200Hz の胴鳴り＋高めに寄せたノイズ</summary>
    public static void Snare(float[] buffer, double seconds, Random random, float gain = 0.6f)
    {
        int start = (int)(seconds * SampleRate);
        float previous = 0;
        for (int i = 0; i < SampleRate * 0.25 && start + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            float noise = (float)(random.NextDouble() * 2 - 1);
            float bright = noise - 0.7f * previous; // 低い方を少し削る
            previous = noise;
            double body = 0.5 * Math.Sin(2 * Math.PI * 200 * t) * Math.Exp(-t * 30);
            buffer[start + i] += (float)(gain * (body + 0.7 * bright * Math.Exp(-t * 18)));
        }
    }

    /// <summary>ハイハット：短い高音のノイズ（差分で低い方を削る）</summary>
    public static void HiHat(float[] buffer, double seconds, Random random, float gain = 0.3f)
    {
        int start = (int)(seconds * SampleRate);
        float p1 = 0;
        float p2 = 0;
        for (int i = 0; i < SampleRate * 0.06 && start + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            float noise = (float)(random.NextDouble() * 2 - 1);
            float high = noise - 2 * p1 + p2; // 2回差分で高い音だけ残す
            p2 = p1;
            p1 = noise;
            buffer[start + i] += (float)(gain * 0.25 * high * Math.Exp(-t * 70));
        }
    }

    /// <summary>
    /// 8ビートを作る（120 BPM、2小節）。キック＝1・3拍、スネア＝2・4拍、ハイハット＝8分。
    /// </summary>
    public static (float[] Audio, List<(double Seconds, int Note)> Expected) EightBeat(double tempo = 120, int bars = 2, int seed = 1)
    {
        var random = new Random(seed);
        double beat = 60 / tempo;
        var audio = new float[(int)((bars * 4 * beat + 1) * SampleRate)];
        var expected = new List<(double, int)>();
        for (int b = 0; b < bars * 4; b++)
        {
            double t = 0.25 + b * beat;
            if (b % 2 == 0)
            {
                Kick(audio, t);
                expected.Add((t, 36));
            }
            else
            {
                Snare(audio, t, random);
                expected.Add((t, 38));
            }

            HiHat(audio, t, random);
            HiHat(audio, t + beat / 2, random);
            expected.Add((t, 42));
            expected.Add((t + beat / 2, 42));
        }

        return (audio, expected);
    }
}

/// <summary>テスト用にタム・シンバル・開いたハイハットを合成する。</summary>
internal static class ExtraDrumSynth
{
    public const int SampleRate = DrumSynth.SampleRate;

    /// <summary>タム：指定の高さのサイン波がゆっくり消える</summary>
    public static void Tom(float[] buffer, double seconds, double hz, float gain = 0.7f)
    {
        int start = (int)(seconds * SampleRate);
        for (int i = 0; i < SampleRate * 0.5 && start + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            buffer[start + i] += (float)(gain * Math.Sin(2 * Math.PI * hz * t) * Math.Exp(-t * 8));
        }
    }

    /// <summary>高い音のノイズ。decay（1/秒）が小さいほど長く残る（閉じたハイハット 70、開いたハイハット 8、シンバル 1～1.5）</summary>
    public static void HighNoise(float[] buffer, double seconds, double decay, double length, float gain, int seed)
    {
        var random = new Random(seed);
        int start = (int)(seconds * SampleRate);
        float p1 = 0;
        float p2 = 0;
        for (int i = 0; i < SampleRate * length && start + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            float noise = (float)(random.NextDouble() * 2 - 1);
            float high = noise - 2 * p1 + p2;
            p2 = p1;
            p1 = noise;
            buffer[start + i] += (float)(gain * 0.25 * high * Math.Exp(-t * decay));
        }
    }
}
