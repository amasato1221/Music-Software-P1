using MusicSoftware.Audio.Music;

namespace MusicSoftware.Audio.Tests;

/// <summary>コード（和音）の共通部品のテスト。</summary>
public class ChordTests
{
    // ---- コード表 ----

    [Fact]
    public void コード表_記号と別名は重複しない_ルートから昇順()
    {
        Assert.Equal(22, ChordTypes.All.Count);
        string[] aliases = ChordTypes.All.SelectMany(t => t.Aliases).ToArray();
        Assert.Equal(aliases.Length, aliases.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ChordTypes.All, t =>
        {
            Assert.Equal(0, t.Intervals[0]);
            Assert.Equal(t.Intervals.OrderBy(i => i), t.Intervals);
            Assert.Contains(t.Symbol, t.Aliases);
            Assert.False(string.IsNullOrEmpty(t.DisplayName));
        });
    }

    [Fact]
    public void コード表_音名ビット()
    {
        Assert.Equal((1 << 0) | (1 << 4) | (1 << 7), ChordTypes.Major.PitchClassMask);
        Assert.Equal((1 << 0) | (1 << 2) | (1 << 4) | (1 << 7), ChordTypes.Add9.PitchClassMask);   // 14 → 2
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("maj7", "M7")]
    [InlineData("Δ", "M7")]
    [InlineData("ø", "m7-5")]
    [InlineData("+", "aug")]
    [InlineData("sus", "sus4")]
    public void コード表_記号から探す(string symbol, string expected)
    {
        Assert.Equal(expected, ChordTypes.FindBySymbol(symbol)!.Symbol);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("xyz")]
    [InlineData("MAJ7")]
    public void コード表_ない記号はnull(string? symbol)
    {
        Assert.Null(ChordTypes.FindBySymbol(symbol));
    }

    // ---- 解析 ----

