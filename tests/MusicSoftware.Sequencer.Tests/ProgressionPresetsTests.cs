using MusicSoftware.Sequencer.Harmony;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>定番のコード進行の一覧と移調（U-Q-PP）のテスト。</summary>
public class ProgressionPresetsTests
{
    // ───── 一覧 ─────

    [Fact]
    public void U_Q_PP_01_一覧は10種で_どれもコード進行として読める()
    {
        Assert.Equal(
            new[] { "王道進行", "小室進行", "カノン進行", "丸サ進行", "ツーファイブワン", "循環進行", "ポップの定番", "スリーコード", "12小節ブルース", "アンダルシア進行" },
            ProgressionPresets.All.Select(p => p.Name));
        foreach (ProgressionPreset preset in ProgressionPresets.All)
        {
            // C メジャー以外の全キーでも読める（♭・# の書き方を含めて）
            for (int key = 0; key < 12; key++)
            {
                ProgressionParseResult result = ChordProgression.Parse(preset.ToText(key, Scales.Major), 1920);
                Assert.True(result.IsValid, $"{preset.Name} キー{key}");
            }
        }
    }

    [Fact]
    public void U_Q_PP_02_一覧に出す名前は名前と度数()
    {
        Assert.Equal("王道進行（IV-V-iii-vi）", ProgressionPresets.All[0].ToString());
    }

    // ───── マイナー系の判定（短3度あり AND 長3度なし）MCC ─────

    [Theory]
    [InlineData(new[] { 0, 2, 3, 5, 7, 8, 10 }, true)]  // 短3度あり・長3度なし → マイナー
    [InlineData(new[] { 0, 3, 4, 7 }, false)]           // 短3度あり・長3度あり
    [InlineData(new[] { 0, 2, 4, 5, 7, 9, 11 }, false)] // 短3度なし・長3度あり
    [InlineData(new[] { 0, 2, 7 }, false)]              // 短3度なし・長3度なし
    public void U_Q_PP_03_マイナー系の判定(int[] intervals, bool expected)
    {
        Assert.Equal(expected, ProgressionPresets.IsMinor(new ScaleType("試験", intervals)));
    }

    [Fact]
    public void U_Q_PP_04_用意したスケールの判定とnull()
    {
        Assert.Equal(
            new[] { false, true, true, true, false, true, true },
            Scales.All.Select(ProgressionPresets.IsMinor));
        Assert.Throws<ArgumentNullException>(() => ProgressionPresets.IsMinor(null!));
    }

    [Theory]
    [InlineData(0, false, 0)]   // C メジャー
    [InlineData(9, true, 0)]    // A マイナー → C
    [InlineData(10, true, 1)]   // B♭ マイナー → D♭（12 を超えたら折り返す）
    [InlineData(-1, false, 11)] // 範囲外は 12 で割った余り
    public void U_Q_PP_05_基準のメジャーキー(int keyRoot, bool minor, int expected)
    {
        Assert.Equal(expected, ProgressionPresets.MajorTonic(keyRoot, minor ? Scales.NaturalMinor : Scales.Major));
    }

    [Fact]
    public void U_Q_PP_06_flat系のキー()
    {
        // F B♭ E♭ A♭ D♭ G♭ だけ ♭ で書く
        Assert.Equal(
            new[] { 1, 3, 5, 6, 8, 10 },
            Enumerable.Range(0, 12).Where(ProgressionPresets.UsesFlats));
        Assert.True(ProgressionPresets.UsesFlats(-7));
    }

    // ───── 移調 ─────

    [Fact]
    public void U_Q_PP_07_移調_シャープ系_フラット系_分数コード_コード名でない書き方()
    {
        Assert.Equal("C | D | Bm | Em", ProgressionPresets.Transpose("F | G | Em | Am", 7));
        Assert.Equal("BbM7 | A7 | Dm7 | Cm7 F7", ProgressionPresets.Transpose("FM7 | E7 | Am7 | Gm7 C7", 5));
        Assert.Equal("D/F# | - | % | Xyz", ProgressionPresets.Transpose("C/E | - | % | Xyz", 2));
        Assert.Equal("C G", ProgressionPresets.Transpose("  C    G ", 12));
        Assert.Throws<ArgumentNullException>(() => ProgressionPresets.Transpose(null!, 0));
    }

    [Fact]
    public void U_Q_PP_08_キーとスケールに合わせた進行()
    {
        ProgressionPreset komuro = ProgressionPresets.All[1];
        Assert.Equal("Am | F | G | C", komuro.ToText(0, Scales.Major));
        Assert.Equal("Am | F | G | C", komuro.ToText(9, Scales.NaturalMinor));
        Assert.Equal("Em | C | D | G", komuro.ToText(7, Scales.Major));
        Assert.Equal("Dm | Bb | C | F", komuro.ToText(2, Scales.Blues));
        Assert.Equal(
            "Eb7 | Eb7 | Eb7 | Eb7 | Ab7 | Ab7 | Eb7 | Eb7 | Bb7 | Ab7 | Eb7 | Bb7",
            ProgressionPresets.All[8].ToText(3, Scales.Major));
    }
}
