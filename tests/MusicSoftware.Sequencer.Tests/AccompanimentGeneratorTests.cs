using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Accompaniment;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>自動伴奏（選択肢・共通部品・ドラム・ベース・鍵盤・シンセ）のテスト。</summary>
public class AccompanimentGeneratorTests
{
    private const long Beat = 480;
    private const long Bar = 1920;
    private const double Simple = 0;
    private const double Normal = 0.5;
    private const double Busy = 1;

    private static readonly AccompanimentGenre[] AllGenres = Enum.GetValues<AccompanimentGenre>();

    private static ChordRegion R(long start, long length, string name) => new(start, length, name);

    private static AccompanimentSettings S(SessionPart part, AccompanimentGenre genre, int style, double intensity, int seed = 0, double loudness = 0.5) =>
        new() { Part = part, Genre = genre, Style = style, Intensity = intensity, Seed = seed, Loudness = loudness };

    private static IReadOnlyList<NoteEvent> Gen(AccompanimentSettings s, IReadOnlyList<ChordRegion> chords, int numerator = 4) =>
        AccompanimentGenerator.Generate(s, chords, numerator, Beat);

    private static IReadOnlyList<NoteEvent> Gen(SessionPart part, AccompanimentGenre genre, int style, double intensity, params ChordRegion[] chords) =>
        Gen(S(part, genre, style, intensity), chords);

    private static long[] Starts(IEnumerable<NoteEvent> notes, int note) => notes.Where(n => n.Note == note).Select(n => n.StartTick).ToArray();

    private static Performance P(AccompanimentSettings s, int numerator = 4, long beat = Beat, params (long Start, long End, string Name)[] chords) =>
        new(s, chords.Select(c => new PlacedChord(c.Start, c.End, ChordSymbol.Parse(c.Name))).ToArray(), numerator, beat);

    // ───── 選択肢 ─────

    [Fact]
    public void 選択肢_演奏者とジャンルとスタイル()
    {
        Assert.Equal(new[] { "ドラム", "ベース", "鍵盤", "シンセ" }, AccompanimentCatalog.Parts.Select(p => p.Value));
        Assert.Equal(new[] { "ポップ", "ロック", "バラード", "ファンク", "EDM" }, AccompanimentCatalog.Genres.Select(g => g.Value));
        foreach (SessionPart part in Enum.GetValues<SessionPart>())
        {
            Assert.Equal(AccompanimentCatalog.StyleCount, AccompanimentCatalog.Styles(part).Count);
        }

        Assert.Equal("4つ打ち", AccompanimentCatalog.Styles(SessionPart.Drums)[2]);
        Assert.Equal("動きのあるライン", AccompanimentCatalog.Styles(SessionPart.Bass)[2]);
        Assert.Equal("アルペジオ", AccompanimentCatalog.Styles(SessionPart.Keys)[2]);
        Assert.Equal("パッド", AccompanimentCatalog.Styles(SessionPart.Synth)[0]);
        Assert.Equal("ベース", AccompanimentCatalog.PartName(SessionPart.Bass));
        Assert.Equal("EDM", AccompanimentCatalog.GenreName(AccompanimentGenre.Edm));
    }

    [Theory]
    [InlineData(SessionPart.Bass, 0, "シンセベース")]
    [InlineData(SessionPart.Keys, 0, "オルガン")]
    [InlineData(SessionPart.Keys, 2, "プラック")]
    [InlineData(SessionPart.Synth, 0, "パッド")]
    [InlineData(SessionPart.Synth, 1, "シンセブラス")]
    [InlineData(SessionPart.Synth, 2, "シンセベース")]
    public void 選択肢_トラックの音色(SessionPart part, int style, string? expected) =>
        Assert.Equal(expected, AccompanimentCatalog.DefaultPreset(part, style));

    [Fact]
    public void 選択肢_ドラムの音色は内蔵キット() =>
        Assert.Equal(MusicSoftware.Sequencer.Drums.DrumLibrary.DefaultKitPreset, AccompanimentCatalog.DefaultPreset(SessionPart.Drums, 0));

    [Fact]
    public void 選択肢_トラック名と設定の正規化()
    {
        Assert.Equal("伴奏：ベース（ロック）", AccompanimentCatalog.TrackName(S(SessionPart.Bass, AccompanimentGenre.Rock, 0, 0)));
        Assert.Throws<ArgumentNullException>(() => AccompanimentCatalog.TrackName(null!));
        Assert.Throws<ArgumentNullException>(() => AccompanimentCatalog.Normalize(null!));

        var bad = new AccompanimentSettings { Part = (SessionPart)9, Genre = (AccompanimentGenre)9, Style = -1, Intensity = double.NaN, Loudness = double.PositiveInfinity };
        AccompanimentSettings n = AccompanimentCatalog.Normalize(bad);
        Assert.Equal((SessionPart.Drums, AccompanimentGenre.Pop, 0, 0.5, 0.5), (n.Part, n.Genre, n.Style, n.Intensity, n.Loudness));
        Assert.Equal((SessionPart)9, bad.Part);

        AccompanimentSettings ok = AccompanimentCatalog.Normalize(S(SessionPart.Synth, AccompanimentGenre.Edm, 2, 0.7, 3, 0.2));
        Assert.Equal((SessionPart.Synth, AccompanimentGenre.Edm, 2, 0.7, 0.2, 3), (ok.Part, ok.Genre, ok.Style, ok.Intensity, ok.Loudness, ok.Seed));
    }

