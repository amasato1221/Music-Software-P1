using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Accompaniment;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>コードトラック（ChordTrack）、MIDI からのコード検出（ChordDetector）、関連する操作と保存のテスト。</summary>
public class ChordTrackTests
{
    private const long Bar = 1920;

    private static ChordRegion R(long start, long length, string name) => new(start, length, name);

    private static string Dump(IEnumerable<ChordRegion> regions) =>
        string.Join(" ", regions.Select(r => $"{r.Name}@{r.StartTick}+{r.LengthTicks}"));

    // ───── ChordRegion ─────

    [Fact]
    public void コード_既定値と複製()
    {
        var region = new ChordRegion();
        Assert.Equal("C", region.Name);
        Assert.Equal(0, region.EndTick);
        ChordRegion copy = R(10, 20, "Am").Clone();
        Assert.Equal((10L, 20L, "Am", 30L), (copy.StartTick, copy.LengthTicks, copy.Name, copy.EndTick));
    }

    // ───── 進行から ─────

    [Fact]
    public void 進行から_休みは入れず開始位置をずらす()
    {
        ProgressionParseResult parsed = ChordProgression.Parse("C | - | Am F", Bar);
        IReadOnlyList<ChordRegion> regions = ChordTrack.FromProgression(parsed, Bar);
        Assert.Equal("C@1920+1920 Am@5760+960 F@6720+960", Dump(regions));
        Assert.Throws<ArgumentNullException>(() => ChordTrack.FromProgression(null!, 0));
    }

    // ───── 上書き ─────

    [Fact]
    public void 上書き_範囲にかかる部分だけ置き換える()
    {
        // 前にかかる・範囲を覆う・範囲の外 の3種類
        var existing = new[] { R(0, 1000, "C"), R(1000, 3000, "F"), R(5000, 1000, "G") };
        List<ChordRegion> result = ChordTrack.Overwrite(existing, new[] { R(500, 1000, "Am"), R(1500, 500, "Dm") });
        Assert.Equal("C@0+500 Am@500+1000 Dm@1500+500 F@2000+2000 G@5000+1000", Dump(result));

        // 元のリストは変わらない
        Assert.Equal(1000, existing[0].LengthTicks);
    }

    [Fact]
    public void 上書き_追加が空なら複製を返す()
    {
        var existing = new[] { R(0, 100, "C") };
        List<ChordRegion> result = ChordTrack.Overwrite(existing, Array.Empty<ChordRegion>());
        Assert.Equal("C@0+100", Dump(result));
        Assert.NotSame(existing[0], result[0]);
        Assert.Throws<ArgumentNullException>(() => ChordTrack.Overwrite(null!, existing));
        Assert.Throws<ArgumentNullException>(() => ChordTrack.Overwrite(existing, null!));
    }

    [Fact]
    public void 範囲の削除()
    {
        var existing = new[] { R(0, 1000, "C"), R(1000, 1000, "F") };
        Assert.Equal("C@0+500 F@1500+500", Dump(ChordTrack.RemoveRange(existing, 500, 1500)));

        // 範囲より前・後のコードはそのまま
        Assert.Equal("C@0+1000 F@1000+1000", Dump(ChordTrack.RemoveRange(existing, 1000, 1000)));
        Assert.Equal("C@0+1000 F@1000+1000", Dump(ChordTrack.RemoveRange(existing, 3000, 4000)));

        // 範囲がコードの中にある（前と後ろが残る）・コードが範囲の中にある（消える）
        Assert.Equal("C@0+1000 C@2000+1000", Dump(ChordTrack.RemoveRange(new[] { R(0, 3000, "C") }, 1000, 2000)));
        Assert.Empty(ChordTrack.RemoveRange(new[] { R(1000, 500, "C") }, 500, 2000));
        Assert.Throws<ArgumentNullException>(() => ChordTrack.RemoveRange(null!, 0, 1));
    }

    // ───── 位置・範囲 ─────

    [Fact]
    public void 位置のコードと全体の範囲()
    {
        var regions = new[] { R(0, 100, "C"), R(200, 100, "F") };
        Assert.Equal("C", ChordTrack.At(regions, 0)!.Name);
        Assert.Equal("C", ChordTrack.At(regions, 99)!.Name);
        Assert.Null(ChordTrack.At(regions, 100));
        Assert.Null(ChordTrack.At(regions, -1));
        Assert.Equal((0L, 300L), ChordTrack.Span(regions));
        Assert.Null(ChordTrack.Span(Array.Empty<ChordRegion>()));
        Assert.Throws<ArgumentNullException>(() => ChordTrack.At(null!, 0));
        Assert.Throws<ArgumentNullException>(() => ChordTrack.Span(null!));
    }

