using MusicSoftware.Audio.Music;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests.ChordEvaluation;

/// <summary>正解のコード区間。</summary>
/// <param name="Start">始まり（秒）</param>
/// <param name="End">終わり（秒）</param>
/// <param name="Chord">コード（null はコードなし）</param>
public sealed record TruthSegment(double Start, double End, ChordSymbol? Chord);

/// <summary>
/// コード判定の精度を測るための合成曲（著作権の問題がない自作音源）。乱数の種から毎回同じ曲を作る。
/// 鍵盤（倍音つき・転回形あり）、ベース（ときどき根音以外）、メロディ（コード外の音を含む）、ドラム（キック・スネア・ハイハット）を混ぜ、
/// 曲全体の基準ピッチを ±40 セントずらす。先頭 0.5 秒は無音。
/// </summary>
public sealed class SyntheticSong
{
    /// <summary>サンプリング周波数</summary>
    public const int SampleRate = 44100;

    private static readonly int[] MajorScale = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] MinorScale = [0, 2, 3, 5, 7, 8, 10];

    // (度数の半音, 種類) の候補。メジャーキーとマイナーキー
    private static readonly (int Degree, ChordType Type)[] MajorPool =
    [
        (0, ChordTypes.Major), (2, ChordTypes.Minor), (4, ChordTypes.Minor), (5, ChordTypes.Major), (7, ChordTypes.Major),
        (9, ChordTypes.Minor), (7, ChordTypes.Seventh), (2, ChordTypes.MinorSeventh), (5, ChordTypes.MajorSeventh),
        (0, ChordTypes.MajorSeventh), (9, ChordTypes.MinorSeventh), (7, ChordTypes.Sus4), (11, ChordTypes.Diminished),
        (4, ChordTypes.Seventh),
    ];

    private static readonly (int Degree, ChordType Type)[] MinorPool =
    [
        (0, ChordTypes.Minor), (5, ChordTypes.Minor), (7, ChordTypes.Minor), (8, ChordTypes.Major), (3, ChordTypes.Major),
        (10, ChordTypes.Major), (7, ChordTypes.Major), (7, ChordTypes.Seventh), (0, ChordTypes.MinorSeventh),
        (8, ChordTypes.MajorSeventh), (5, ChordTypes.MinorSeventh), (3, ChordTypes.Augmented),
    ];

    private SyntheticSong(float[] samples, IReadOnlyList<TruthSegment> truth, string description)
    {
        Samples = samples;
        Truth = truth;
        Description = description;
    }

    /// <summary>モノラルのサンプル</summary>
    public float[] Samples { get; }

    /// <summary>正解</summary>
    public IReadOnlyList<TruthSegment> Truth { get; }

    /// <summary>曲の説明（キー・テンポ・ずれ）</summary>
    public string Description { get; }

    /// <summary>曲の長さ（秒）</summary>
    public double Seconds => (double)Samples.Length / SampleRate;

    /// <summary>NAudio の音として読む（ステレオ）。</summary>
    public ISampleProvider ToSampleProvider() => new MonoArraySource(Samples, SampleRate);

    /// <summary>その時刻の正解（範囲外は null）。</summary>
    public ChordSymbol? TruthAt(double seconds)
    {
        foreach (TruthSegment s in Truth)
        {
            if (seconds >= s.Start && seconds < s.End)
            {
                return s.Chord;
            }
        }

        return null;
    }

    /// <summary>乱数の種から曲を作る。</summary>
    /// <param name="seed">乱数の種</param>
    /// <param name="chords">コードの数</param>
    public static SyntheticSong Generate(int seed, int chords = 12)
    {
        var random = new Random(seed);
        bool minor = random.NextDouble() < 0.35;
        int key = random.Next(12);
        double bpm = 80 + random.Next(61);
        double beat = 60 / bpm;
        double cents = random.NextDouble() * 80 - 40;
        double tuning = Math.Pow(2, cents / 1200);
        double drumGain = 0.15 + random.NextDouble() * 0.35;
        double melodyGain = 0.05 + random.NextDouble() * 0.1;
        double lead = 0.5;
        double keyRolloff = 0.7 + random.NextDouble() * 1.3;   // 鍵盤の倍音の減り方（明るい音〜丸い音）
        int keyHarmonics = 4 + random.Next(7);
        double bassRolloff = 0.7 + random.NextDouble() * 0.8;

        var progression = new List<(ChordSymbol Chord, int Beats)>();
        var pool = minor ? MinorPool : MajorPool;
        for (int i = 0; i < chords; i++)
        {
            var (degree, type) = i == 0 ? (0, minor ? ChordTypes.Minor : ChordTypes.Major) : pool[random.Next(pool.Length)];
            var chord = new ChordSymbol((key + degree) % 12, type);
            if (progression.Count > 0 && progression[^1].Chord.Name == chord.Name)
            {
                i--;
                continue;
            }

            progression.Add((chord, random.NextDouble() < 0.6 ? 4 : random.NextDouble() < 0.5 ? 8 : 2));
        }

        double total = lead + progression.Sum(p => p.Beats) * beat + 1.0;
        var samples = new float[(int)(total * SampleRate)];
        var truth = new List<TruthSegment> { new(0, lead, null) };
        int[] scale = minor ? MinorScale : MajorScale;

        double time = lead;
        foreach (var (chord, beats) in progression)
        {
            double end = time + beats * beat;
            truth.Add(new TruthSegment(time, end, chord));
            int[] notes = Voicing(chord, random);

            // 鍵盤: 2拍ごと（または毎拍）に弾き直す
            double step = random.NextDouble() < 0.5 ? beat : beat * 2;
            for (double t = time; t < end - 1e-6; t += step)
            {
                foreach (int note in notes)
                {
                    AddTone(samples, t, Math.Min(step, end - t), Frequency(note, tuning), 0.12, keyHarmonics, keyRolloff, 2.5);
                }
            }

            // ベース: 8分音符。8割は根音、残りは3度か5度（転回形）
            int bassPc = random.NextDouble() < 0.8 ? chord.Root : chord.PitchClasses[random.Next(1, chord.PitchClasses.Count)];
            int bassNote = 36 + ((bassPc - 36 % 12 + 12) % 12);   // C2〜B2
            for (double t = time; t < end - 1e-6; t += beat / 2)
            {
                AddTone(samples, t, beat / 2 * 0.9, Frequency(bassNote, tuning), 0.18, 8, bassRolloff, 6);
            }

            // メロディ: 音階の音（コード外の音も含む）
            for (double t = time; t < end - 1e-6;)
            {
                double length = beat * (random.NextDouble() < 0.5 ? 0.5 : 1);
                int degree = scale[random.Next(scale.Length)];
                int note = 72 + ((key + degree) % 12);
                AddTone(samples, t, Math.Min(length, end - t) * 0.9, Frequency(note, tuning), melodyGain, 3, 1.5, 3);
                t += length;
            }

            // ドラム
            int beatIndex = 0;
            for (double t = time; t < end - 1e-6; t += beat, beatIndex++)
            {
                if (beatIndex % 2 == 0)
                {
                    AddKick(samples, t, drumGain * 1.5);
                }
                else
                {
                    AddSnare(samples, t, drumGain, random);
                }

                AddHat(samples, t, drumGain * 0.4, random);
                AddHat(samples, t + beat / 2, drumGain * 0.3, random);
            }

            time = end;
        }

        truth.Add(new TruthSegment(time, total, null));
        Normalize(samples);
        string description = $"種{seed}: {NoteUtilName(key)}{(minor ? "m" : "")} {bpm}BPM ずれ{cents:+0;-0}セント ドラム{drumGain:0.00} 倍音{keyHarmonics}/{keyRolloff:0.0}";
        return new SyntheticSong(samples, truth, description);
    }

    private static string NoteUtilName(int pc) => new ChordSymbol(pc, ChordTypes.Major).Name;

    private static double Frequency(int note, double tuning) => 440 * tuning * Math.Pow(2, (note - 69) / 12.0);

    /// <summary>鍵盤の押さえ方（C3〜C5 付近、ときどき転回）。</summary>
    private static int[] Voicing(ChordSymbol chord, Random random)
    {
        int baseNote = 48 + chord.Root;
        if (baseNote > 55)
        {
            baseNote -= 12;
        }

        var notes = chord.Type.Intervals.Select(i => baseNote + i).ToList();
        int inversions = random.Next(3);
        for (int i = 0; i < inversions && i < notes.Count; i++)
        {
            notes[i] += 12;
        }

        if (random.NextDouble() < 0.5)
        {
            notes.Add(notes.Min() + 12);   // 根音や一番下の音を重ねる
        }

        return [.. notes];
    }

    /// <summary>倍音つきの音（立ち上がり 5ms、指数で減衰）を足す。</summary>
    private static void AddTone(float[] buffer, double start, double length, double frequency, double gain, int harmonics, double rolloff, double decay)
    {
        int from = (int)(start * SampleRate);
        int count = (int)(length * SampleRate);
        for (int h = 1; h <= harmonics; h++)
        {
            double f = frequency * h;
            if (f > SampleRate / 2.2)
            {
                break;
            }

            double amp = gain / Math.Pow(h, rolloff);
            double w = 2 * Math.PI * f / SampleRate;
            for (int i = 0; i < count && from + i < buffer.Length; i++)
            {
                double t = (double)i / SampleRate;
                double env = Math.Min(1, t / 0.005) * Math.Exp(-decay * t) * Math.Min(1, (count - i) / (0.01 * SampleRate));
                buffer[from + i] += (float)(amp * env * Math.Sin(w * i));
            }
        }
    }

    private static void AddKick(float[] buffer, double start, double gain)
    {
        int from = (int)(start * SampleRate);
        double phase = 0;
        for (int i = 0; i < 0.2 * SampleRate && from + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            double f = 50 + 100 * Math.Exp(-t * 30);
            phase += 2 * Math.PI * f / SampleRate;
            buffer[from + i] += (float)(gain * Math.Exp(-t * 18) * Math.Sin(phase));
        }
    }

    private static void AddSnare(float[] buffer, double start, double gain, Random random)
    {
        int from = (int)(start * SampleRate);
        for (int i = 0; i < 0.18 * SampleRate && from + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            double noise = random.NextDouble() * 2 - 1;
            double tone = Math.Sin(2 * Math.PI * 190 * t);
            buffer[from + i] += (float)(gain * Math.Exp(-t * 22) * (0.8 * noise + 0.4 * tone));
        }
    }

    private static void AddHat(float[] buffer, double start, double gain, Random random)
    {
        int from = (int)(start * SampleRate);
        double previous = 0;
        for (int i = 0; i < 0.06 * SampleRate && from + i < buffer.Length; i++)
        {
            double t = (double)i / SampleRate;
            double noise = random.NextDouble() * 2 - 1;
            buffer[from + i] += (float)(gain * Math.Exp(-t * 70) * (noise - previous) * 0.5);   // 差分で高い音だけにする
            previous = noise;
        }
    }

    private static void Normalize(float[] samples)
    {
        float max = samples.Max(MathF.Abs);
        if (max > 0)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= 0.8f / max;
            }
        }
    }

    /// <summary>モノラル配列をステレオの音として読む。</summary>
    private sealed class MonoArraySource(float[] mono, int sampleRate) : ISampleProvider
    {
        private int _position;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);

        public int Read(Span<float> buffer)
        {
            int frames = Math.Min(buffer.Length / 2, mono.Length - _position);
            for (int f = 0; f < frames; f++)
            {
                buffer[2 * f] = mono[_position];
                buffer[2 * f + 1] = mono[_position];
                _position++;
            }

            return frames * 2;
        }
    }
}