    [Theory]
    [InlineData("C", 0, "", null, "C")]
    [InlineData("Am7", 9, "m7", null, "Am7")]
    [InlineData("  F#m7-5 ", 6, "m7-5", null, "F#m7-5")]
    [InlineData("F♯m7b5", 6, "m7-5", null, "F#m7-5")]
    [InlineData("Bb", 10, "", null, "A#")]
    [InlineData("B♭maj7", 10, "M7", null, "A#M7")]
    [InlineData("Cb", 11, "", null, "B")]
    [InlineData("E#", 5, "", null, "F")]
    [InlineData("g7", 7, "7", null, "G7")]
    [InlineData("C/E", 0, "", 4, "C/E")]
    [InlineData("Am7/G", 9, "m7", 7, "Am7/G")]
    [InlineData("D/Bb", 2, "", 10, "D/A#")]
    [InlineData("D/F#", 2, "", 6, "D/F#")]
    [InlineData("C/C", 0, "", null, "C")]
    [InlineData("Cm(maj7)", 0, "mM7", null, "CmM7")]
    [InlineData("C7sus4", 0, "7sus4", null, "C7sus4")]
    public void 解析_読める(string text, int root, string symbol, int? bass, string name)
    {
        Assert.True(ChordSymbol.TryParse(text, out ChordSymbol? chord));
        Assert.Equal(root, chord.Root);
        Assert.Equal(symbol, chord.Type.Symbol);
        Assert.Equal(bass, chord.Bass);
        Assert.Equal(name, chord.Name);
        Assert.Equal(chord, ChordSymbol.Parse(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("H")]
    [InlineData("Cxyz")]
    [InlineData("C/")]
    [InlineData("C/H")]
    [InlineData("C/E7")]
    [InlineData("/E")]
    [InlineData("Cm//E")]
    public void 解析_読めない(string? text)
    {
        Assert.False(ChordSymbol.TryParse(text, out ChordSymbol? chord));
        Assert.Null(chord);
        Assert.Throws<FormatException>(() => ChordSymbol.Parse(text));
    }

    [Fact]
    public void 音名の読み取り_位置の指定()
    {
        Assert.Equal(3, ChordParser.ReadNoteName("xC#", 1, out int pc));
        Assert.Equal(1, pc);
        Assert.Equal(-1, ChordParser.ReadNoteName("C", 1, out _));
        Assert.Equal(1, ChordParser.ReadNoteName("C", 0, out pc));   // 末尾（変化記号なし）
        Assert.Equal(0, pc);
    }

    // ---- ChordSymbol ----

    [Fact]
    public void 作成_範囲外の音名は12で割った余り_nullの種類は例外()
    {
        var chord = new ChordSymbol(-3, ChordTypes.Minor, 16);
        Assert.Equal(9, chord.Root);
        Assert.Equal(4, chord.Bass);
        Assert.Equal("Am/E", chord.ToString());
        Assert.Equal("Am/E", chord.GetName(useFlats: true));
        Assert.Throws<ArgumentNullException>(() => new ChordSymbol(0, null!));
    }

    [Fact]
    public void コード名_フラット表記()
    {
        var chord = new ChordSymbol(10, ChordTypes.Seventh, 3);
        Assert.Equal("A#7/D#", chord.GetName(useFlats: false));
        Assert.Equal("Bb7/Eb", chord.GetName(useFlats: true));
    }

    [Fact]
    public void 構成音の音名()
    {
        Assert.Equal(new[] { 9, 0, 4, 7 }, ChordSymbol.Parse("Am7").PitchClasses);
        Assert.Equal(new[] { 0, 4, 7, 2 }, ChordSymbol.Parse("Cadd9").PitchClasses);
    }

    [Fact]
    public void ノート番号_ルートの位置から積む()
    {
        Assert.Equal(new[] { 60, 64, 67 }, ChordSymbol.Parse("C").GetNotes(60));
        Assert.Equal(new[] { 57, 60, 64, 67 }, ChordSymbol.Parse("Am7").GetNotes(57));
        Assert.Equal(new[] { 60, 64, 67, 74 }, ChordSymbol.Parse("Cadd9").GetNotes(60));
    }

    [Fact]
    public void ノート番号_分数コードはベースをルートの下に置く()
    {
        Assert.Equal(new[] { 52, 60, 64, 67 }, ChordSymbol.Parse("C/E").GetNotes(60));
        Assert.Equal(new[] { 59, 60, 64, 67 }, ChordSymbol.Parse("C/B").GetNotes(60));
        Assert.Equal(new[] { 55, 57, 60, 64, 67 }, ChordSymbol.Parse("Am7/G").GetNotes(57));
    }

    [Fact]
    public void ノート番号_範囲外の音は除く()
    {
        Assert.Equal(new[] { 124 }, ChordSymbol.Parse("E").GetNotes(124));          // 128・131 は範囲外
        Assert.Equal(new[] { 0, 4, 7 }, ChordSymbol.Parse("C/A").GetNotes(0));     // ベース -3 は範囲外
    }

    // ---- 判定 ----

    [Theory]
    [InlineData(new[] { 60, 64, 67 }, "C")]
    [InlineData(new[] { 57, 60, 64 }, "Am")]
    [InlineData(new[] { 52, 60, 64, 67 }, "C/E")]
    [InlineData(new[] { 57, 60, 64, 67 }, "Am7")]          // C6 と同じ音：ベースがルートの Am7
    [InlineData(new[] { 60, 64, 67, 69 }, "C6")]           // Am7 と同じ音：ベースがルートの C6
    [InlineData(new[] { 62, 66, 69, 72 }, "D7")]
    [InlineData(new[] { 60, 63, 66, 69 }, "Cdim7")]        // 対称形：ベースがルート
    [InlineData(new[] { 48, 55, 60 }, "C5")]
    [InlineData(new[] { 60, 62, 64, 67, 71 }, "CM9")]
    public void 判定_ちょうど一致(int[] notes, string expected)
    {
        Assert.Equal(expected, ChordIdentifier.Identify(notes)!.Name);
    }

    [Fact]
    public void 判定_余分な音があっても構成音の多いものを選ぶ()
    {
        // C E G B♭ に F#（余分）→ C7（4音）が C（3音）より優先
        Assert.Equal("C7/F#", ChordIdentifier.Identify(new[] { 54, 60, 64, 67, 70 })!.Name);
    }

    [Fact]
    public void 判定_ルートがベースと違う候補しかないときはコード表で先のもの()
    {
        // ベースなしの C E G A → C6 と Am7 は同点。コード表で先（m7 が 6 より先）
        Assert.Equal("Am7", ChordIdentifier.IdentifyPitchClasses(new[] { 0, 4, 7, 9 })!.Name);
        // ベースなしの Cdim7 系 → 同じ種類はルートの低いものを選ぶ
        Assert.Equal("Cdim7", ChordIdentifier.IdentifyPitchClasses(new[] { 3, 6, 9, 0 })!.Name);
    }

    [Fact]
    public void 判定_音名は12で割った余りにする_ベース指定()
    {
        Assert.Equal("G/B", ChordIdentifier.IdentifyPitchClasses(new[] { 19, 23, 26 }, 11)!.Name);
        Assert.Equal("G", ChordIdentifier.IdentifyPitchClasses(new[] { -5, 11, 2 }, -5)!.Name);
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 60 })]
    [InlineData(new[] { 60, 72 })]
    [InlineData(new[] { 60, 61 })]
    public void 判定_できない(int[] notes)
    {
        Assert.Null(ChordIdentifier.Identify(notes));
    }

    [Fact]
    public void 判定_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ChordIdentifier.Identify(null!));
        Assert.Throws<ArgumentNullException>(() => ChordIdentifier.IdentifyPitchClasses(null!));
    }

    [Fact]
    public void ビットの回転()
    {
        Assert.Equal(ChordTypes.Major.PitchClassMask, ChordIdentifier.Rotate(ChordTypes.Major.PitchClassMask, 0));
        Assert.Equal((1 << 11) | (1 << 3) | (1 << 6), ChordIdentifier.Rotate(ChordTypes.Major.PitchClassMask, 11));
    }
}
