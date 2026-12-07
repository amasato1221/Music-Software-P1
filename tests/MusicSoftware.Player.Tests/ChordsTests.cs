using MusicSoftware.Player.Chords;
using NAudio.Wave;

namespace MusicSoftware.Player.Tests;

/// <summary>ChromaExtractor・ChordRecognizer・ChordTimeline・ChordAnalysis のテスト。</summary>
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

    // ── ChromaExtractor ──

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void クロマ_サンプリング周波数が不正_例外(int rate) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChromaExtractor(rate));

    [Fact]
    public void クロマ_長さが2のべき乗でない_例外() =>
        Assert.Throws<ArgumentException>(() => new ChromaExtractor(48000, 1000));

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

    [Fact]
    public void クロマ_Cメジャーの和音_CEGが強い()
    {
        var extractor = new ChromaExtractor(48000);
        Assert.Equal(48000, extractor.SampleRate);
        Assert.Equal(ChromaExtractor.DefaultFrameSize, extractor.FrameSize);
        float[] chroma = extractor.Compute(ChordSamples([60, 64, 67], 0.2), out double rms);
        Assert.True(rms > 0.1);
        Assert.Equal(1f, chroma.Max());
        int[] top3 = chroma.Select((v, i) => (v, i)).OrderByDescending(x => x.v).Take(3).Select(x => x.i).Order().ToArray();
        Assert.Equal([0, 4, 7], top3);
    }

    [Fact]
    public void クロマ_無音と空は全部0()
    {
        var extractor = new ChromaExtractor(48000);
        float[] silent = extractor.Compute(new float[100], out double rms);
        Assert.All(silent, v => Assert.Equal(0f, v));
        Assert.Equal(0, rms);
        float[] empty = extractor.Compute(ReadOnlySpan<float>.Empty, out double emptyRms);
        Assert.Equal(0, emptyRms);
        Assert.All(empty, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void クロマ_範囲外の高い音は数えない()
    {
        var extractor = new ChromaExtractor(48000);
        // 範囲外の音だけなら、窓の漏れで少し残るだけで、範囲内の音より十分小さい
        var mix = ChordSamples([120], 0.2);
        var inRange = ChordSamples([69], 0.2, amplitude: 0.01);
        for (int i = 0; i < mix.Length; i++) mix[i] += inRange[i];
        float[] chroma = extractor.Compute(mix, out _);
        Assert.Equal(9, Array.IndexOf(chroma, chroma.Max()));   // A が一番強い
    }

    // ── ChordRecognizer ──

    [Fact]
    public void 照合_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new ChordRecognizer(null!));
        Assert.Throws<ArgumentException>(() => new ChordRecognizer([]));
        var r = new ChordRecognizer(Triads());
        Assert.Throws<ArgumentNullException>(() => r.Recognize(null!, 1));
        Assert.Throws<ArgumentException>(() => r.Recognize(new float[11], 1));
    }

    [Fact]
    public void 照合_既定値()
    {
        var r = new ChordRecognizer(Triads());
        Assert.Equal(ChordRecognizer.DefaultMinScore, r.MinScore);
        Assert.Equal(ChordRecognizer.DefaultSilenceRms, r.SilenceRms);
        Assert.Equal(24, r.Candidates.Count);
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
        float[] chroma = extractor.Compute(ChordSamples(notes, 0.2), out double rms);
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
        Assert.Equal(-1, r.Recognize(Enumerable.Repeat(1f, 12).ToArray(), 1));   // 全音が同じ強さ → どれにも近くない
        Assert.Equal(-1, r.Recognize(new float[12], 1));     // 全部 0 → 類似度 0
        Assert.Equal(0, r.Recognize(c, 1));                  // 下限以上 → C
    }

    [Fact]
    public void 照合_同点なら先の候補_根音で区別()
    {
        // 同じ構成音（C6 と Am7）は根音を強めた型で区別する
        var cands = new List<ChordCandidate>
        {
            new("C6", 0, [0, 4, 7, 9]),
            new("Am7", 9, [9, 0, 4, 7]),
            new("Cコピー", 0, [0, 4, 7, 9]),
        };
        var r = new ChordRecognizer(cands);
        float[] cStrong = [1f, 0, 0, 0, 0.7f, 0, 0, 0.7f, 0, 0.7f, 0, 0];
        float[] aStrong = [0.7f, 0, 0, 0, 0.7f, 0, 0, 0.7f, 0, 1f, 0, 0];
        Assert.Equal(0, r.Recognize(cStrong, 1));   // 同点の「Cコピー」より先の C6
        Assert.Equal(1, r.Recognize(aStrong, 1));
    }

    [Fact]
    public void 照合_根音や構成音が範囲外の数でも12で割った余りで扱う()
    {
        var r = new ChordRecognizer([new ChordCandidate("C", 12, [-12, 16, 19])], minScore: 0.5, silenceRms: 0);
        float[] c = new float[12];
        c[0] = 1; c[4] = 1; c[7] = 1;
        Assert.Equal(0, r.Recognize(c, 0));
    }

    [Fact]
    public void 類似度_どちらかが0なら0()
    {
        Assert.Equal(0, ChordRecognizer.Similarity(new float[12], Enumerable.Repeat(1.0, 12).ToArray()));
        Assert.Equal(0, ChordRecognizer.Similarity(Enumerable.Repeat(1f, 12).ToArray(), new double[12]));
        Assert.Equal(1, ChordRecognizer.Similarity(Enumerable.Repeat(1f, 12).ToArray(), Enumerable.Repeat(2.0, 12).ToArray()), 9);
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

    // ── ChordAnalysis ──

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
        float[] song = [.. ChordSamples([60, 64, 67], 2), .. ChordSamples([57, 60, 64], 2), .. new float[48000]];
        ChordTimeline t = ChordAnalysis.Analyze(new ArraySource(song), new ChordRecognizer(Triads()), default);

        Assert.Equal("C", t.At(TimeSpan.FromSeconds(1))!.Chord!.Name);
        Assert.Equal("Am", t.At(TimeSpan.FromSeconds(3))!.Chord!.Name);
        Assert.Null(t.At(TimeSpan.FromSeconds(4.7))!.Chord);
        Assert.Equal("Am", t.NextChord(TimeSpan.FromSeconds(1))!.Chord!.Name);
        // 切り替わりの位置は 0.3 秒以内の誤差
        Assert.InRange(t.NextChord(TimeSpan.FromSeconds(1))!.Start.TotalSeconds, 1.7, 2.3);
    }

    [Fact]
    public void 解析_モノラル_空の音()
    {
        ChordTimeline t = ChordAnalysis.Analyze(new ArraySource(ChordSamples([62, 65, 69], 1), channels: 1), new ChordRecognizer(Triads()), default);
        Assert.Equal("Dm", t.At(TimeSpan.FromSeconds(0.5))!.Chord!.Name);
        Assert.Empty(ChordAnalysis.Analyze(new ArraySource([]), new ChordRecognizer(Triads()), default).Segments);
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
