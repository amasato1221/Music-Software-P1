using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>チューニング・弦とフレットの割り当て・コードの押さえ方・音名・音符の長さのテスト。</summary>
public class NotationBasicsTests
{
    private static readonly int[] Standard = { 64, 59, 55, 50, 45, 40 };

    // ---- チューニング ----

    [Theory]
    [InlineData("E4", 64)]
    [InlineData("c#3", 49)]
    [InlineData("Bb2", 46)]
    [InlineData("B♭2", 46)]
    [InlineData("Ｆ＃３", 54)]
    [InlineData("C-1", 0)]
    [InlineData("G9", 127)]
    [InlineData("Cb4", 59)]
    public void 音名_読める(string text, int expected) => Assert.Equal(expected, TabTunings.ParseNoteName(text));

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("H4")]
    [InlineData("E")]
    [InlineData("E10")]
    [InlineData("C-2")]
    [InlineData("G#9")]
    [InlineData("Cb-1")]
    [InlineData("E#x")]
    public void 音名_読めない(string? text) => Assert.Null(TabTunings.ParseNoteName(text));

    [Fact]
    public void チューニング_読み書き()
    {
        Assert.Equal("E4 B3 G3 D3 A2 E2", TabTunings.Format(Standard));
        Assert.Equal(Standard, TabTunings.Parse(" E4  B3 G3 D3 A2 E2 "));
        Assert.Null(TabTunings.Parse(null));
        Assert.Null(TabTunings.Parse(""));
        Assert.Null(TabTunings.Parse("E4 B3 X3 D3"));
        Assert.Null(TabTunings.Parse("E4 B3 G3"));
        Assert.Null(TabTunings.Parse("E4 E4 E4 E4 E4 E4 E4 E4 E4"));
        Assert.Throws<ArgumentNullException>(() => TabTunings.Format(null!));
    }

    [Fact]
    public void チューニング_妥当性()
    {
        Assert.True(TabTunings.IsValid(new[] { 1, 2, 3, 4 }));
        Assert.False(TabTunings.IsValid(null));
        Assert.False(TabTunings.IsValid(new[] { 1, 2, 3 }));
        Assert.False(TabTunings.IsValid(new int[9]));
        Assert.False(TabTunings.IsValid(new[] { 1, 2, 3, 128 }));
        Assert.False(TabTunings.IsValid(new[] { -1, 2, 3, 4 }));
    }

    [Fact]
    public void プリセット_探せる_すべて妥当()
    {
        Assert.Same(TabTunings.GuitarStandard, TabTunings.Find("ギター 標準"));
        Assert.Null(TabTunings.Find("なし"));
        Assert.Same(TabTunings.GuitarStandard, TabTunings.FindByNotes(Standard));
        Assert.Null(TabTunings.FindByNotes(new[] { 1, 2, 3, 4 }));
        Assert.Throws<ArgumentNullException>(() => TabTunings.FindByNotes(null!));
        Assert.All(TabTunings.Presets, p => Assert.True(TabTunings.IsValid(p.OpenNotes)));
        Assert.Equal("ギター 標準", TabTunings.GuitarStandard.ToString());
    }

    // ---- 弦とフレット ----

    [Fact]
    public void フレット_範囲()
    {
        Assert.Equal(0, FretAssigner.FretOn(64, Standard, 1));
        Assert.Equal(5, FretAssigner.FretOn(64, Standard, 2));
        Assert.Null(FretAssigner.FretOn(63, Standard, 1));
        Assert.Null(FretAssigner.FretOn(64 + 25, Standard, 1));
        Assert.Null(FretAssigner.FretOn(64, Standard, 0));
        Assert.Null(FretAssigner.FretOn(64, Standard, 7));
        Assert.Throws<ArgumentNullException>(() => FretAssigner.FretOn(64, null!, 1));
    }

    [Fact]
    public void 割り当て_単音は低いフレット_和音は別の弦()
    {
        var e = new NoteEvent(0, 480, 40, 100);
        var cMajor = new[] { new NoteEvent(480, 480, 48, 100), new NoteEvent(480, 480, 52, 100), new NoteEvent(480, 480, 55, 100), new NoteEvent(480, 480, 60, 100), new NoteEvent(480, 480, 64, 100) };
        var result = FretAssigner.Assign(cMajor.Prepend(e), Standard);
        Assert.Equal(new FretPosition(6, 0), result[e]);
        Assert.Equal(5, cMajor.Select(n => result[n].StringNumber).Distinct().Count());

        // C のオープンコード（x32010）になる
        Assert.Equal(new FretPosition(5, 3), result[cMajor[0]]);
        Assert.Equal(new FretPosition(4, 2), result[cMajor[1]]);
        Assert.Equal(new FretPosition(3, 0), result[cMajor[2]]);
        Assert.Equal(new FretPosition(2, 1), result[cMajor[3]]);
        Assert.Equal(new FretPosition(1, 0), result[cMajor[4]]);
    }

    [Fact]
    public void 割り当て_弾けない音と弦より多い音は入らない()
    {
        var low = new NoteEvent(0, 480, 20, 100);
        var high = new NoteEvent(0, 480, 120, 100);
        var many = Enumerable.Range(0, 7).Select(i => new NoteEvent(480, 480, 60 + i, 100)).ToList();
        var result = FretAssigner.Assign(many.Append(low).Append(high), Standard);
        Assert.False(result.ContainsKey(low));
        Assert.False(result.ContainsKey(high));
        Assert.Equal(6, many.Count(result.ContainsKey));
    }

    [Fact]
    public void 割り当て_弦の指定を優先_ぶつかれば別の弦()
    {
        var a = new NoteEvent(0, 480, 64, 100) { TabString = 2 };
        var result = FretAssigner.Assign(new[] { a }, Standard);
        Assert.Equal(new FretPosition(2, 5), result[a]);

        // 指定の弦で弾けない（E4 は 6弦 24 フレット＝64 まで… 5弦以上は届かないので）→ 自動
        var b = new NoteEvent(0, 480, 41, 100) { TabString = 1 };
        Assert.Equal(new FretPosition(6, 1), FretAssigner.Assign(new[] { b }, Standard)[b]);

        // 2つの音が同じ弦を指定 → 1つは別の弦
        var c = new NoteEvent(0, 480, 60, 100) { TabString = 3 };
        var d = new NoteEvent(0, 480, 62, 100) { TabString = 3 };
        var both = FretAssigner.Assign(new[] { c, d }, Standard);
        Assert.NotEqual(both[c].StringNumber, both[d].StringNumber);
        Assert.Contains(3, new[] { both[c].StringNumber, both[d].StringNumber });
    }

    [Fact]
    public void 割り当て_手の位置に近いほうを選ぶ_位置の関数()
    {
        // 7フレット付近で弾いたあとの A4(69) は 1弦5フレットより 2弦10フレット… ではなく手の移動と押さえる幅で決まる
        var first = new NoteEvent(0, 240, 66, 100) { TabString = 3 }; // 3弦11フレット
        var second = new NoteEvent(240, 240, 69, 100);
        var result = FretAssigner.Assign(new[] { first, second }, Standard, n => n.StartTick / 480);
        Assert.Equal(new FretPosition(3, 11), result[first]);

        // 位置の関数で同じ時刻にまとめたので、別の弦になる
        Assert.NotEqual(3, result[second].StringNumber);

        var sequential = FretAssigner.Assign(new[] { first, second }, Standard);
        Assert.Equal(new FretPosition(2, 10), sequential[second]);
        Assert.Throws<ArgumentNullException>(() => FretAssigner.Assign(null!, Standard));
        Assert.Throws<ArgumentNullException>(() => FretAssigner.Assign(Array.Empty<NoteEvent>(), null!));
    }

    [Fact]
    public void 割り当てのコスト_条件の組み合わせ()
    {
        var none = Array.Empty<int?>();

        // 割り当てなし・開放だけ・手の位置なし
        Assert.Equal(1000, FretAssigner.Cost(new FretPosition?[] { null }, new int?[] { null }, null));
        Assert.Equal(0, FretAssigner.Cost(new FretPosition?[] { new FretPosition(1, 0) }, new int?[] { null }, 3));

        // 押さえる幅と手の位置
        double cost = FretAssigner.Cost(new FretPosition?[] { new FretPosition(1, 2), new FretPosition(2, 4) }, new int?[] { null, null }, 1);
        Assert.Equal((2 * 2.0) + (6 * 0.05) + 2, cost, 6);

        // 指定の弦を使わない
        Assert.Equal(500 + 0.05, FretAssigner.Cost(new FretPosition?[] { new FretPosition(2, 1) }, new int?[] { 1 }, null), 6);
        Assert.Equal(0.05, FretAssigner.Cost(new FretPosition?[] { new FretPosition(1, 1) }, new int?[] { 1 }, null), 6);
        Assert.Equal(1000, FretAssigner.Cost(new FretPosition?[] { null }, new int?[] { 1 }, null), 6);
        Assert.Empty(none);
    }

    // ---- コードの押さえ方 ----

    [Theory]
    [InlineData("C", "x32010")]
    [InlineData("G7", "320001")]
    [InlineData("F", "133211")]
    public void 押さえ方_標準チューニングは定番フォーム(string name, string expected)
    {
        ChordShape shape = ChordShapeFinder.Find(ChordSymbol.Parse(name), Standard)!;
        Assert.Equal(expected, shape.ToText());
    }

    [Fact]
    public void 押さえ方_定番フォームはすべて正しい()
    {
        foreach (string name in new[] { "C", "D", "E", "F", "G", "A", "Am", "Dm", "Em", "C7", "D7", "E7", "G7", "A7", "B7", "Am7", "Dm7", "Em7", "CM7", "FM7" })
        {
            ChordSymbol chord = ChordSymbol.Parse(name);
            Assert.True(ChordShapeFinder.Matches(ChordShapeFinder.Find(chord, Standard)!, chord, Standard), name);
        }
    }

    [Theory]
    [InlineData("Bm", new[] { 64, 59, 55, 50, 45, 40 })]
    [InlineData("C#m7", new[] { 64, 59, 55, 50, 45, 40 })]
    [InlineData("D/F#", new[] { 64, 59, 55, 50, 45, 40 })]
    [InlineData("G", new[] { 62, 59, 55, 50, 43, 38 })]
    [InlineData("E", new[] { 43, 38, 33, 28 })]
    [InlineData("C", new[] { 69, 64, 60, 67 })]
    [InlineData("Am", new[] { 64, 59, 55, 50, 45, 40, 35 })]
    [InlineData("G9", new[] { 64, 59, 55, 50, 45, 40 })]
    [InlineData("Bm7-5", new[] { 64, 59, 55, 50, 45, 40 })]
    [InlineData("A5", new[] { 64, 59, 55, 50, 45, 40, 35, 30 })]
    public void 押さえ方_探して見つかる_正しい(string name, int[] tuning)
    {
        ChordSymbol chord = ChordSymbol.Parse(name);
        ChordShape? shape = ChordShapeFinder.Find(chord, tuning);
        Assert.NotNull(shape);
        Assert.True(ChordShapeFinder.Matches(shape, chord, tuning), shape.ToText());
        Assert.True(ChordShapeFinder.CountFingers(shape.Frets) <= ChordShapeFinder.MaxFingers);
    }

    [Fact]
    public void 押さえ方_見つからない()
    {
        // フレットの範囲が狭すぎる（窓が作れない）
        Assert.Null(ChordShapeFinder.Find(ChordSymbol.Parse("Bm"), Standard, maxFret: 2));
    }

    [Fact]
    public void 押さえ方_引数()
    {
        Assert.Throws<ArgumentNullException>(() => ChordShapeFinder.Find(null!, Standard));
        Assert.Throws<ArgumentNullException>(() => ChordShapeFinder.Find(ChordSymbol.Parse("C"), null!));
        var shape = new ChordShape(new[] { 0, 1, 0, 2, 3, -1 });
        Assert.Throws<ArgumentNullException>(() => ChordShapeFinder.Matches(null!, ChordSymbol.Parse("C"), Standard));
        Assert.Throws<ArgumentNullException>(() => ChordShapeFinder.Matches(shape, null!, Standard));
        Assert.Throws<ArgumentNullException>(() => ChordShapeFinder.Matches(shape, ChordSymbol.Parse("C"), null!));
    }

    [Fact]
    public void 押さえ方の判定_条件ごと()
    {
        ChordSymbol c = ChordSymbol.Parse("C");
        Assert.True(ChordShapeFinder.Matches(new ChordShape(new[] { 0, 1, 0, 2, 3, -1 }), c, Standard));

        // 弦の数が違う
        Assert.False(ChordShapeFinder.Matches(new ChordShape(new[] { 0, 1, 0 }), c, Standard));

        // 何も鳴らさない
        Assert.False(ChordShapeFinder.Matches(new ChordShape(new[] { -1, -1, -1, -1, -1, -1 }), c, Standard));

        // ほかの音が入る（1弦2フレット＝F#）
        Assert.False(ChordShapeFinder.Matches(new ChordShape(new[] { 2, 1, 0, 2, 3, -1 }), c, Standard));

        // 構成音が足りない（E がない）
        Assert.False(ChordShapeFinder.Matches(new ChordShape(new[] { -1, 1, 0, -1, 3, -1 }), c, Standard));

        // いちばん低い音がルートでない（6弦開放 E）
        Assert.False(ChordShapeFinder.Matches(new ChordShape(new[] { 0, 1, 0, 2, 3, 0 }), c, Standard));
    }

    [Fact]
    public void 押さえ方_基準フレット_表記_指の数()
    {
        Assert.Equal(1, new ChordShape(new[] { -1, -1, -1 }).BaseFret);
        Assert.Equal(1, new ChordShape(new[] { 0, 4, 2 }).BaseFret);
        Assert.Equal(5, new ChordShape(new[] { 5, 7, 6 }).BaseFret);
        Assert.Equal("x(10)5", new ChordShape(new[] { 5, 10, -1 }).ToText());
        Assert.Equal(0, ChordShapeFinder.CountFingers(new[] { 0, -1, 0 }));
        Assert.Equal(4, ChordShapeFinder.CountFingers(new[] { 1, 1, 2, 3, 3, 1 }));
        Assert.Equal(3, ChordShapeFinder.CountFingers(new[] { 0, 1, 2, 3, -1 }));
    }

    // ---- 調号と音名 ----

    [Theory]
    [InlineData(0, "メジャー", 0)]
    [InlineData(7, "メジャー", 1)]
    [InlineData(5, "メジャー", -1)]
    [InlineData(6, "メジャー", 6)]
    [InlineData(1, "メジャー", -5)]
    [InlineData(9, "マイナー", 0)]
    [InlineData(5, "マイナー", -4)]
    [InlineData(4, "ブルース", 1)]
    [InlineData(2, "メジャーペンタトニック", 2)]
    public void 調号(int root, string scale, int expected) =>
        Assert.Equal(expected, KeySignature.FifthsFor(root, Scales.Find(scale)!));

    [Fact]
    public void 調号_短調の判定と幹音の変化()
    {
        Assert.True(KeySignature.IsMinor(Scales.HarmonicMinor));
        Assert.False(KeySignature.IsMinor(Scales.Major));
        Assert.Throws<ArgumentNullException>(() => KeySignature.IsMinor(null!));
        Assert.Equal(1, KeySignature.AlterOf(3, 1));
        Assert.Equal(0, KeySignature.AlterOf(0, 1));
        Assert.Equal(-1, KeySignature.AlterOf(6, -1));
        Assert.Equal(0, KeySignature.AlterOf(2, -1));
        Assert.Equal(0, KeySignature.AlterOf(3, 0));
        Assert.Equal(new[] { 3, 0 }, KeySignature.SignatureSteps(2));
        Assert.Equal(new[] { 6, 2, 5 }, KeySignature.SignatureSteps(-3));
        Assert.Equal(11, KeySignature.NaturalPitch(-1));
    }

    [Theory]
    [InlineData(60, 0, 0, 0, 4)]
    [InlineData(61, 0, 0, 1, 4)]
    [InlineData(61, -1, 1, -1, 4)]
    [InlineData(66, 1, 3, 1, 4)]
    [InlineData(65, 6, 2, 1, 4)]
    [InlineData(65, 1, 3, 0, 4)]
    [InlineData(60, 7, 6, 1, 3)]
    [InlineData(59, -7, 0, -1, 4)]
    [InlineData(70, -2, 6, -1, 4)]
    [InlineData(71, -2, 6, 0, 4)]
    public void 音名_調に合わせる(int note, int fifths, int step, int alter, int octave)
    {
        SpelledPitch p = PitchSpeller.Spell(note, fifths);
        Assert.Equal(new SpelledPitch(step, alter, octave), p);
        Assert.Equal(note, p.Midi);
    }

    [Fact]
    public void 段からノート番号()
    {
        Assert.Equal(64, PitchSpeller.ToMidi(30, 0));
        Assert.Equal(66, PitchSpeller.ToMidi(31, 1));
        Assert.Equal(70, PitchSpeller.ToMidi(34, -1));
        Assert.Equal(11, PitchSpeller.ToMidi(-1, 0));
        Assert.Equal(30, new SpelledPitch(2, 0, 4).Diatonic);
    }

    // ---- 音符の長さ ----

    [Fact]
    public void 長さ_分け方()
    {
        Assert.Equal(new[] { "全音符" }, NoteDurations.Split(1920).Select(d => d.Label));
        Assert.Equal(new[] { "付点4分" }, NoteDurations.Split(720).Select(d => d.Label));
        Assert.Equal(new[] { "2分", "16分" }, NoteDurations.Split(1080).Select(d => d.Label));
        Assert.Equal(new[] { "全音符", "全音符", "32分" }, NoteDurations.Split(3900).Select(d => d.Label));
        Assert.Empty(NoteDurations.Split(59));
        Assert.Empty(NoteDurations.Split(0));
        Assert.Equal(60, NoteDurations.MinTicks);
        Assert.Equal(480, NoteDurations.Quarter.Ticks);
        Assert.Equal(1440, NoteDurations.All[1].Ticks);
        Assert.Equal("4分", NoteDurations.Quarter.ToString());
    }
}
