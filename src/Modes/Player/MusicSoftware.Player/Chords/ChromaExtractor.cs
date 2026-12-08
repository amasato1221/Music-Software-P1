using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Player.Chords;

/// <summary>フレームごとのクロマ（12の音名 C, C#, …, B ごとの強さ）。</summary>
/// <param name="Treble">中高音域のクロマ（C3〜B6。和音を見る）</param>
/// <param name="Bass">低音域のクロマ（C2〜F#3。ベース音を見る。最大値 1 に正規化）</param>
/// <param name="Rms">フレームの音の大きさ（実効値）</param>
/// <param name="Hop">フレームの間隔（フレーム k は Hop×k から Hop×(k+1) を表す）</param>
/// <param name="Tuning">推定した基準ピッチのずれ（半音。-0.5〜0.5）</param>
public sealed record ChromaFrames(float[][] Treble, float[][] Bass, double[] Rms, TimeSpan Hop, double Tuning)
{
    /// <summary>フレームの数</summary>
    public int Count => Treble.Length;
}

/// <summary>
/// 曲の音（モノラル）からフレームごとのクロマを求める。
/// 1. 短時間フーリエ変換（約 0.37 秒の窓、約 0.09 秒ずつずらす）
/// 2. HPSS でドラムを弱める
/// 3. 曲全体の基準ピッチのずれを推定し、半音ごとの帯に分けて足し合わせる（低い音も高い音も1半音を1つとして数える）
/// 4. 対数で圧縮し（大きい音だけが効きすぎないように）、近くの音高の平均を引いて雑音を消してから、音名ごとに足し合わせる
/// </summary>
public sealed class ChromaExtractor
{
    /// <summary>使う一番低い音（MIDI 36 = C2）</summary>
    public const int LowestNote = 36;

    /// <summary>使う一番高い音（MIDI 95 = B6）</summary>
    public const int HighestNote = 95;

    /// <summary>和音を見る音域の下端（MIDI 48 = C3）</summary>
    public const int TrebleLowestNote = 48;

    /// <summary>ベース音を見る音域の上端（MIDI 54 = F#3）</summary>
    public const int BassHighestNote = 54;

    /// <summary>対数圧縮の強さ</summary>
    public const double Compression = 100;

