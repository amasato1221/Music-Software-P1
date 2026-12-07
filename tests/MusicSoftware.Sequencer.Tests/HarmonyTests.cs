using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Harmony;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>スケール、置ける音の判定、コードの転回形、コード進行のテスト。</summary>
public class HarmonyTests
{
    // ───── スケール ─────

    [Fact]
    public void スケール_一覧と表示名()
    {
        Assert.Equal(7, Scales.All.Count);
        Assert.Equal("マイナー", Scales.NaturalMinor.ToString());
        Assert.Same(Scales.Blues, Scales.Find("ブルース"));
        Assert.Null(Scales.Find("なし"));
        Assert.Null(Scales.Find(null));
        Assert.Equal(0b1010_1011_0101, Scales.Major.Mask);
    }

    [Fact]
    public void スケール_Fマイナーの音()
    {
        // F G A♭ B♭ C D♭ E♭
        int[] expected = { 65, 67, 68, 70, 72, 73, 75 };
        int[] actual = Enumerable.Range(65, 12).Where(n => Scales.Contains(n, 5, Scales.NaturalMinor)).ToArray();
        Assert.Equal(expected, actual);
        Assert.True(Scales.Contains(5 - 12, 5, Scales.NaturalMinor));
        Assert.Throws<ArgumentNullException>(() => Scales.Contains(60, 0, null!));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(13, 1)]
    [InlineData(-1, 11)]
    [InlineData(-12, 0)]
    public void スケール_12で割った余り(int value, int expected)
    {
        Assert.Equal(expected, Scales.Mod12(value));
    }

    // ───── 置ける音 ─────

    // MCC：制限の種類 × コードが読めたか × 音が含まれるか（テスト仕様書 表 Q-MCC-10）
    [Theory]
    [InlineData(PlacementLimit.None, true, 61, true)]
    [InlineData(PlacementLimit.None, false, 61, true)]
    [InlineData(PlacementLimit.Scale, true, 65, true)]
    [InlineData(PlacementLimit.Scale, true, 66, false)]
    [InlineData(PlacementLimit.Scale, false, 66, false)]
    [InlineData(PlacementLimit.ChordTones, true, 68, true)]
    [InlineData(PlacementLimit.ChordTones, true, 67, false)]
    [InlineData(PlacementLimit.ChordTones, false, 67, true)]
    public void 置ける音_Fマイナー(PlacementLimit limit, bool chordReadable, int note, bool expected)
    {
        ChordSymbol? chord = chordReadable ? ChordSymbol.Parse("Fm") : null;
        Assert.Equal(expected, PlacementRule.IsAllowed(note, limit, 5, Scales.NaturalMinor, chord));
    }

    [Theory]
    [InlineData(64, true)]
    [InlineData(60, true)]
    [InlineData(62, false)]
    public void 置ける音_分数コードはベース音も構成音(int note, bool expected)
    {
        Assert.Equal(expected, PlacementRule.IsAllowed(note, PlacementLimit.ChordTones, 0, Scales.Major, ChordSymbol.Parse("C/E")));
        Assert.True(PlacementRule.IsAllowed(65, PlacementLimit.ChordTones, 0, Scales.Major, ChordSymbol.Parse("Dm7/F")));
    }

    [Fact]
    public void 置ける音_選択肢()
    {
        Assert.Equal(new[] { "制限なし", "スケールの音", "コードの構成音" }, PlacementRule.Choices.Select(c => c.Value));
    }

    // ───── 転回形 ─────

    [Theory]
    [InlineData(0, new[] { 60, 64, 67 })]
    [InlineData(1, new[] { 64, 67, 72 })]
    [InlineData(2, new[] { 67, 72, 76 })]
    [InlineData(5, new[] { 67, 72, 76 })]
    [InlineData(-1, new[] { 60, 64, 67 })]
    public void 転回形_Cメジャー(int inversion, int[] expected)
    {
        Assert.Equal(expected, ChordVoicing.GetNotes(ChordSymbol.Parse("C"), 60, inversion));
    }