    // ───── 共通部品 ─────

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.33, 0)]
    [InlineData(0.34, 1)]
    [InlineData(0.66, 1)]
    [InlineData(0.67, 2)]
    [InlineData(1.0, 2)]
    public void 激しさの段階(double intensity, int level) => Assert.Equal(level, AccompanimentGenerator.Level(intensity));

    [Theory]
    [InlineData(100, 0.0, 50)]
    [InlineData(100, 1.0, 120)]
    [InlineData(127, 1.0, 127)]
    [InlineData(1, 0.0, 1)]
    public void 強さ(int baseVelocity, double loudness, int expected) =>
        Assert.Equal(expected, AccompanimentGenerator.Velocity(baseVelocity, loudness));

    [Fact]
    public void 音の長さの割合()
    {
        Assert.Equal(new[] { 0.85, 0.9, 1.0, 0.5, 0.45 }, AllGenres.Select(AccompanimentGenerator.Gate));
        Assert.Equal(1, AccompanimentGenerator.Scale(1, 0.1));
        Assert.Equal(48, AccompanimentGenerator.Scale(100, 0.485));
    }

    [Fact]
    public void 和音の並び_平均がいちばん近い転回形()
    {
        // C：E G C（平均 67.7）が 66 にいちばん近い
        Assert.Equal(new[] { 64, 67, 72 }, AccompanimentGenerator.Voice(ChordSymbol.Parse("C"), 66, 55, 79));

        // 9th は先の4音だけ
        Assert.Equal(4, AccompanimentGenerator.Voice(ChordSymbol.Parse("C9"), 66, 55, 79).Length);

        // 収まらなければ基本形
        Assert.Equal(new[] { 60, 64, 67 }, AccompanimentGenerator.Voice(ChordSymbol.Parse("C"), 60, 60, 61));
    }

    [Fact]
    public void ベースの音域と5度と3度()
    {
        Assert.Equal(28, AccompanimentGenerator.BassNote(4));
        Assert.Equal(39, AccompanimentGenerator.BassNote(3));
        Assert.Equal(36, AccompanimentGenerator.BassNote(0));
        Assert.Equal(7, AccompanimentGenerator.FifthInterval(ChordSymbol.Parse("C")));
        Assert.Equal(6, AccompanimentGenerator.FifthInterval(ChordSymbol.Parse("Cdim")));
        Assert.Equal(8, AccompanimentGenerator.FifthInterval(ChordSymbol.Parse("Caug")));
        var single = new ChordSymbol(0, new ChordType("x", "テスト", new[] { 0 }, Array.Empty<string>()));
        Assert.Equal(7, AccompanimentGenerator.FifthInterval(single));
        Assert.Equal(4, AccompanimentGenerator.ThirdInterval(single));
        Assert.Equal(3, AccompanimentGenerator.ThirdInterval(ChordSymbol.Parse("Am")));
    }

    [Fact]
    public void 共通_切り捨てと位置()
    {
        Assert.Equal(-480, Performance.FloorTo(-1, 480));
        Assert.Equal(-480, Performance.FloorTo(-480, 480));
        Assert.Equal(0, Performance.FloorTo(479, 480));
        Assert.Equal(480, Performance.FloorTo(480, 480));

        Performance p = P(S(SessionPart.Bass, 0, 0, 0), 4, Beat, (100, 1100, "C"));
        PlacedChord c = p.Chords[0];
        Assert.Equal(new long[] { 100, 480, 960 }, p.Positions(c, Beat));
        Assert.Equal(new long[] { 240, 720 }, p.Positions(c, Beat, 240, includeStart: false));
        Assert.Equal(new long[] { 100, 240, 720 }, p.Positions(c, Beat, 240));
    }

    [Fact]
    public void 共通_書き込みはコードの範囲だけ()
    {
        Performance p = P(S(SessionPart.Bass, 0, 0, 0), 4, Beat, (0, 480, "C"), (960, 1440, "F"));
        Assert.True(p.Add(400, 480, 60, 100));
        Assert.False(p.Add(500, 10, 60, 100));
        Assert.False(p.Add(0, 10, 128, 100));
        Assert.True(p.Add(960, 0, 61, 100));
        NoteEvent[] notes = p.Notes.ToArray();
        Assert.Equal(80, notes[0].LengthTicks);
        Assert.Equal(1, notes[1].LengthTicks);
        Assert.Null(p.NextChord(p.Chords[0]));
        Assert.Equal(0, p.SpanStart);
        Assert.Equal(1440, p.SpanEnd);
        Assert.Equal(new long[] { 0 }, p.BarStarts());
    }

    [Fact]
    public void 共通_短い拍でも8分と16分は1以上()
    {
        Performance p = P(S(SessionPart.Bass, 0, 0, 0), 3, 4, (0, 12, "C"));
        Assert.Equal((2L, 1L, 12L), (p.Eighth, p.Sixteenth, p.Bar));
    }

    // ───── 入口 ─────

    [Fact]
    public void 入口_引数の確認とコードがないとき()
    {
        var chords = new[] { R(0, Bar, "C") };
        AccompanimentSettings s = S(SessionPart.Drums, 0, 0, 0);
        Assert.Throws<ArgumentNullException>(() => AccompanimentGenerator.Generate(null!, chords, 4, Beat));
        Assert.Throws<ArgumentNullException>(() => AccompanimentGenerator.Generate(s, null!, 4, Beat));
        Assert.Throws<ArgumentOutOfRangeException>(() => AccompanimentGenerator.Generate(s, chords, 0, Beat));
        Assert.Throws<ArgumentOutOfRangeException>(() => AccompanimentGenerator.Generate(s, chords, 4, 3));
        Assert.Empty(Gen(s, Array.Empty<ChordRegion>()));
        Assert.Empty(Gen(s, new[] { R(0, 0, "C"), R(0, 100, "読めない") }));
    }

    [Fact]
    public void 入口_すべての組み合わせでコードの範囲内に有効なノート()
    {
        // 途中から始まるコード・間の空き・小節をまたぐコードを含む
        var chords = new[] { R(960, Bar, "C"), R(960 + Bar, 960, "Am7"), R(4 * Bar, 2 * Bar, "F/A"), R(6 * Bar, Bar + 480, "G7") };
        foreach (SessionPart part in Enum.GetValues<SessionPart>())
        {
            foreach (AccompanimentGenre genre in AllGenres)
            {
                for (int style = 0; style < AccompanimentCatalog.StyleCount; style++)
                {
                    foreach (double intensity in new[] { Simple, Normal, Busy })
                    {
                        IReadOnlyList<NoteEvent> notes = Gen(S(part, genre, style, intensity, seed: 7), chords);
                        string label = $"{part}/{genre}/{style}/{intensity}";
                        Assert.True(notes.Count > 0, label);
                        foreach (NoteEvent n in notes)
                        {
                            ChordRegion? region = chords.FirstOrDefault(r => r.StartTick <= n.StartTick && n.StartTick < r.EndTick);
                            Assert.True(region is not null, label);
                            Assert.True(n.EndTick <= region!.EndTick && n.LengthTicks >= 1, label);
                            Assert.InRange(n.Note, 0, 127);
                            Assert.InRange(n.Velocity, 1, 127);
                        }

                        // 位置順
                        Assert.Equal(notes.Select(n => n.StartTick).Order(), notes.Select(n => n.StartTick));
                    }
                }
            }
        }
    }

    [Fact]
    public void 入口_同じ種なら同じ結果_違う種なら違う結果()
    {
        var chords = new[] { R(0, 8 * Bar, "C") };
        string A(int seed) => string.Join(",", Gen(S(SessionPart.Drums, AccompanimentGenre.Funk, 0, Busy, seed), chords).Select(n => $"{n.StartTick}:{n.Note}:{n.Velocity}"));
        Assert.Equal(A(1), A(1));
        Assert.NotEqual(A(1), A(2));
    }

    [Fact]
    public void 入口_強さのつまみで音が大きくなる()
    {
        var chords = new[] { R(0, 4 * Bar, "C") };
        double Avg(double loudness) => Gen(S(SessionPart.Keys, 0, 1, Normal, 0, loudness), chords).Average(n => n.Velocity);
        Assert.True(Avg(1) > Avg(0) + 30);
    }

    // ───── ドラム ─────

    [Fact]
    public void ドラム_ポップ_シンプル()
    {
        IReadOnlyList<NoteEvent> notes = Gen(SessionPart.Drums, AccompanimentGenre.Pop, 0, Simple, R(0, Bar, "C"));
        Assert.Equal(new long[] { 0, 960 }, Starts(notes, GmDrum.Kick));
        Assert.Equal(new long[] { 480, 1440 }, Starts(notes, GmDrum.Snare));
        Assert.Equal(new long[] { 0, 480, 960, 1440 }, Starts(notes, GmDrum.ClosedHat));
        Assert.Empty(Starts(notes, GmDrum.Crash));
    }

    [Fact]
    public void ドラム_ロックはシンプルでもクラッシュ_ふつうはフィル()
    {
        Assert.Equal(new long[] { 0 }, Starts(Gen(SessionPart.Drums, AccompanimentGenre.Rock, 0, Simple, R(0, Bar, "C")), GmDrum.Crash));

        // ふつう：1小節目と5小節目にクラッシュ、4小節目の最後の拍はフィル（8分）
        IReadOnlyList<NoteEvent> notes = Gen(SessionPart.Drums, AccompanimentGenre.Pop, 0, Normal, R(0, 8 * Bar, "C"));
        Assert.Equal(new long[] { 0, 4 * Bar }, Starts(notes, GmDrum.Crash));
        long fill = (3 * Bar) + 1440;
        NoteEvent[] inFill = notes.Where(n => n.StartTick >= fill && n.StartTick < 4 * Bar).ToArray();
        Assert.Equal(new long[] { fill, fill + 240 }, inFill.Select(n => n.StartTick));
        Assert.DoesNotContain(inFill, n => n.Note is GmDrum.Kick or GmDrum.ClosedHat);
        Assert.Contains((3 * Bar) + 720, Starts(notes, GmDrum.Kick));
    }

    [Fact]
    public void ドラム_フィルはスネアかタム_手数多めは16分()
    {
        var kinds = new HashSet<string>();
        for (int seed = 0; seed < 10; seed++)
        {
            IReadOnlyList<NoteEvent> notes = Gen(S(SessionPart.Drums, AccompanimentGenre.Rock, 0, Busy, seed), new[] { R(0, 4 * Bar, "C") });
            NoteEvent[] fill = notes.Where(n => n.StartTick >= (3 * Bar) + 1440).ToArray();
            Assert.Equal(4, fill.Length);
            kinds.Add(fill.All(n => n.Note == GmDrum.Snare) ? "スネア" : "タム");
        }

        Assert.Equal(2, kinds.Count);
    }

    [Fact]
    public void ドラム_ハーフタイムと4つ打ち()
    {
        IReadOnlyList<NoteEvent> half = Gen(SessionPart.Drums, AccompanimentGenre.Pop, 1, Simple, R(0, Bar, "C"));
        Assert.Equal(new long[] { 960 }, Starts(half, GmDrum.Snare));
        Assert.Equal(new long[] { 0 }, Starts(half, GmDrum.Kick));

        IReadOnlyList<NoteEvent> four = Gen(SessionPart.Drums, AccompanimentGenre.Rock, 2, Simple, R(0, Bar, "C"));
        Assert.Equal(new long[] { 0, 480, 960, 1440 }, Starts(four, GmDrum.Kick));
    }

    [Fact]
    public void ドラム_拍子が違うとき()
    {
        // 3拍子のハーフタイムは3拍目、1拍子はスネアなし・フィルなし
        Assert.Equal(new long[] { 960 }, Starts(Gen(S(SessionPart.Drums, 0, 1, Simple), new[] { R(0, 1440, "C") }, 3), GmDrum.Snare));
        IReadOnlyList<NoteEvent> one = Gen(S(SessionPart.Drums, 0, 1, Normal), new[] { R(0, 4 * 480, "C") }, 1);
        Assert.Empty(Starts(one, GmDrum.Snare));
        Assert.Equal(new long[] { 0, 480, 960, 1440 }, Starts(one, GmDrum.Kick));

        // 2拍子の基本：スネアは2拍目、キックは1拍目だけ（3拍目以降の位置は小節の外）
        IReadOnlyList<NoteEvent> two = Gen(S(SessionPart.Drums, 0, 0, Simple), new[] { R(0, 960, "C") }, 2);
        Assert.Equal(new long[] { 480 }, Starts(two, GmDrum.Snare));
        Assert.Equal(new long[] { 0 }, Starts(two, GmDrum.Kick));
    }

    [Fact]
    public void ドラム_EDM()
    {
        IReadOnlyList<NoteEvent> normal = Gen(SessionPart.Drums, AccompanimentGenre.Edm, 0, Normal, R(0, Bar, "C"));
        Assert.Equal(new long[] { 0, 480, 960, 1440 }, Starts(normal, GmDrum.Kick));
        Assert.Equal(new long[] { 480, 1440 }, Starts(normal, GmDrum.Clap));
        Assert.Equal(new long[] { 240, 720, 1200, 1680 }, Starts(normal, GmDrum.OpenHat));
        Assert.Equal(new long[] { 0, 480, 960, 1440 }, Starts(normal, GmDrum.ClosedHat));
        Assert.Empty(Starts(normal, GmDrum.Snare));

        IReadOnlyList<NoteEvent> busy = Gen(SessionPart.Drums, AccompanimentGenre.Edm, 0, Busy, R(0, Bar, "C"));
        Assert.Equal(new long[] { 480, 1440 }, Starts(busy, GmDrum.Snare));
        Assert.Contains(120L, Starts(busy, GmDrum.ClosedHat));
        Assert.DoesNotContain(240L, Starts(busy, GmDrum.ClosedHat));
    }

    [Fact]
    public void ドラム_バラードとファンク()
    {
        IReadOnlyList<NoteEvent> ballad = Gen(SessionPart.Drums, AccompanimentGenre.Ballad, 0, Simple, R(0, Bar, "C"));
        Assert.Equal(new long[] { 480, 1440 }, Starts(ballad, GmDrum.SideStick));
        Assert.Equal(new long[] { 0, 480, 960, 1440 }, Starts(ballad, GmDrum.Ride));
        Assert.Equal(new long[] { 0 }, Starts(ballad, GmDrum.Kick));
        Assert.Equal(new long[] { 0, 1200 }, Starts(Gen(SessionPart.Drums, AccompanimentGenre.Ballad, 0, Normal, R(0, Bar, "C")), GmDrum.Kick));

        IReadOnlyList<NoteEvent> funk = Gen(SessionPart.Drums, AccompanimentGenre.Funk, 0, Simple, R(0, Bar, "C"));
        Assert.Equal(new long[] { 0, 360, 1200 }, Starts(funk, GmDrum.Kick));
        Assert.Equal(8, Starts(funk, GmDrum.ClosedHat).Length);

        IReadOnlyList<NoteEvent> funkBusy = Gen(SessionPart.Drums, AccompanimentGenre.Funk, 0, Busy, R(0, Bar, "C"));
        Assert.Contains(1560L, Starts(funkBusy, GmDrum.Kick));
        Assert.Equal(16, Starts(funkBusy, GmDrum.ClosedHat).Length);
    }

    [Fact]
    public void ドラム_ゴーストノートは弱いスネア()
    {
        // ファンクは「ふつう」から、ポップ・ロックは「手数多め」だけ、バラード・EDM はなし
        int Ghosts(AccompanimentGenre genre, double intensity) =>
            Gen(S(SessionPart.Drums, genre, 0, intensity), new[] { R(0, 3 * Bar, "C") }).Count(n => n.Note == GmDrum.Snare && n.Velocity < 30);
        Assert.True(Ghosts(AccompanimentGenre.Funk, Normal) > 0);
        Assert.True(Ghosts(AccompanimentGenre.Pop, Busy) > 0);
        Assert.True(Ghosts(AccompanimentGenre.Rock, Busy) > 0);
        Assert.Equal(0, Ghosts(AccompanimentGenre.Pop, Normal));
        Assert.Equal(0, Ghosts(AccompanimentGenre.Ballad, Busy));
        Assert.Equal(0, Ghosts(AccompanimentGenre.Edm, Busy));
    }

    [Theory]
    [InlineData(AccompanimentGenre.Pop, 0.0, new long[] { 0, 960 })]
    [InlineData(AccompanimentGenre.Pop, 0.5, new long[] { 0, 720, 960 })]
    [InlineData(AccompanimentGenre.Pop, 1.0, new long[] { 0, 720, 960, 1680 })]
    [InlineData(AccompanimentGenre.Rock, 0.0, new long[] { 0, 960 })]
    [InlineData(AccompanimentGenre.Rock, 0.5, new long[] { 0, 720, 960 })]
    [InlineData(AccompanimentGenre.Rock, 1.0, new long[] { 0, 720, 960, 1200 })]
    [InlineData(AccompanimentGenre.Ballad, 0.0, new long[] { 0 })]
    [InlineData(AccompanimentGenre.Funk, 0.5, new long[] { 0, 360, 1200 })]
    [InlineData(AccompanimentGenre.Edm, 0.0, new long[] { 0, 480, 960, 1440 })]
    public void ドラム_キックの位置(AccompanimentGenre genre, double intensity, long[] expected) =>
        Assert.Equal(expected, DrumWriter.KickOffsets(P(S(SessionPart.Drums, genre, 0, intensity), 4, Beat, (0, Bar, "C"))));

    [Fact]
    public void ドラム_シンセのスタイルではハーフタイムや4つ打ちにしない()
    {
        // シンセのスタイル2（808）・スタイル1 はドラムのスタイルの意味を持たない
        Assert.Equal(new long[] { 0, 960 }, DrumWriter.KickOffsets(P(S(SessionPart.Synth, 0, 2, 0), 4, Beat, (0, Bar, "C"))));
        Assert.Equal(new long[] { 0, 960 }, DrumWriter.KickOffsets(P(S(SessionPart.Synth, 0, 1, 0), 4, Beat, (0, Bar, "C"))));
    }

    // ───── ベース ─────

    [Theory]
    [InlineData(AccompanimentGenre.Pop, 0.0, 1920)]
    [InlineData(AccompanimentGenre.Funk, 0.0, 960)]
    [InlineData(AccompanimentGenre.Edm, 0.0, 960)]
    [InlineData(AccompanimentGenre.Rock, 0.5, 240)]
    [InlineData(AccompanimentGenre.Ballad, 0.5, 960)]
    [InlineData(AccompanimentGenre.Pop, 0.5, 480)]
    [InlineData(AccompanimentGenre.Funk, 1.0, 120)]
    [InlineData(AccompanimentGenre.Pop, 1.0, 240)]
    public void ベース_ルート弾きの間隔(AccompanimentGenre genre, double intensity, long expected) =>
        Assert.Equal(expected, BassWriter.RootStep(P(S(SessionPart.Bass, genre, 0, intensity), 4, Beat, (0, Bar, "C"))));

    [Fact]
    public void ベース_ルート弾き_途中から始まるコードと分数コード()
    {
        IReadOnlyList<NoteEvent> notes = Gen(SessionPart.Bass, AccompanimentGenre.Pop, 0, Simple, R(0, 960, "C"), R(960, 960 + Bar, "C/E"));
        Assert.Equal(new long[] { 0 }, Starts(notes, 36));
        Assert.Equal(new long[] { 960, 1920 }, Starts(notes, 28));
        Assert.Equal(960, notes[0].LengthTicks);
    }

    [Fact]
    public void ベース_EDMは裏拍_ファンクはオクターブ()
    {
        IReadOnlyList<NoteEvent> edm = Gen(SessionPart.Bass, AccompanimentGenre.Edm, 0, Normal, R(0, Bar, "C"));
        Assert.Equal(new long[] { 240, 720, 1200, 1680 }, edm.Select(n => n.StartTick));

        IReadOnlyList<NoteEvent> funk = Gen(S(SessionPart.Bass, AccompanimentGenre.Funk, 0, Busy, 3), new[] { R(0, 4 * Bar, "C") });
        Assert.Contains(funk, n => n.Note == 48 && n.StartTick % Beat == 360);
        Assert.True(funk.Count < 64);
        Assert.All(funk.Where(n => n.StartTick % Beat == 0), n => Assert.Equal(36, n.Note));
    }

    [Fact]
    public void ベース_ルートと5度()
    {
        IReadOnlyList<NoteEvent> normal = Gen(SessionPart.Bass, AccompanimentGenre.Pop, 1, Normal, R(0, Bar, "C"));
        Assert.Equal(new[] { 36, 43, 36, 43 }, normal.Select(n => n.Note));

        IReadOnlyList<NoteEvent> simple = Gen(SessionPart.Bass, AccompanimentGenre.Pop, 1, Simple, R(0, Bar, "C"));
        Assert.Equal(new long[] { 0, 960 }, simple.Select(n => n.StartTick));

        // 手数多め：裏拍は直前の音
        IReadOnlyList<NoteEvent> busy = Gen(SessionPart.Bass, AccompanimentGenre.Pop, 1, Busy, R(0, 960, "C"));
        Assert.Equal(new[] { 36, 36, 43, 43 }, busy.Select(n => n.Note));
    }

    [Fact]
    public void ベース_動きのあるラインと半音の寄せ()
    {
        IReadOnlyList<NoteEvent> notes = Gen(SessionPart.Bass, AccompanimentGenre.Pop, 2, Normal, R(0, Bar, "C"), R(Bar, Bar, "G"));
        int[] first = notes.Where(n => n.StartTick < Bar).Select(n => n.Note).ToArray();
        Assert.Equal(new[] { 36, 40, 43 }, first.Take(3));
        Assert.Contains(first[3], new[] { 30, 32 });

        // 次が分数コードなら分母の音へ寄せる（C → G/B の B=35）
        IReadOnlyList<NoteEvent> slash = Gen(SessionPart.Bass, AccompanimentGenre.Pop, 2, Normal, R(0, Bar, "C"), R(Bar, Bar, "G/B"));
        Assert.Contains(slash.Single(n => n.StartTick == 1440).Note, new[] { 34, 36 });

        // 最後のコード（次がない）は寄せない
        Assert.Equal(new[] { 31, 35, 38, 43 }, notes.Where(n => n.StartTick >= Bar).Select(n => n.Note));

        // シンプルは2分、1音だけのコードは寄せない
        IReadOnlyList<NoteEvent> simple = Gen(SessionPart.Bass, AccompanimentGenre.Pop, 2, Simple, R(0, 480, "C"), R(480, Bar, "F"));
        Assert.Equal(36, simple[0].Note);
        Assert.Equal(new long[] { 0, 480, 960, 1920 }, simple.Select(n => n.StartTick));
    }

    [Fact]
    public void ベース_動きのあるライン_手数多めは裏拍にオクターブ上()
    {
        var all = new List<NoteEvent>();
        for (int seed = 0; seed < 5; seed++)
        {
            all.AddRange(Gen(S(SessionPart.Bass, AccompanimentGenre.Pop, 2, Busy, seed), new[] { R(0, Bar, "C"), R(Bar, 200, "F") }));
        }

        Assert.Contains(all, n => n.StartTick % Beat == 240 && n.Note == 48);

        // コードの終わりを越える裏拍は足さない（F は 200 ティックなので裏拍 2160 は越える）
        Assert.DoesNotContain(all, n => n.StartTick == Bar + 240);
    }

    // ───── 鍵盤 ─────

    [Fact]
    public void 鍵盤_白玉()
    {
        IReadOnlyList<NoteEvent> simple = Gen(SessionPart.Keys, 0, 0, Simple, R(0, 2 * Bar, "C"));
        Assert.Equal(new[] { 64, 67, 72 }, simple.Select(n => n.Note));
        Assert.All(simple, n => Assert.Equal(2 * Bar, n.LengthTicks));

        IReadOnlyList<NoteEvent> normal = Gen(SessionPart.Keys, 0, 0, Normal, R(0, 2 * Bar, "C"));
        Assert.Equal(new long[] { 0, Bar }, normal.Select(n => n.StartTick).Distinct());

        IReadOnlyList<NoteEvent> busy = Gen(SessionPart.Keys, 0, 0, Busy, R(0, Bar, "C/E"));
        Assert.Equal(new long[] { 0, 960 }, busy.Select(n => n.StartTick).Distinct());
        Assert.Equal(new long[] { 0, 960 }, Starts(busy, 52));
    }

    [Fact]
    public void 鍵盤_前のコードから滑らかにつなぐ()
    {
        IReadOnlyList<NoteEvent> notes = Gen(SessionPart.Keys, 0, 0, Simple, R(0, Bar, "C"), R(Bar, Bar, "F"));

        // F は C（E G C）に近い並び（F A C）を選ぶ
        Assert.Equal(new[] { 65, 69, 72 }, notes.Where(n => n.StartTick == Bar).Select(n => n.Note));
    }

    [Theory]
    [InlineData(AccompanimentGenre.Rock, 0.0, 480)]
    [InlineData(AccompanimentGenre.Rock, 1.0, 240)]
    [InlineData(AccompanimentGenre.Ballad, 0.0, 1920)]
    [InlineData(AccompanimentGenre.Ballad, 0.5, 960)]
    [InlineData(AccompanimentGenre.Ballad, 1.0, 480)]
    [InlineData(AccompanimentGenre.Pop, 0.0, 960)]
    [InlineData(AccompanimentGenre.Pop, 0.5, 480)]
    [InlineData(AccompanimentGenre.Pop, 1.0, 240)]
    public void 鍵盤_刻みの間隔(AccompanimentGenre genre, double intensity, long expected) =>
        Assert.Equal(expected, KeysWriter.CompStep(P(S(SessionPart.Keys, genre, 1, intensity), 4, Beat, (0, Bar, "C"))));

    [Fact]
    public void 鍵盤_刻みの位置()
    {
        Performance Pf(AccompanimentGenre genre, double intensity, int seed = 0) => P(S(SessionPart.Keys, genre, 1, intensity, seed), 4, Beat, (0, Bar, "C"));
        IReadOnlyList<long> At(Performance p) => KeysWriter.CompPositions(p, p.Chords[0]);

        Assert.Equal(new long[] { 240, 720, 1200, 1680 }, At(Pf(AccompanimentGenre.Edm, Normal)));
        Assert.Equal(new long[] { 240, 360, 720, 840, 1200, 1320, 1680, 1800 }, At(Pf(AccompanimentGenre.Edm, Busy)));
        Assert.Equal(new long[] { 240, 720, 1200, 1680 }, At(Pf(AccompanimentGenre.Funk, Simple)));
        Assert.Equal(new long[] { 0, 480, 960, 1440 }, At(Pf(AccompanimentGenre.Pop, Normal)));

        // ファンクの16分：拍の頭は必ず、それ以外は間引く（手数多めほど多い）
        int Count(double intensity) => Enumerable.Range(0, 20).Sum(seed => At(Pf(AccompanimentGenre.Funk, intensity, seed)).Count);
        IReadOnlyList<long> funk = At(Pf(AccompanimentGenre.Funk, Normal));
        Assert.All(new long[] { 0, 480, 960, 1440 }, t => Assert.Contains(t, funk));
        Assert.True(Count(Busy) > Count(Normal));
        Assert.True(Count(Busy) < 20 * 16);
    }

    [Fact]
    public void 鍵盤_刻みの長さ()
    {
        IReadOnlyList<NoteEvent> funk = Gen(SessionPart.Keys, AccompanimentGenre.Funk, 1, Simple, R(0, Bar, "C"));
        Assert.All(funk, n => Assert.Equal(120, n.LengthTicks));
        IReadOnlyList<NoteEvent> pop = Gen(SessionPart.Keys, AccompanimentGenre.Pop, 1, Normal, R(0, Bar, "C"));
        Assert.All(pop, n => Assert.Equal(288, n.LengthTicks));
    }

    [Fact]
    public void 鍵盤_アルペジオ()
    {
        // ふつう：8分で E G C E（上の主音を足す）をくり返す
        IReadOnlyList<NoteEvent> normal = Gen(SessionPart.Keys, AccompanimentGenre.Pop, 2, Normal, R(0, Bar, "C"));
        Assert.Equal(new[] { 64, 67, 72, 76, 64, 67, 72, 76 }, normal.Select(n => n.Note));

        // 手数多め：16分で上って下りる（E G C E C G）
        IReadOnlyList<NoteEvent> busy = Gen(SessionPart.Keys, AccompanimentGenre.Pop, 2, Busy, R(0, Beat + Beat / 2, "C"));
        Assert.Equal(new[] { 64, 67, 72, 76, 72, 67 }, busy.Select(n => n.Note));

        // バラードは1段ゆっくり（ふつうで4分、シンプルも4分）
        Assert.Equal(4, Gen(SessionPart.Keys, AccompanimentGenre.Ballad, 2, Normal, R(0, Bar, "C")).Count);
        Assert.Equal(4, Gen(SessionPart.Keys, AccompanimentGenre.Ballad, 2, Simple, R(0, Bar, "C")).Count);
        Assert.Equal(4, Gen(SessionPart.Keys, AccompanimentGenre.Pop, 2, Simple, R(0, Bar, "C")).Count);
    }

    // ───── シンセ ─────

    [Fact]
    public void シンセ_パッド()
    {
        IReadOnlyList<NoteEvent> simple = Gen(SessionPart.Synth, 0, 0, Simple, R(0, 2 * Bar, "Am"));
        Assert.Equal(new long[] { 0 }, simple.Select(n => n.StartTick).Distinct());
        Assert.Contains(simple, n => n.Note == 57);
        Assert.All(simple, n => Assert.Equal(2 * Bar, n.LengthTicks));

        IReadOnlyList<NoteEvent> busy = Gen(SessionPart.Synth, 0, 0, Busy, R(0, 2 * Bar, "Am"));
        Assert.Equal(new long[] { 0, Bar }, busy.Select(n => n.StartTick).Distinct());
        int top = simple.Max(n => n.Note);
        Assert.Contains(busy, n => n.Note == top + 12);
    }

    [Fact]
    public void シンセ_リズミカルなコードの位置()
    {
        Performance Pf(AccompanimentGenre genre, double intensity) => P(S(SessionPart.Synth, genre, 1, intensity), 4, Beat, (0, Bar, "C"));
        IReadOnlyList<long> At(Performance p) => SynthWriter.StabPositions(p, p.Chords[0]);

        Assert.Equal(new long[] { 0, 960 }, At(Pf(AccompanimentGenre.Pop, Simple)));
        Assert.Equal(new long[] { 0, 360, 720, 960, 1320, 1680 }, At(Pf(AccompanimentGenre.Pop, Normal)));
        Assert.Equal(new long[] { 0, 240, 360, 600, 720, 960, 1200, 1320, 1560, 1680 }, At(Pf(AccompanimentGenre.Rock, Busy)));
        Assert.Equal(new long[] { 240, 1200 }, At(Pf(AccompanimentGenre.Edm, Simple)));
        Assert.Equal(new long[] { 240, 720, 1200, 1680 }, At(Pf(AccompanimentGenre.Edm, Normal)));
        Assert.Equal(8, At(Pf(AccompanimentGenre.Edm, Busy)).Count);

        IReadOnlyList<NoteEvent> notes = Gen(SessionPart.Synth, AccompanimentGenre.Pop, 1, Simple, R(0, Bar, "C"));
        Assert.Equal(6, notes.Count);
        Assert.All(notes, n => Assert.Equal(180, n.LengthTicks));
    }

    [Fact]
    public void シンセ_808はキックの位置で次の音までのばす()
    {
        IReadOnlyList<NoteEvent> notes = Gen(SessionPart.Synth, AccompanimentGenre.Pop, 2, Simple, R(0, Bar, "C"), R(Bar, 480, "G"), R(Bar + 480, Bar - 480, "F"));
        Assert.Equal(new long[] { 0, 960, Bar, Bar + 480, Bar + 960 }, notes.Select(n => n.StartTick));
        Assert.Equal(new long[] { 960, 960, 480, 480, 960 }, notes.Select(n => n.LengthTicks));
        Assert.Equal(new[] { 24, 24, 31, 29, 29 }, notes.Select(n => n.Note));
    }

    [Fact]
    public void シンセ_808_手数多めは小節の最後にオクターブ上()
    {
        var all = new List<NoteEvent>();
        for (int seed = 0; seed < 10; seed++)
        {
            all.AddRange(Gen(S(SessionPart.Synth, AccompanimentGenre.Pop, 2, Busy, seed), new[] { R(0, 2 * Bar, "C"), R(2 * Bar, 1000, "F") }));
        }

        Assert.Contains(all, n => n.StartTick == Bar - 120 && n.Note == 36);

        // コードの始まり（0）や外（F の後半）には置かない
        Assert.DoesNotContain(all, n => n.Note == 41);
    }
}