    // ───── 正規化 ─────

    [Fact]
    public void 正規化_不正なものを除き並べ替えて重なりを直す()
    {
        ChordRegion?[] input =
        {
            R(1000, 2000, "Cmaj7"),
            null,
            R(-1, 10, "C"),
            R(5, 0, "C"),
            R(5, 10, "読めない"),
            R(0, 500, "Am"),
            R(1500, 100, "G"),
            R(1500, 200, "F"),
            R(4000, 100, "E"),
        };
        List<ChordRegion> result = ChordTrack.Normalize(input);

        // 同じ位置は後のもの（F）、重なりは前（CM7）を短くする
        Assert.Equal("Am@0+500 CM7@1000+500 F@1500+200 E@4000+100", Dump(result));
        Assert.Empty(ChordTrack.Normalize(null));
    }

    [Fact]
    public void 同じコードをまとめる()
    {
        var input = new[] { R(0, 100, "C"), R(100, 100, "C"), R(300, 100, "C"), R(400, 100, "F") };
        Assert.Equal("C@0+200 C@300+100 F@400+100", Dump(ChordTrack.MergeSame(input)));
        Assert.Throws<ArgumentNullException>(() => ChordTrack.MergeSame(null!));
    }

    // ───── 検出 ─────

    [Fact]
    public void 検出_細かさの選択肢と区切りの長さ()
    {
        Assert.Equal(new[] { 1, 2, 0 }, ChordDetector.Resolutions.Select(r => r.Key));
        Assert.Equal(480, ChordDetector.SegmentTicks(0, Bar, 480));
        Assert.Equal(960, ChordDetector.SegmentTicks(2, Bar, 480));
        Assert.Equal(1920, ChordDetector.SegmentTicks(1, Bar, 480));
        Assert.Equal(1920, ChordDetector.SegmentTicks(99, Bar, 480));
        Assert.Equal(1, ChordDetector.SegmentTicks(2, 1, 1));
    }

