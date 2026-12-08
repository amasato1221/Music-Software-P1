using MusicSoftware.Player.Chords;
using Xunit.Abstractions;

namespace MusicSoftware.Player.Tests.ChordEvaluation;

/// <summary>
/// 合成曲でコード判定の正解率を測る（精度が下がっていないかの確認）。
/// 種 1〜12 は調整に使った曲、種 101〜112 は調整に使っていない曲。
/// 改善前（PR #13 の方式）は それぞれ 一致 45.6% / 48.8%、根音+長短 72.4% / 72.9% だった。
/// </summary>
public class ChordAccuracyTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1, 0.82, 0.90)]
    [InlineData(101, 0.75, 0.82)]
    public void 合成曲の正解率(int firstSeed, double minExact, double minMajMin)
    {
        var recognizer = new ChordRecognizer(ChordVocabulary.Build());
        const int count = 12;
        double exact = 0, root = 0, majMin = 0;
        for (int seed = firstSeed; seed < firstSeed + count; seed++)
        {
            SyntheticSong song = SyntheticSong.Generate(seed);
            ChordTimeline timeline = ChordAnalysis.Analyze(song.ToSampleProvider(), recognizer, default);
            ChordAccuracyResult r = ChordAccuracy.Measure(song, timeline);
            output.WriteLine($"{song.Description}  一致 {r.Exact:P1}  根音 {r.Root:P1}  根音+長短 {r.MajMin:P1}");
            exact += r.Exact;
            root += r.Root;
            majMin += r.MajMin;
        }

        exact /= count;
        root /= count;
        majMin /= count;
        output.WriteLine($"平均  一致 {exact:P1}  根音 {root:P1}  根音+長短 {majMin:P1}");
        Assert.True(exact >= minExact, $"一致 {exact:P1} が {minExact:P0} 未満");
        Assert.True(majMin >= minMajMin, $"根音+長短 {majMin:P1} が {minMajMin:P0} 未満");
    }

    [Fact]
    public void 正解率_判定なしは0()
    {
        SyntheticSong song = SyntheticSong.Generate(1, chords: 2);
        Assert.Equal(new ChordAccuracyResult(0, 0, 0), ChordAccuracy.Measure(song, ChordTimeline.Empty) with { });
        Assert.Null(song.TruthAt(-1));
    }
}