    /// <summary>短い音（1つの和音）用に作る。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    public ChromaExtractor(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        SampleRate = sampleRate;
    }

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; }

    /// <summary>
    /// 短い音全体のクロマ（中高音域）を1つ求める。曲の解析と同じ手順で全フレームを求めて足し合わせ、最大値が 1 になるように正規化する
    /// （全部 0 ならそのまま）。1つの和音を確かめるときに使う。
    /// </summary>
    /// <param name="mono">モノラルのサンプル</param>
    /// <param name="rms">音の大きさ（実効値）</param>
    public float[] Compute(ReadOnlySpan<float> mono, out double rms)
    {
        var decimator = new Decimator(Decimator.FactorFor(SampleRate));
        var decimated = new List<float>();
        decimator.Process(mono, decimated);
        double sum = 0;
        foreach (float v in mono)
        {
            sum += (double)v * v;
        }

        rms = mono.Length == 0 ? 0 : Math.Sqrt(sum / mono.Length);
        ChromaFrames frames = Extract(decimated, SampleRate / decimator.Factor);
        var chroma = new float[12];
        foreach (float[] row in frames.Treble)
        {
            for (int i = 0; i < 12; i++)
            {
                chroma[i] += row[i];
            }
        }

        NormalizeMax(chroma);
        return chroma;
    }

    /// <summary>周波数に一番近い音名（0=C, 1=C#, …, 9=A, 11=B）。</summary>
    public static int PitchClassOf(double frequency)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frequency);
        int midi = (int)Math.Round(69 + 12 * Math.Log2(frequency / 440.0));
        return ((midi % 12) + 12) % 12;
    }

    /// <summary>FFT の長さ（窓が 0.4 秒以下になる最大の2のべき乗。最低 256）。</summary>
    public static int FrameSizeFor(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        int size = 256;
        while (size * 2 <= sampleRate * 0.4)
        {
            size *= 2;
        }

        return size;
    }

    /// <summary>クロマを求める。</summary>
    /// <param name="mono">モノラルのサンプル（Decimator で 11kHz 前後に下げたもの）</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="cancellationToken">中断</param>
    public static ChromaFrames Extract(IReadOnlyList<float> mono, int sampleRate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mono);
        int frameSize = FrameSizeFor(sampleRate);
        int hopSize = frameSize / 4;
        TimeSpan hop = TimeSpan.FromSeconds((double)hopSize / sampleRate);
        double binWidth = (double)sampleRate / frameSize;
        double maxFrequency = Math.Min(NoteFrequency(HighestNote + 1, 0), sampleRate / 2.0);
        int bins = Math.Min(frameSize / 2, (int)(maxFrequency / binWidth) + 1);

        // フレーム k の窓の中心が Hop×(k+0.5) に来るように前を 0 で埋める
        int pad = frameSize / 2 - hopSize / 2;
        int frames = mono.Count == 0 ? 0 : (mono.Count + hopSize - 1) / hopSize;
        var window = new float[frameSize];
        for (int i = 0; i < frameSize; i++)
        {
            window[i] = (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / frameSize)));
        }

        var spectrogram = new float[frames][];
        var rms = new double[frames];
        var real = new float[frameSize];
        var imaginary = new float[frameSize];
        for (int k = 0; k < frames; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Array.Clear(imaginary);
            int start = k * hopSize - pad;
            double sum = 0;
            for (int i = 0; i < frameSize; i++)
            {
                int index = start + i;
                float value = index >= 0 && index < mono.Count ? mono[index] : 0f;
                real[i] = value * window[i];
            }

            // 音の大きさはこのフレームが表す区間（Hop 1つ分）で測る（フレームの数の決め方から、区間には必ず1つ以上ある）
            int from = k * hopSize;
            int to = Math.Min(mono.Count, from + hopSize);
            for (int i = from; i < to; i++)
            {
                sum += mono[i] * mono[i];
            }

            rms[k] = Math.Sqrt(sum / (to - from));
            Fft.Transform(real, imaginary);
            var row = new float[bins];
            for (int b = 0; b < bins; b++)
            {
                row[b] = MathF.Sqrt(real[b] * real[b] + imaginary[b] * imaginary[b]);
            }

            spectrogram[k] = row;
        }

        Hpss.KeepHarmonic(spectrogram, cancellationToken: cancellationToken);
        double tuning = EstimateTuning(spectrogram, binWidth);
        float[][] pitch = ToSemitones(spectrogram, binWidth, tuning);
        Compress(pitch);

        var treble = new float[frames][];
        var bass = new float[frames][];
        for (int k = 0; k < frames; k++)
        {
            treble[k] = new float[12];
            bass[k] = new float[12];
            for (int note = LowestNote; note <= HighestNote; note++)
            {
                float value = pitch[k][note - LowestNote];
                if (note >= TrebleLowestNote)
                {
                    treble[k][note % 12] += value;
                }

                if (note <= BassHighestNote)
                {
                    bass[k][note % 12] += value;
                }
            }

            NormalizeMax(bass[k]);
        }

        return new ChromaFrames(treble, bass, rms, hop, tuning);
    }

    /// <summary>音の周波数（tuning 半音ずらした基準ピッチで）。</summary>
    public static double NoteFrequency(double note, double tuning) => 440 * Math.Pow(2, (note - 69 + tuning) / 12);

    /// <summary>
    /// 基準ピッチのずれ（半音、-0.5〜0.5）を推定する。
    /// 100Hz〜2kHz のスペクトルの山の位置（放物線で補間）が半音の格子からどれだけずれているかを、大きさで重みづけした円周平均で求める。
    /// 山がなければ 0。
    /// </summary>
    public static double EstimateTuning(float[][] spectrogram, double binWidth)
    {
        ArgumentNullException.ThrowIfNull(spectrogram);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(binWidth);
        double x = 0, y = 0;
        foreach (float[] row in spectrogram)
        {
            float max = 0;
            foreach (float v in row)
            {
                max = Math.Max(max, v);
            }

            for (int b = 1; b < row.Length - 1; b++)
            {
                float v = row[b];
                if (v <= row[b - 1] || v < row[b + 1] || v < max * 0.1f)
                {
                    continue;
                }

                // 左より大きく右以上なので分母は必ず負（0 にならない）
                double denominator = row[b - 1] - 2 * v + row[b + 1];
                double offset = 0.5 * (row[b - 1] - row[b + 1]) / denominator;
                double frequency = (b + offset) * binWidth;
                if (frequency < 100 || frequency > 2000)
                {
                    continue;
                }

                double semitone = 12 * Math.Log2(frequency / 440.0);
                double angle = 2 * Math.PI * (semitone - Math.Round(semitone));
                x += v * Math.Cos(angle);
                y += v * Math.Sin(angle);
            }
        }

        // 山がなければ x = y = 0 で、Atan2(0, 0) は 0
        return Math.Atan2(y, x) / (2 * Math.PI);
    }

    /// <summary>周波数ごとの振幅を半音ごとの帯（LowestNote〜HighestNote）に足し合わせる。</summary>
    public static float[][] ToSemitones(float[][] spectrogram, double binWidth, double tuning)
    {
        ArgumentNullException.ThrowIfNull(spectrogram);
        int notes = HighestNote - LowestNote + 1;
        int bins = spectrogram.Length == 0 ? 0 : spectrogram[0].Length;
        var noteOfBin = new int[bins];
        for (int b = 0; b < bins; b++)
        {
            noteOfBin[b] = -1;
            if (b == 0)
            {
                continue;
            }

            int note = (int)Math.Round(69 + 12 * Math.Log2(b * binWidth / 440.0) - tuning);
            if (note >= LowestNote && note <= HighestNote)
            {
                noteOfBin[b] = note - LowestNote;
            }
        }

        var result = new float[spectrogram.Length][];
        for (int k = 0; k < spectrogram.Length; k++)
        {
            var row = new float[notes];
            for (int b = 0; b < bins; b++)
            {
                if (noteOfBin[b] >= 0)
                {
                    row[noteOfBin[b]] += spectrogram[k][b];
                }
            }

            result[k] = row;
        }

        return result;
    }

    /// <summary>
    /// 対数で圧縮し（log(1 + Compression × 値 / 曲全体の目安)）、前後1オクターブの平均を引いて 0 未満は 0 にする。
    /// 曲全体の目安は各フレームの最大値の平均（全部 0 なら何もしない）。
    /// </summary>
    public static void Compress(float[][] pitch)
    {
        ArgumentNullException.ThrowIfNull(pitch);
        double reference = 0;
        foreach (float[] row in pitch)
        {
            reference += row.Length == 0 ? 0 : row.Max();
        }

        reference = pitch.Length == 0 ? 0 : reference / pitch.Length;
        if (reference <= 0)
        {
            return;
        }

        var logged = new double[pitch[0].Length];
        foreach (float[] row in pitch)
        {
            for (int n = 0; n < row.Length; n++)
            {
                logged[n] = Math.Log(1 + Compression * row[n] / reference);
            }

            for (int n = 0; n < row.Length; n++)
            {
                int from = Math.Max(0, n - 12);
                int to = Math.Min(row.Length - 1, n + 12);
                double mean = 0;
                for (int j = from; j <= to; j++)
                {
                    mean += logged[j];
                }

                mean /= to - from + 1;
                row[n] = (float)Math.Max(0, logged[n] - mean);
            }
        }
    }

    /// <summary>最大値が 1 になるように割る（全部 0 ならそのまま）。</summary>
    public static void NormalizeMax(float[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        float max = values.Length == 0 ? 0 : values.Max();
        if (max > 0)
        {
            for (int i = 0; i < values.Length; i++)
            {
                values[i] /= max;
            }
        }
    }
}