    [Fact]
    public void 検出_引数とノートなし()
    {
        Assert.Throws<ArgumentNullException>(() => ChordDetector.Detect(null!, Bar));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChordDetector.Detect(Array.Empty<NoteEvent>(), 0));
        Assert.Empty(ChordDetector.Detect(Array.Empty<NoteEvent>(), Bar));
        Assert.Empty(ChordDetector.Detect(new[] { new NoteEvent(0, 0, 60, 100) }, Bar));
    }

    [Fact]
    public void 検出_小節ごとのコードと同じコードのまとめ()
    {
        var notes = new List<NoteEvent>();
        notes.AddRange(Chord(0, Bar, 60, 64, 67));
        notes.AddRange(Chord(Bar, Bar, 60, 64, 67));
        notes.AddRange(Chord(2 * Bar, Bar, 57, 60, 64));
        Assert.Equal("C@0+3840 Am@3840+1920", Dump(ChordDetector.Detect(notes, Bar)));
    }

    [Fact]
    public void 検出_短い経過音は使わずベース音で分数コード()
    {
        var notes = new List<NoteEvent>(Chord(0, Bar, 52, 60, 67))
        {
            // 短い D（1/16 小節）は使わない
            new NoteEvent(0, 120, 62, 100),
        };
        Assert.Equal("C/E@0+1920", Dump(ChordDetector.Detect(notes, Bar)));
    }

    [Fact]
    public void 検出_空いた小節と判定できない小節は空ける()
    {
        var notes = new List<NoteEvent>();
        notes.AddRange(Chord(Bar + 80, Bar - 80, 60, 64, 67));

        // 3小節目は空、4小節目は単音
        notes.Add(new NoteEvent(4 * Bar, Bar, 60, 100));
        notes.AddRange(Chord(5 * Bar, Bar, 55, 59, 62));
        Assert.Equal("C@1920+1920 G@9600+1920", Dump(ChordDetector.Detect(notes, Bar)));
    }

    [Fact]
    public void 検出_区間_いちばん低い音をベースにする()
    {
        // 高い音を先に並べても、低い音がベースになる
        NoteEvent[] notes = { new(0, 480, 72, 100), new(0, 480, 64, 100), new(0, 480, 67, 100), new(0, 480, 76, 100) };
        Assert.Equal("C/E", ChordDetector.DetectSegment(notes, 0, 480)!.Name);
        Assert.Null(ChordDetector.DetectSegment(notes, 480, 960));
    }

    // ───── 操作（元に戻す） ─────

    [Fact]
    public void 操作_コードトラックの置き換えと元に戻す()
    {
        var project = new SequencerProject();
        project.ChordTrack.Add(R(0, 100, "C"));
        var command = new SetChordTrackCommand(project, new[] { R(0, 200, "F") }, "テスト");
        Assert.Equal("テスト", command.Name);
        command.Execute();
        Assert.Equal("F@0+200", Dump(project.ChordTrack));
        command.Undo();
        Assert.Equal("C@0+100", Dump(project.ChordTrack));
        Assert.Throws<ArgumentNullException>(() => new SetChordTrackCommand(null!, Array.Empty<ChordRegion>(), "x"));
        Assert.Throws<ArgumentNullException>(() => new SetChordTrackCommand(project, null!, "x"));
    }

    [Fact]
    public void 操作_伴奏の設定()
    {
        var track = new SequencerTrack();
        var settings = new AccompanimentSettings { Part = SessionPart.Bass };
        var command = new SetAccompanimentCommand(track, settings);
        Assert.Equal("伴奏の設定", command.Name);
        command.Execute();
        Assert.Equal(SessionPart.Bass, track.Accompaniment!.Part);
        Assert.NotSame(settings, track.Accompaniment);
        command.Undo();
        Assert.Null(track.Accompaniment);

        // 設定あり → なし
        var clear = new SetAccompanimentCommand(track = new SequencerTrack { Accompaniment = settings }, null);
        clear.Execute();
        Assert.Null(track.Accompaniment);
        clear.Undo();
        Assert.Equal(SessionPart.Bass, track.Accompaniment!.Part);
        Assert.Throws<ArgumentNullException>(() => new SetAccompanimentCommand(null!, null));
    }

    [Fact]
    public void 操作_まとめた操作は逆の順で戻す()
    {
        var log = new List<string>();
        var command = new CompositeCommand("まとめ", new IEditCommand[] { new LogCommand("A", log), new LogCommand("B", log) });
        Assert.Equal("まとめ", command.Name);
        Assert.Equal(2, command.Commands.Count);
        command.Execute();
        command.Undo();
        Assert.Equal(new[] { "A実行", "B実行", "B戻す", "A戻す" }, log);
        Assert.Throws<ArgumentNullException>(() => new CompositeCommand("x", null!));
    }

    // ───── 保存 ─────

    [Fact]
    public void 保存_コードトラックと伴奏の設定を保存して読み込む()
    {
        SequencerProject project = SequencerProject.CreateDefault();
        project.ChordTrack.Add(R(0, Bar, "Am7"));
        project.Tracks[0].Accompaniment = new AccompanimentSettings
        {
            Part = SessionPart.Keys, Genre = AccompanimentGenre.Funk, Style = 2, Intensity = 0.8, Loudness = 0.3, Seed = 42,
        };
        SequencerProject loaded = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(project));
        Assert.Equal("Am7@0+1920", Dump(loaded.ChordTrack));
        AccompanimentSettings s = loaded.Tracks[0].Accompaniment!;
        Assert.Equal((SessionPart.Keys, AccompanimentGenre.Funk, 2, 0.8, 0.3, 42), (s.Part, s.Genre, s.Style, s.Intensity, s.Loudness, s.Seed));
    }

    [Fact]
    public void 保存_旧ファイルと不正な値()
    {
        // 旧ファイル（chordTrack も accompaniment もない）
        SequencerProject old = ProjectSerializer.Deserialize("{\"version\":1,\"ticksPerQuarter\":480,\"tracks\":[{\"name\":\"a\"}]}");
        Assert.Empty(old.ChordTrack);
        Assert.Null(old.Tracks[0].Accompaniment);

        // null と範囲外の値
        string json = "{\"version\":1,\"ticksPerQuarter\":480,\"chordTrack\":null,"
            + "\"tracks\":[{\"name\":\"a\",\"accompaniment\":{\"part\":9,\"genre\":-1,\"style\":5,\"intensity\":3,\"loudness\":-2}}]}";
        SequencerProject fixedProject = ProjectSerializer.Deserialize(json);
        Assert.Empty(fixedProject.ChordTrack);
        AccompanimentSettings s = fixedProject.Tracks[0].Accompaniment!;
        Assert.Equal((SessionPart.Drums, AccompanimentGenre.Pop, 2, 1.0, 0.0), (s.Part, s.Genre, s.Style, s.Intensity, s.Loudness));
    }

    private static IEnumerable<NoteEvent> Chord(long start, long length, params int[] notes) =>
        notes.Select(n => new NoteEvent(start, length, n, 100));

    private sealed class LogCommand(string name, List<string> log) : IEditCommand
    {
        public string Name => name;

        public void Execute() => log.Add(name + "実行");

        public void Undo() => log.Add(name + "戻す");
    }
}
