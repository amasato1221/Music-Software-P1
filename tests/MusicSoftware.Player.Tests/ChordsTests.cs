using MusicSoftware.Audio.Music;
using MusicSoftware.Player.Chords;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests;

/// <summary>Decimator・Hpss・ChromaExtractor・KeyEstimator・ChordRecognizer・ChordDecoder・ChordTimeline・ChordAnalysis のテスト。</summary>
public class ChordsTests
{
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    /// <summary>テスト用の候補（12音 × メジャー・マイナー）。</summary>
    internal static List<ChordCandidate> Triads()
    {
        var list = new List<ChordCandidate>();
        for (int root = 0; root < 12; root++)
        {
            list.Add(new ChordCandidate(Names[root], root, [root, (root + 4) % 12, (root + 7) % 12]));
        }

        for (int root = 0; root < 12; root++)
        {
            list.Add(new ChordCandidate(Names[root] + "m", root, [root, (root + 3) % 12, (root + 7) % 12]));
        }

        return list;
    }

    /// <summary>MIDI ノート番号の和音（サイン波の和）を作る。</summary>
    internal static float[] ChordSamples(int[] notes, double seconds, int sampleRate = 48000, double amplitude = 0.2)
    {
        var samples = new float[(int)(seconds * sampleRate)];
        foreach (int note in notes)
        {
            double f = 440 * Math.Pow(2, (note - 69) / 12.0);
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] += (float)(amplitude * Math.Sin(2 * Math.PI * f * i / sampleRate));
            }
        }

        return samples;
    }


    /// <summary>MIDI ノート番号の音の周波数（cents だけずらす）。</summary>
    private static double Hz(double note, double cents = 0) => 440 * Math.Pow(2, (note - 69 + cents / 100) / 12);

    private static float[] Sine(double frequency, int count, int sampleRate, double amplitude = 0.5)
    {
        var s = new float[count];
        for (int i = 0; i < count; i++)
        {
            s[i] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / sampleRate));
        }

        return s;
    }

    // ── Decimator ──

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void 間引き_割合が不正_例外(int factor) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Decimator(factor));

    [Theory]
    [InlineData(48000, 4)]
    [InlineData(44100, 4)]
    [InlineData(22050, 2)]
    [InlineData(96000, 8)]
    [InlineData(8000, 1)]   // 11025 未満でも最低 1
    public void 間引き_割合の決め方(int rate, int expected) => Assert.Equal(expected, Decimator.FactorFor(rate));

    [Fact]
    public void 間引き_周波数が不正_例外() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Decimator.FactorFor(0));

    [Fact]
    public void 間引き_出力null_例外() =>
        Assert.Throws<ArgumentNullException>(() => new Decimator(2).Process([1f], null!));

    [Fact]
    public void 間引き_割合1はそのまま()
    {
        var d = new Decimator(1);
        Assert.Equal(1, d.Factor);
        var output = new List<float>();
        d.Process([0.1f, 0.2f, 0.3f], output);
        Assert.Equal([0.1f, 0.2f, 0.3f], output);
    }

    [Fact]
    public void 間引き_分けて渡しても一度に渡しても同じ()
    {
        float[] input = Sine(300, 1001, 48000);
        var all = new List<float>();
        new Decimator(4).Process(input, all);
        var parts = new List<float>();
        var d = new Decimator(4);
        d.Process(input.AsSpan(0, 333), parts);
        d.Process(input.AsSpan(333, 1), parts);
        d.Process(input.AsSpan(334), parts);
        Assert.Equal(251, all.Count);   // 0, 4, 8, … 1000
        Assert.Equal(all.Count, parts.Count);
        for (int i = 0; i < all.Count; i++)
        {
            Assert.Equal(all[i], parts[i], 5);
        }
    }

    [Fact]
    public void 間引き_低い音は残り高い音は消える()
    {
        static double Rms(List<float> v) => Math.Sqrt(v.Skip(100).Average(x => (double)x * x));
        var low = new List<float>();
        new Decimator(4).Process(Sine(300, 48000, 48000), low);
        var high = new List<float>();
        new Decimator(4).Process(Sine(9000, 48000, 48000), high);   // 間引いた後のナイキスト（6kHz）より上
        Assert.InRange(Rms(low), 0.33, 0.38);   // 0.5/√2
        Assert.True(Rms(high) < 0.01);
    }

    // ── Hpss ──

    [Fact]
    public void HPSS_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => Hpss.KeepHarmonic(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hpss.KeepHarmonic([], timeRadius: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hpss.KeepHarmonic([], frequencyRadius: -1));
        Assert.Throws<ArgumentNullException>(() => Hpss.Median(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hpss.Median([1f], 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hpss.Median([1f], 2));
    }

    [Fact]
    public void HPSS_中央値_奇数と偶数()
    {
        Assert.Equal(2f, Hpss.Median([3f, 1f, 2f], 3));
        Assert.Equal(3f, Hpss.Median([4f, 1f, 3f, 2f], 4));   // 偶数個は上側
        Assert.Equal(1f, Hpss.Median([1f, 9f], 1));           // 先頭 count 個だけ
    }

    [Fact]
    public void HPSS_空は何もしない() => Hpss.KeepHarmonic([]);

    [Fact]
    public void HPSS_続く音は残り_一瞬で広がる音は消える_全部0は0()
    {
        // 9フレーム × 9周波数。周波数 2 に続く音、フレーム 4 に全周波数へ広がる音（ドラム）
        var s = new float[9][];
        for (int t = 0; t < 9; t++)
        {
            s[t] = new float[9];
            s[t][2] = 1;
        }

        for (int b = 0; b < 9; b++)
        {
            s[4][b] += 1;
        }

        Hpss.KeepHarmonic(s, 2, 2);
        Assert.True(s[0][2] > 0.99f);    // 続く音は残る
        Assert.True(s[4][6] < 0.01f);    // ドラムは消える
        Assert.Equal(0f, s[0][6]);       // 音がない所（h+p=0）は 0
    }

    [Fact]
    public void HPSS_中断()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => Hpss.KeepHarmonic([new float[3]], cancellationToken: cancel.Token));
    }

    // ── ChromaExtractor ──

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void クロマ_サンプリング周波数が不正_例外(int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChromaExtractor(rate));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChromaExtractor.FrameSizeFor(rate));
    }

    [Theory]
    [InlineData(440.0, 9)]
    [InlineData(261.63, 0)]
    [InlineData(277.18, 1)]
    [InlineData(55.0, 9)]
    [InlineData(30.87, 11)]   // B0
    public void 音名(double frequency, int expected) => Assert.Equal(expected, ChromaExtractor.PitchClassOf(frequency));

    [Fact]
    public void 音名_周波数が0以下_例外() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ChromaExtractor.PitchClassOf(0));

    [Theory]
    [InlineData(12000, 4096)]
    [InlineData(11025, 4096)]
    [InlineData(22050, 8192)]
    [InlineData(100, 256)]   // 最低 256
    public void クロマ_FFTの長さ(int rate, int expected) => Assert.Equal(expected, ChromaExtractor.FrameSizeFor(rate));

    [Fact]
    public void クロマ_Cメジャーの和音_CEGが強い()
    {
        var extractor = new ChromaExtractor(48000);
        Assert.Equal(48000, extractor.SampleRate);
        float[] chroma = extractor.Compute(ChordSamples([60, 64, 67], 1), out double rms);
        Assert.True(rms > 0.1);
        Assert.Equal(1f, chroma.Max());
        int[] top3 = chroma.Select((v, i) => (v, i)).OrderByDescending(x => x.v).Take(3).Select(x => x.i).Order().ToArray();
        Assert.Equal([0, 4, 7], top3);
    }

    [Fact]
    public void クロマ_無音と空は全部0()
    {
        var extractor = new ChromaExtractor(48000);
        float[] silent = extractor.Compute(new float[4800], out double rms);
        Assert.All(silent, v => Assert.Equal(0f, v));
        Assert.Equal(0, rms);
        float[] empty = extractor.Compute(ReadOnlySpan<float>.Empty, out double emptyRms);
        Assert.Equal(0, emptyRms);
        Assert.All(empty, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void クロマ_取り出し_引数null_空()
    {
        Assert.Throws<ArgumentNullException>(() => ChromaExtractor.Extract(null!, 12000));
        ChromaFrames frames = ChromaExtractor.Extract([], 12000);
        Assert.Equal(0, frames.Count);
        Assert.Equal(0, frames.Tuning);
    }

    [Fact]
    public void クロマ_取り出し_フレームの数と間隔と音の大きさ()
    {
        // 12kHz: FFT 4096、間隔 1024。2500 サンプル → 3 フレーム（最後は半端）
        float[] mono = Sine(Hz(52), 2500, 12000);   // E3（和音の音域とベースの音域の重なり）
        ChromaFrames f = ChromaExtractor.Extract(mono, 12000);
        Assert.Equal(3, f.Count);
        Assert.Equal(1024 / 12000.0, f.Hop.TotalSeconds, 6);
        Assert.InRange(f.Rms[0], 0.34, 0.37);
        Assert.InRange(f.Rms[2], 0.34, 0.37);   // 半端な最後の区間も、ある分だけで測る
        Assert.Equal(4, Array.IndexOf(f.Treble[1], f.Treble[1].Max()));   // E
        Assert.Equal(4, Array.IndexOf(f.Bass[1], 1f));                    // ベースにも入る（最大 1）
    }

    [Fact]
    public void クロマ_取り出し_低いサンプリング周波数でも上限を超えない()
    {
        // 2kHz ではナイキスト（1kHz）が音域の上限より低い
        ChromaFrames f = ChromaExtractor.Extract(Sine(Hz(69), 4000, 2000), 2000);
        Assert.Equal(9, Array.IndexOf(f.Treble[1], f.Treble[1].Max()));
    }

    [Fact]
    public void クロマ_取り出し_中断()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => ChromaExtractor.Extract(new float[100], 12000, cancel.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(-40)]
    public void クロマ_基準ピッチのずれを推定(double cents)
    {
        float[] mono = new float[24000];
        foreach (int note in new[] { 57, 64, 69, 72 })
        {
            float[] s = Sine(Hz(note, cents), mono.Length, 12000, 0.2);
            for (int i = 0; i < mono.Length; i++) mono[i] += s[i];
        }

        ChromaFrames f = ChromaExtractor.Extract(mono, 12000);
        Assert.InRange(f.Tuning * 100, cents - 6, cents + 6);
    }

    [Fact]
    public void クロマ_ずれの推定_引数不正_山なし()
    {
        Assert.Throws<ArgumentNullException>(() => ChromaExtractor.EstimateTuning(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChromaExtractor.EstimateTuning([], 0));
        Assert.Equal(0, ChromaExtractor.EstimateTuning([new float[10]], 10));   // 全部 0 → 山なし
    }

    /// <summary>山とみなす条件（左より大きい・右以上・最大の1割以上）と周波数の範囲（100Hz〜2kHz）の組み合わせ。</summary>
    [Theory]
    [InlineData(new float[] { 0, 1, 0, 0 }, 1000.0, true)]     // すべて満たす（1000Hz）
    [InlineData(new float[] { 1, 1, 0, 0 }, 1000.0, false)]    // 左と同じ → 山ではない
    [InlineData(new float[] { 0, 1, 2, 0 }, 1500.0, false)]    // 右より小さい → 山ではない（右の 2 は 3000Hz で範囲外）
    [InlineData(new float[] { 0, 0.05f, 0, 1 }, 1000.0, false)] // 最大の1割未満（1 は端で山にならない）
    [InlineData(new float[] { 0, 1, 1, 0 }, 1000.0, true)]     // 右と同じでも山（左より大きく右以上）
    [InlineData(new float[] { 0, 1, 0, 0 }, 50.0, false)]      // 100Hz 未満
    [InlineData(new float[] { 0, 1, 0, 0 }, 3000.0, false)]    // 2kHz より上
    public void クロマ_ずれの推定_山の条件(float[] row, double binWidth, bool counted)
    {
        double tuning = ChromaExtractor.EstimateTuning([row], binWidth);
        if (counted)
        {
            Assert.NotEqual(0, tuning);
        }
        else
        {
            Assert.Equal(0, tuning);
        }
    }

    [Fact]
    public void クロマ_半音の帯()
    {
        Assert.Throws<ArgumentNullException>(() => ChromaExtractor.ToSemitones(null!, 1, 0));
        Assert.Empty(ChromaExtractor.ToSemitones([], 1, 0));
        // 1Hz 刻み 0〜3999Hz。0Hz と範囲外は数えない
        var row = new float[4000];
        row[0] = 5;                                  // 0Hz
        row[(int)Math.Round(Hz(69))] = 1;            // A4 = 440
        row[20] = 7;                                 // 範囲外（低い）
        row[3999] = 7;                               // 範囲外（高い）
        float[] pitch = ChromaExtractor.ToSemitones([row], 1, 0)[0];
        Assert.Equal(ChromaExtractor.HighestNote - ChromaExtractor.LowestNote + 1, pitch.Length);
        Assert.Equal(1f, pitch[69 - ChromaExtractor.LowestNote]);
        Assert.Equal(1f, pitch.Sum());
        // ずれ +1 半音なら 440Hz は G#4 の帯へ
        float[] shifted = ChromaExtractor.ToSemitones([row], 1, 1)[0];
        Assert.Equal(1f, shifted[68 - ChromaExtractor.LowestNote]);
    }

    [Fact]
    public void クロマ_圧縮()
    {
        Assert.Throws<ArgumentNullException>(() => ChromaExtractor.Compress(null!));
        ChromaExtractor.Compress([]);              // 空
        ChromaExtractor.Compress([[]]);            // 長さ 0 の行（目安 0）
        float[][] zero = [new float[5]];
        ChromaExtractor.Compress(zero);            // 全部 0 → そのまま
        Assert.All(zero[0], v => Assert.Equal(0f, v));

        // 1つだけ強い → 対数で圧縮し、周りの平均を引く。周りは 0 未満にならない
        float[][] p = [new float[30]];
        p[0][15] = 10;
        ChromaExtractor.Compress(p);
        Assert.Equal((float)(Math.Log(101) * 24 / 25), p[0][15], 4);
        Assert.Equal(0f, p[0][14]);
    }

    [Fact]
    public void クロマ_最大を1に()
    {
        Assert.Throws<ArgumentNullException>(() => ChromaExtractor.NormalizeMax(null!));
        float[] empty = [];
        ChromaExtractor.NormalizeMax(empty);
        float[] zero = [0, 0];
        ChromaExtractor.NormalizeMax(zero);
        Assert.Equal([0f, 0f], zero);
        float[] v = [1, 4, 2];
        ChromaExtractor.NormalizeMax(v);
        Assert.Equal([0.25f, 1f, 0.5f], v);
    }

    // ── KeyEstimator ──

    [Theory]
    [InlineData(0, false, 4, true)]    // C メジャーの E
    [InlineData(0, false, 3, false)]   // C メジャーに E♭ はない
    [InlineData(9, true, 0, true)]     // A マイナーの C
    [InlineData(9, true, 8, true)]     // A マイナーの G#（和声的短音階）
    [InlineData(9, true, 1, false)]    // A マイナーに C# はない
    public void キー_音階に含まれるか(int tonic, bool minor, int pc, bool expected) =>
        Assert.Equal(expected, new MusicalKey(tonic, minor).Contains(pc));

    [Fact]
    public void キー_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => KeyEstimator.Estimate(null!));
        Assert.Throws<ArgumentException>(() => KeyEstimator.Estimate(new double[11]));
    }

    [Fact]
    public void キー_音が平らなら不明() => Assert.Null(KeyEstimator.Estimate(new double[12]));

    [Fact]
    public void キー_推定()
    {
        // C メジャーの音階の音が多い → C メジャー
        double[] cMajor = [3, 0, 2, 0, 2, 2, 0, 3, 0, 2, 0, 1];
        Assert.Equal(new MusicalKey(0, false), KeyEstimator.Estimate(cMajor));
        // マイナーの重要度を A に回したもの → A マイナー
        double[] aMinor = Enumerable.Range(0, 12).Select(i => KeyEstimator.MinorProfile[(i - 9 + 12) % 12]).ToArray();
        Assert.Equal(new MusicalKey(9, true), KeyEstimator.Estimate(aMinor));
        Assert.True(double.IsNaN(KeyEstimator.Correlation(new double[12], KeyEstimator.MajorProfile, 0)));
    }

    // ── ChordRecognizer ──

    [Fact]
    public void 照合_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new ChordRecognizer(null!));
        Assert.Throws<ArgumentException>(() => new ChordRecognizer([]));
        Assert.Throws<ArgumentNullException>(() => ChordRecognizer.BuildTemplate(null!));
        var r = new ChordRecognizer(Triads());
        Assert.Throws<ArgumentNullException>(() => r.Recognize(null!, 1));
        Assert.Throws<ArgumentException>(() => r.Recognize(new float[11], 1));
        var scores = new double[24];
        Assert.Throws<ArgumentNullException>(() => r.Score(null!, null, scores));
        Assert.Throws<ArgumentException>(() => r.Score(new float[12], new float[11], scores));
        Assert.Throws<ArgumentNullException>(() => r.Score(new float[12], null, null!));
        Assert.Throws<ArgumentException>(() => r.Score(new float[12], null, new double[3]));
        Assert.Throws<ArgumentNullException>(() => ChordRecognizer.Similarity(null!, new double[12]));
        Assert.Throws<ArgumentNullException>(() => ChordRecognizer.Similarity(new float[12], null!));
    }

    [Fact]
    public void 照合_既定値()
    {
        var r = new ChordRecognizer(Triads());
        Assert.Equal(ChordRecognizer.DefaultMinScore, r.MinScore);
        Assert.Equal(ChordRecognizer.DefaultSilenceRms, r.SilenceRms);
        Assert.Equal(24, r.Candidates.Count);
    }

    [Fact]
    public void 照合_型は倍音を含み_根音を強め_重複は1回()
    {
        // C(0,4,7) の型: C=1.2(1+.6²) + F(5)?なし … 各音名の重みを確かめる
        double d = ChordRecognizer.HarmonicDecay;
        double[] t = ChordRecognizer.BuildTemplate(new ChordCandidate("C", 12, [0, 4, 7, 7, 24]));
        double one = 1 + d + d * d * d;          // 1・2・4 倍音（同じ音名）
        double fifth = d * d + d * d * d * d * d; // 3・6 倍音（5度上）
        double third = d * d * d * d;            // 5 倍音（長3度上）
        Assert.Equal(1.2 * one + 0, t[0], 9);                         // C: 根音（F からの5度はない）
        Assert.Equal(one + 1.2 * third, t[4], 9);                     // E: 自分 + C の5倍音
        Assert.Equal(one + 1.2 * fifth, t[7], 9);                     // G: 自分 + C の3・6倍音
        Assert.Equal(fifth + third, t[11], 9);                        // B: E の3・6倍音 + G の5倍音
        Assert.Equal(1.0 * fifth, t[2], 9);                           // D: G の3・6倍音
        Assert.Equal(0, t[1]);
        Assert.Same(t.GetType(), new ChordRecognizer([new ChordCandidate("C", 0, [0])]).TemplateOf(0).GetType());
    }

    [Theory]
    [InlineData(new[] { 60, 64, 67 }, "C")]
    [InlineData(new[] { 57, 60, 64 }, "Am")]
    [InlineData(new[] { 55, 59, 62 }, "G")]
    [InlineData(new[] { 62, 65, 69 }, "Dm")]
    [InlineData(new[] { 64, 68, 71 }, "E")]
    [InlineData(new[] { 52, 55, 59, 64 }, "Em")]   // 転回・重複があっても同じ
    public void 照合_和音を当てる(int[] notes, string expected)
    {
        var r = new ChordRecognizer(Triads());
        var extractor = new ChromaExtractor(48000);
        float[] chroma = extractor.Compute(ChordSamples(notes, 1), out double rms);
        int index = r.Recognize(chroma, rms);
        Assert.Equal(expected, r.Candidates[index].Name);
    }

    /// <summary>コードなしの条件（無音 ／ 似ている度合いが下限未満）。</summary>
    [Fact]
    public void 照合_コードなし()
    {
        var r = new ChordRecognizer(Triads());
        float[] c = new float[12];
        c[0] = 1; c[4] = 1; c[7] = 1;
        Assert.Equal(-1, r.Recognize(c, 0.001));             // 無音
        Assert.Equal(-1, r.Recognize(new float[12], 1));     // 全部 0 → 類似度 0
        float[] spread = new float[12];
        spread[1] = 1; spread[6] = 1;                         // C# と F#: どの3和音にも遠い
        Assert.Equal(-1, new ChordRecognizer(Triads(), minScore: 0.9).Recognize(spread, 1));
        Assert.Equal(0, r.Recognize(c, 1));                  // 下限以上 → C
    }

    [Fact]
    public void 照合_同点なら先の候補_根音で区別()
    {
        var cands = new List<ChordCandidate>
        {
            new("C6", 0, [0, 4, 7, 9]),
            new("Am7", 9, [9, 0, 4, 7]),
            new("Cコピー", 0, [0, 4, 7, 9]),
        };
        var r = new ChordRecognizer(cands, minScore: 0);
        float[] cStrong = [1f, 0, 0, 0, 0.7f, 0, 0, 0.7f, 0, 0.7f, 0, 0];
        float[] aStrong = [0.7f, 0, 0, 0, 0.7f, 0, 0, 0.7f, 0, 1f, 0, 0];
        Assert.Equal(0, r.Recognize(cStrong, 1));   // 同点の「Cコピー」より先の C6
        Assert.Equal(1, r.Recognize(aStrong, 1));
    }

    /// <summary>ベース音の加点: 根音の加点と構成音の加点の大きいほう。</summary>
    [Fact]
    public void 照合_ベース音で区別()
    {
        var r = new ChordRecognizer(Triads(), silenceRms: 0);
        float[] eMinorish = new float[12];
        eMinorish[0] = 0.6f; eMinorish[4] = 1; eMinorish[7] = 1; eMinorish[11] = 0.6f;   // C と Em の中間
        float[] bassC = new float[12]; bassC[0] = 1;
        float[] bassE = new float[12]; bassE[4] = 1;
        float[] bassG = new float[12]; bassG[7] = 1;
        float[] noBass = new float[12];
        var scores = new double[24];

        r.Score(eMinorish, noBass, scores);
        double cPlain = scores[0];
        r.Score(eMinorish, null, scores);
        Assert.Equal(cPlain, scores[0]);                                                   // 全部 0 と null は同じ
        r.Score(eMinorish, bassC, scores);
        Assert.Equal(cPlain + ChordRecognizer.BassRootWeight, scores[0], 9);               // 根音（根音の加点が大きい）
        r.Score(eMinorish, bassG, scores);
        Assert.Equal(cPlain + ChordRecognizer.BassToneWeight, scores[0], 9);               // 根音以外の構成音
        r.Score(eMinorish, noBass, scores);
        double emPlain = scores[16];
        r.Score(eMinorish, bassE, scores);
        Assert.Equal(emPlain + ChordRecognizer.BassRootWeight, scores[16], 9);             // Em の根音
        Assert.Equal(cPlain + ChordRecognizer.BassToneWeight, scores[0], 9);               // C の3度
        Assert.Equal("C", r.Candidates[r.Recognize(eMinorish, 1, bassC)].Name);
    }

    [Fact]
    public void 照合_根音や構成音が範囲外の数でも12で割った余りで扱う()
    {
        var r = new ChordRecognizer([new ChordCandidate("C", 12, [-12, 16, 19])], minScore: 0.5, silenceRms: 0);
        float[] c = new float[12];
        c[0] = 1; c[4] = 1; c[7] = 1;
        Assert.Equal(0, r.Recognize(c, 0));
        float[] bass = new float[12]; bass[4] = 1;
        var scores = new double[1];
        r.Score(c, bass, scores);
        Assert.True(scores[0] > ChordRecognizer.Similarity(c, r.TemplateOf(0)));
    }

    [Fact]
    public void 類似度_どちらかが0なら0()
    {
        Assert.Equal(0, ChordRecognizer.Similarity(new float[12], Enumerable.Repeat(1.0, 12).ToArray()));
        Assert.Equal(0, ChordRecognizer.Similarity(Enumerable.Repeat(1f, 12).ToArray(), new double[12]));
        Assert.Equal(1, ChordRecognizer.Similarity(Enumerable.Repeat(1f, 12).ToArray(), Enumerable.Repeat(2.0, 12).ToArray()), 9);
    }

    // ── ChordDecoder ──

    /// <summary>引数の範囲（同じ確率は 0 より大きく 1 より小さい：2条件の組み合わせ）。</summary>
    [Theory]
    [InlineData(0.0, 1.0, 1.0)]
    [InlineData(-0.1, 1.0, 1.0)]
    [InlineData(1.0, 1.0, 1.0)]
    [InlineData(0.5, 0.0, 1.0)]
    [InlineData(0.5, 1.0, 0.0)]
    public void 並びの選択_引数不正_例外(double stay, double outOfKey, double sharpness) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChordDecoder(stay, outOfKey, sharpness));

    [Fact]
    public void 並びの選択_既定値()
    {
        var d = new ChordDecoder();
        Assert.Equal(ChordDecoder.DefaultStayProbability, d.StayProbability);
        Assert.Equal(ChordDecoder.DefaultOutOfKeyWeight, d.OutOfKeyWeight);
        Assert.Equal(ChordDecoder.DefaultSharpness, d.Sharpness);
    }

    [Fact]
    public void 並びの選択_キーに合うか()
    {
        var c = new ChordCandidate("C", 0, [0, 4, 7]);
        var fm = new ChordCandidate("Fm", 5, [5, 8, 0]);
        Assert.Throws<ArgumentNullException>(() => ChordDecoder.FitsKey(null!, null));
        Assert.True(ChordDecoder.FitsKey(fm, null));                          // キー不明
        Assert.True(ChordDecoder.FitsKey(c, new MusicalKey(0, false)));        // 合う
        Assert.False(ChordDecoder.FitsKey(fm, new MusicalKey(0, false)));      // A♭ が合わない
    }

    [Fact]
    public void 並びの選択_引数不正_空()
    {
        var d = new ChordDecoder();
        List<ChordCandidate> abc = Abc;
        Assert.Throws<ArgumentNullException>(() => d.Decode(null!, [], abc, null, 0.5));
        Assert.Throws<ArgumentNullException>(() => d.Decode([], null!, abc, null, 0.5));
        Assert.Throws<ArgumentNullException>(() => d.Decode([], [], null!, null, 0.5));
        Assert.Throws<ArgumentException>(() => d.Decode([new double[3]], [], abc, null, 0.5));
        Assert.Throws<ArgumentException>(() => d.Decode([new double[2]], [false], abc, null, 0.5));
        Assert.Throws<ArgumentException>(() => d.Decode([null!], [false], abc, null, 0.5));
        Assert.Empty(d.Decode([], [], abc, null, 0.5));
    }

    private static double[][] Scores(params int[] best) =>
        best.Select(b => Enumerable.Range(0, 3).Select(i => i == b ? 0.9 : 0.3).ToArray()).ToArray();

    [Fact]
    public void 並びの選択_一瞬の揺れは続くほうに_無音とコードなし()
    {
        var d = new ChordDecoder(0.9, 1, 5);
        // A が続く中に B が1フレームだけ → A のまま
        Assert.Equal([0, 0, 0, 0, 0, 0], d.Decode(Scores(0, 0, 0, 1, 0, 0), new bool[6], Abc, null, 0.5));
        // 長く続けば変わる
        Assert.Equal([0, 0, 0, 2, 2, 2, 2, 2], d.Decode(Scores(0, 0, 0, 2, 2, 2, 2, 2), new bool[8], Abc, null, 0.5));
        // 無音はコードなし。どれも低ければコードなし
        Assert.Equal([-1, -1, 0, 0], d.Decode(Scores(0, 0, 0, 0), [true, true, false, false], Abc, null, 0.5));
        Assert.Equal([-1, -1], d.Decode([[0.1, 0.1, 0.1], [0.1, 0.1, 0.1]], new bool[2], Abc, null, 0.5));
    }

    [Fact]
    public void 並びの選択_キーに合うコードを選びやすい()
    {
        // B と C が同じくらい → キーに合う C を選ぶ（B=B,D#,F# は C メジャーに合わない）
        double[][] scores = [[0.3, 0.8, 0.8], [0.3, 0.8, 0.8]];
        var d = new ChordDecoder(0.9, 0.1, 15);
        Assert.Equal([2, 2], d.Decode(scores, new bool[2], Abc, new MusicalKey(0, false), 0.5));
        // キーが B なら B（同点は先の候補）
        Assert.Equal([1, 1], d.Decode(scores, new bool[2], Abc, new MusicalKey(11, false), 0.5));
    }

    [Fact]
    public void 並びの選択_一番良い前の状態の選び方()
    {
        // 前のフレームの良さが 状態0 < 状態1 < 状態2 の順・逆順のどちらでも、変わる先は自分以外で一番良い状態から
        var d = new ChordDecoder(0.5, 1, 15);
        Assert.Equal([2, 2, 0], d.Decode([[0.1, 0.5, 0.9], [0.1, 0.5, 0.9], [0.95, 0.1, 0.1]], new bool[3], Abc, null, 0));
        Assert.Equal([0, 0, 2], d.Decode([[0.9, 0.5, 0.1], [0.9, 0.5, 0.1], [0.1, 0.1, 0.95]], new bool[3], Abc, null, 0));
        Assert.Equal([1, 1, 0], d.Decode([[0.5, 0.9, 0.1], [0.5, 0.9, 0.1], [0.95, 0.1, 0.1]], new bool[3], Abc, null, 0));
    }

    [Fact]
    public void 並びの選択_候補なし_コードなしだけ()
    {
        var d = new ChordDecoder();
        Assert.Equal([-1, -1], d.Decode([[], []], new bool[2], [], null, 0.5));
    }

    [Fact]
    public void 並びの選択_中断()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => new ChordDecoder().Decode(Scores(0, 0), new bool[2], Abc, null, 0.5, cancel.Token));
    }

    // ── ChordTimeline ──

    private static readonly List<ChordCandidate> Abc =
    [
        new("A", 9, [9, 1, 4]),
        new("B", 11, [11, 3, 6]),
        new("C", 0, [0, 4, 7]),
    ];

    private static string Describe(ChordTimeline t) =>
        string.Join(" ", t.Segments.Select(s => $"{s.Chord?.Name ?? "N"}:{s.Start.TotalSeconds:0}-{s.End.TotalSeconds:0}"));

    [Fact]
    public void 並び_引数不正_例外()
    {
        TimeSpan hop = TimeSpan.FromSeconds(1);
        Assert.Throws<ArgumentNullException>(() => new ChordTimeline(null!));
        Assert.Throws<ArgumentNullException>(() => ChordTimeline.FromFrames(null!, Abc, hop));
        Assert.Throws<ArgumentNullException>(() => ChordTimeline.FromFrames([0], null!, hop));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChordTimeline.FromFrames([0], Abc, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChordTimeline.FromFrames([0], Abc, hop, smoothRadius: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChordTimeline.FromFrames([0], Abc, hop, minFrames: 0));
    }

    [Fact]
    public void 並び_空()
    {
        ChordTimeline t = ChordTimeline.FromFrames([], Abc, TimeSpan.FromSeconds(1));
        Assert.Same(ChordTimeline.Empty, t);
        Assert.Null(t.At(TimeSpan.Zero));
        Assert.Null(t.NextChord(TimeSpan.Zero));
    }

    [Fact]
    public void 並び_まとめる_コードなし_ならさない設定()
    {
        ChordTimeline t = ChordTimeline.FromFrames([0, 0, 0, -1, -1, -1, 2, 2, 2], Abc, TimeSpan.FromSeconds(1), smoothRadius: 0, minFrames: 1);
        Assert.Equal("A:0-3 N:3-6 C:6-9", Describe(t));
    }

    [Fact]
    public void 並び_多数決で1フレームの揺れを消す_同数なら元の値()
    {
        // 1 が1つだけ混ざる → 周りの 0 に。端の 2,2 は同数（2 と 0 が2つずつ）なら元の値のまま
        ChordTimeline t = ChordTimeline.FromFrames([0, 0, 1, 0, 0, 2, 2], Abc, TimeSpan.FromSeconds(1), smoothRadius: 2, minFrames: 1);
        Assert.Equal("A:0-5 C:5-7", Describe(t));
    }

    [Fact]
    public void 並び_短い区間は前に含める_先頭なら次に含める()
    {
        TimeSpan s = TimeSpan.FromSeconds(1);
        Assert.Equal("A:0-7", Describe(ChordTimeline.FromFrames([0, 0, 0, 1, 1, 0, 0], Abc, s, 0, 3)));
        Assert.Equal("A:0-7", Describe(ChordTimeline.FromFrames([0, 0, 0, 1, 0, 0, 0], Abc, s, 0, 3)));   // 短い区間を含めた後、同じコードが続く
        Assert.Equal("A:0-5 C:5-9", Describe(ChordTimeline.FromFrames([0, 0, 0, 1, 1, 2, 2, 2, 2], Abc, s, 0, 3)));
        Assert.Equal("C:0-6", Describe(ChordTimeline.FromFrames([1, 0, 2, 2, 2, 2], Abc, s, 0, 3)));
        Assert.Equal("B:0-2", Describe(ChordTimeline.FromFrames([1, 1], Abc, s, 0, 3)));
    }

    [Fact]
    public void 並び_時刻で探す_次のコード()
    {
        TimeSpan s = TimeSpan.FromSeconds(1);
        var t = new ChordTimeline(
        [
            new ChordSegment(s * 1, s * 3, Abc[0]),
            new ChordSegment(s * 3, s * 4, null),
            new ChordSegment(s * 4, s * 6, Abc[2]),
            new ChordSegment(s * 6, s * 8, null),
        ]);
        Assert.Equal(-1, t.IndexAt(TimeSpan.Zero));          // 先頭より前
        Assert.Equal(0, t.IndexAt(s * 1));                    // 始まりちょうど
        Assert.Equal(1, t.IndexAt(s * 3));                    // 終わりちょうど → 次の区間
        Assert.Equal(2, t.IndexAt(s * 5.5));
        Assert.Equal(-1, t.IndexAt(s * 8));                   // 最後より後
        Assert.Equal("A", t.At(s * 2)!.Chord!.Name);
        Assert.Null(t.At(s * 9));

        Assert.Equal("C", t.NextChord(s * 2)!.Chord!.Name);  // 間のコードなしを飛ばす
        Assert.Equal("A", t.NextChord(TimeSpan.Zero)!.Chord!.Name);   // 区間の外（先頭より前）
        Assert.Null(t.NextChord(s * 5));                      // この後にコードなし
        Assert.Null(t.NextChord(s * 9));                      // 最後より後
    }

    private sealed class ArraySource(float[] mono, int channels = 2) : ISampleProvider
    {
        private int _pos;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, channels);

        public int Read(Span<float> buffer)
        {
            int frames = Math.Min(buffer.Length / channels, mono.Length - _pos);
            for (int f = 0; f < frames; f++)
            {
                for (int ch = 0; ch < channels; ch++)
                {
                    buffer[f * channels + ch] = mono[_pos];
                }

                _pos++;
            }

            return frames * channels;
        }
    }

    [Fact]
    public void 解析_引数null_例外()
    {
        var r = new ChordRecognizer(Triads());
        Assert.Throws<ArgumentNullException>(() => ChordAnalysis.Analyze(null!, r, default));
        Assert.Throws<ArgumentNullException>(() => ChordAnalysis.Analyze(new ArraySource([]), null!, default));
    }

    [Fact]
    public void 解析_C_Am_無音の並びになる()
    {
        float[] song = [.. ChordSamples([60, 64, 67, 48], 2), .. ChordSamples([57, 60, 64, 45], 2), .. new float[48000]];
        ChordTimeline t = ChordAnalysis.Analyze(new ArraySource(song), new ChordRecognizer(Triads()), default);

        Assert.Equal("C", t.At(TimeSpan.FromSeconds(1))!.Chord!.Name);
        Assert.Equal("Am", t.At(TimeSpan.FromSeconds(3))!.Chord!.Name);
        Assert.Null(t.At(TimeSpan.FromSeconds(4.7))!.Chord);
        Assert.Equal("Am", t.NextChord(TimeSpan.FromSeconds(1))!.Chord!.Name);
        // 切り替わりの位置は 0.3 秒以内の誤差
        Assert.InRange(t.NextChord(TimeSpan.FromSeconds(1))!.Start.TotalSeconds, 1.7, 2.3);
    }

    [Fact]
    public void 解析_モノラル_空の音_並びの選び方を指定()
    {
        ChordTimeline t = ChordAnalysis.Analyze(new ArraySource(ChordSamples([62, 65, 69], 1), channels: 1), new ChordRecognizer(Triads()), default, new ChordDecoder(0.9));
        Assert.Equal("Dm", t.At(TimeSpan.FromSeconds(0.5))!.Chord!.Name);
        Assert.Empty(ChordAnalysis.Analyze(new ArraySource([]), new ChordRecognizer(Triads()), default).Segments);
    }

    [Fact]
    public void 解析_全部無音_コードなしだけ()
    {
        ChordTimeline t = ChordAnalysis.Analyze(new ArraySource(new float[48000]), new ChordRecognizer(Triads()), default);
        Assert.All(t.Segments, s => Assert.Null(s.Chord));
    }

    [Fact]
    public void 解析_中断()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            ChordAnalysis.Analyze(new ArraySource(ChordSamples([60], 1)), new ChordRecognizer(Triads()), cancel.Token));
    }
}