    [Fact]
    public void 転回形_音が2つなら第1転回形まで_分数コードは転回しない_範囲外は除く()
    {
        Assert.Equal(new[] { 67, 72 }, ChordVoicing.GetNotes(ChordSymbol.Parse("C5"), 60, 2));
        Assert.Equal(new[] { 52, 60, 64, 67 }, ChordVoicing.GetNotes(ChordSymbol.Parse("C/E"), 60, 2));
        Assert.Equal(new[] { 120, 124, 127 }, ChordVoicing.GetNotes(ChordSymbol.Parse("Ab"), 120, 0));
        Assert.Equal(new[] { 124, 127 }, ChordVoicing.GetNotes(ChordSymbol.Parse("Ab"), 120, 1));
        Assert.Throws<ArgumentNullException>(() => ChordVoicing.GetNotes(null!, 60, 0));
        Assert.Equal(3, ChordVoicing.Inversions.Count);
    }

    [Theory]
    [InlineData("F", 62, 65)]
    [InlineData("C", 71, 60)]
    [InlineData("A", 0, 9)]
    public void 転回形_クリックした段のオクターブにルート(string chord, int clicked, int expected)
    {
        Assert.Equal(expected, ChordVoicing.RootInOctaveOf(ChordSymbol.Parse(chord), clicked));
        Assert.Throws<ArgumentNullException>(() => ChordVoicing.RootInOctaveOf(null!, 0));
    }

    // ───── コード進行 ─────

    [Fact]
    public void コード進行_小節ごと_1小節に2つなら半分ずつ()
    {
        ProgressionParseResult r = ChordProgression.Parse("C | Am | F G7", 1920);
        Assert.True(r.IsValid);
        Assert.Empty(r.Errors);
        Assert.Equal(5760, r.TotalTicks);
        Assert.Equal(
            new[] { ("C", 0L, 1920L), ("Am", 1920L, 1920L), ("F", 3840L, 960L), ("G7", 4800L, 960L) },
            r.Items.Select(i => (i.Chord!.Name, i.StartTick, i.LengthTicks)));
    }

    [Fact]
    public void コード進行_割り切れない分は最後に足す()
    {
        ProgressionParseResult r = ChordProgression.Parse("C F G", 1000);
        Assert.Equal(new long[] { 333, 333, 334 }, r.Items.Select(i => i.LengthTicks));
    }

    [Fact]
    public void コード進行_休み_繰り返し_空の小節_前後の区切り_改行()
    {
        ProgressionParseResult r = ChordProgression.Parse("| C | % | - | |\nN.C. NC Am |", 100);
        Assert.Empty(r.Errors);
        Assert.Equal(500, r.TotalTicks);
        Assert.Equal(new[] { "C", "C", null, null, null, null, "Am" }, r.Items.Select(i => i.Chord?.Name));
    }

    [Fact]
    public void コード進行_休みの後の繰り返しは前のコード()
    {
        ProgressionParseResult r = ChordProgression.Parse("Dm - %", 300);
        Assert.Equal(new[] { "Dm", null, "Dm" }, r.Items.Select(i => i.Chord?.Name));
    }

    [Fact]
    public void コード進行_読めない書き方と前のない繰り返しはエラー()
    {
        ProgressionParseResult r = ChordProgression.Parse("% | C | Xyz", 480);
        Assert.False(r.IsValid);
        Assert.Equal(new[] { "%（前のコードがありません）", "Xyz" }, r.Errors);
        Assert.Equal(3, r.Items.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("|")]
    [InlineData("- | N.C.")]
    public void コード進行_コードがなければ無効(string? text)
    {
        Assert.False(ChordProgression.Parse(text, 480).IsValid);
    }

    [Fact]
    public void コード進行_1小節の長さが0以下は例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ChordProgression.Parse("C", 0));
    }

    [Fact]
    public void コード進行_ノートを作る_ルートはC3からB3_休みは置かない()
    {
        ProgressionParseResult r = ChordProgression.Parse("C | - | Bm", 1920);
        var notes = ChordProgression.CreateNotes(r, 480, 0);
        Assert.Equal(
            new[] { (480L, 48), (480L, 52), (480L, 55), (4320L, 59), (4320L, 62), (4320L, 66) },
            notes.Select(n => (n.StartTick, n.Note)));
        Assert.All(notes, n => Assert.Equal(1920, n.LengthTicks));
        Assert.All(notes, n => Assert.Equal(ChordProgression.DefaultVelocity, n.Velocity));

        var inverted = ChordProgression.CreateNotes(ChordProgression.Parse("C", 1920), 0, 1);
        Assert.Equal(new[] { 52, 55, 60 }, inverted.Select(n => n.Note));
        Assert.Throws<ArgumentNullException>(() => ChordProgression.CreateNotes(null!, 0, 0));
    }
}
