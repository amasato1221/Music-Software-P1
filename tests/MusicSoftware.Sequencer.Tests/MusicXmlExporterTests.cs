using System.Xml.Linq;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// MusicXmlExporter（MusicXML の書き出し）のテスト（U-MX-10〜）。
/// 条件の組み合わせは docs/tests/シーケンサー_テスト仕様書.md 3.27 の MCC 表。
/// </summary>
public class MusicXmlExporterTests
{
    private static SequencerProject Project(params NoteEvent[] notes)
    {
        var project = new SequencerProject();
        var track = new SequencerTrack { Name = "メロディ" };
        track.Notes.AddRange(notes);
        project.Tracks.Add(track);
        return project;
    }

    private static XDocument Export(SequencerProject project, MusicXmlExportOptions? options = null)
    {
        var ms = new MemoryStream();
        MusicXmlExporter.Export(project, ms, options);
        ms.Position = 0;
        return XDocument.Load(ms);
    }

    private static List<XElement> Measures(XDocument doc, int part = 0) =>
        doc.Root!.Elements("part").ElementAt(part).Elements("measure").ToList();

    private static List<XElement> Notes(XElement measure) => measure.Elements("note").ToList();

    private static string Pitch(XElement note)
    {
        XElement p = note.Element("pitch")!;
        string alter = p.Element("alter")?.Value ?? "0";
        return $"{p.Element("step")!.Value}{alter}/{p.Element("octave")!.Value}";
    }

    [Fact]
    public void U_MX_10_書き出せるトラックがないと例外_引数のnull()
    {
        var project = new SequencerProject();
        project.Tracks.Add(new SequencerTrack { IsDrum = true });
        project.Tracks.Add(new SequencerTrack { Kind = TrackKind.Audio });
        Assert.Empty(MusicXmlExporter.ExportableTracks(project));
        Assert.Throws<InvalidOperationException>(() => MusicXmlExporter.Export(project, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => MusicXmlExporter.Export(null!, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => MusicXmlExporter.Export(project, null!));
        Assert.Throws<ArgumentNullException>(() => MusicXmlExporter.ExportableTracks(null!));
    }

    [Fact]
    public void U_MX_11_基本の形_パート名_拍子_調_テンポ_音部記号()
    {
        SequencerProject project = Project(new NoteEvent(0, 480, 60, 100), new NoteEvent(960, 240, 67, 100));
        project.Tempo = 96.5;
        project.Numerator = 3;
        project.Denominator = 4;
        project.KeyRoot = 7; // G メジャー
        XDocument doc = Export(project, new MusicXmlExportOptions(Title: "  曲名  "));

        Assert.Equal("score-partwise", doc.Root!.Name.LocalName);
        Assert.Equal("4.0", doc.Root.Attribute("version")!.Value);
        Assert.Equal("score-partwise", doc.DocumentType!.Name);
        Assert.Equal("曲名", doc.Root.Element("work")!.Element("work-title")!.Value);
        XElement scorePart = doc.Root.Element("part-list")!.Element("score-part")!;
        Assert.Equal("P1", scorePart.Attribute("id")!.Value);
        Assert.Equal("メロディ", scorePart.Element("part-name")!.Value);

        List<XElement> measures = Measures(doc);
        Assert.Single(measures);        // 最後の音（2拍目＋8分）までの1小節
        XElement attributes = measures[0].Element("attributes")!;
        Assert.Equal("480", attributes.Element("divisions")!.Value);
        Assert.Equal("1", attributes.Element("key")!.Element("fifths")!.Value);
        Assert.Equal("major", attributes.Element("key")!.Element("mode")!.Value);
        Assert.Equal("3", attributes.Element("time")!.Element("beats")!.Value);
        Assert.Equal("4", attributes.Element("time")!.Element("beat-type")!.Value);
        Assert.Null(attributes.Element("staves"));
        XElement clef = attributes.Element("clef")!;
        Assert.Null(clef.Attribute("number"));
        Assert.Equal("G", clef.Element("sign")!.Value);
        Assert.Equal("2", clef.Element("line")!.Value);
        Assert.Null(clef.Element("clef-octave-change"));
        XElement direction = measures[0].Element("direction")!;
        Assert.Equal("96.5", direction.Descendants("per-minute").Single().Value);
        Assert.Equal("96.5", direction.Element("sound")!.Attribute("tempo")!.Value);

        List<XElement> notes = Notes(measures[0]);
        Assert.Equal("C0/4", Pitch(notes[0]));
        Assert.Equal("480", notes[0].Element("duration")!.Value);
        Assert.Equal("quarter", notes[0].Element("type")!.Value);
        Assert.Equal("up", notes[0].Element("stem")!.Value);
        Assert.Null(notes[0].Element("staff"));
        Assert.NotNull(notes[1].Element("rest"));
        Assert.Equal("G0/4", Pitch(notes[2]));
        Assert.Equal("eighth", notes[2].Element("type")!.Value);
        Assert.Equal(1440, notes.Sum(n => int.Parse(n.Element("duration")!.Value)));
    }

    [Fact]
    public void U_MX_12_題名が空なら書かない_曲が空なら1小節の小節休符()
    {
        SequencerProject project = Project();
        XDocument doc = Export(project, new MusicXmlExportOptions(Title: " "));
        Assert.Null(doc.Root!.Element("work"));
        XElement measure = Assert.Single(Measures(doc));
        XElement rest = Assert.Single(Notes(measure));
        Assert.Equal("yes", rest.Element("rest")!.Attribute("measure")!.Value);
        Assert.Equal("1920", rest.Element("duration")!.Value);
        Assert.Null(rest.Element("staff"));
    }

    [Fact]
    public void U_MX_13_短調_付点_タイ_臨時記号_和音()
    {
        // C マイナー（♭3つ）。1小節目の最後の4分＋次の小節の4分をタイ、G♭ は臨時記号、和音
        SequencerProject project = Project(
            new NoteEvent(0, 720, 60, 100),        // 付点4分
            new NoteEvent(720, 240, 66, 100),      // ♭系の調なので G♭
            new NoteEvent(1440, 960, 67, 100),     // 4拍目から次の小節へタイ
            new NoteEvent(1920 + 480, 480, 60, 100),
            new NoteEvent(1920 + 480, 480, 63, 100));
        project.ScaleName = Harmony.Scales.NaturalMinor.Name;
        XDocument doc = Export(project);
        List<XElement> measures = Measures(doc);
        Assert.Equal(2, measures.Count);
        XElement key = measures[0].Element("attributes")!.Element("key")!;
        Assert.Equal("-3", key.Element("fifths")!.Value);
        Assert.Equal("minor", key.Element("mode")!.Value);

        List<XElement> m1 = Notes(measures[0]);
        Assert.NotNull(m1[0].Element("dot"));
        Assert.Equal("G-1/4", Pitch(m1[1]));
        Assert.Equal("flat", m1[1].Element("accidental")!.Value);
        Assert.Null(m1[0].Element("accidental"));
        XElement tieStart = m1.Last();
        Assert.Equal("start", tieStart.Element("tie")!.Attribute("type")!.Value);
        Assert.Equal("start", tieStart.Element("notations")!.Element("tied")!.Attribute("type")!.Value);

        List<XElement> m2 = Notes(measures[1]);
        Assert.Equal("stop", m2[0].Element("tie")!.Attribute("type")!.Value);
        Assert.Equal("stop", m2[0].Element("notations")!.Element("tied")!.Attribute("type")!.Value);
        XElement chord = m2.Single(n => n.Element("chord") is not null);
        Assert.Equal("E-1/4", Pitch(chord));            // E♭（調号どおりなので臨時記号なし）
        Assert.Null(chord.Element("accidental"));
    }

    [Theory]
    [InlineData(ClefMode.Bass, "F", "4", null, "C0/3")]
    [InlineData(ClefMode.Treble8vb, "G", "2", "-1", "C0/3")]     // 実音で書く
    [InlineData(ClefMode.Treble, "G", "2", null, "C0/3")]
    public void U_MX_14_音部記号の種類(ClefMode mode, string sign, string line, string? octave, string pitch)
    {
        SequencerProject project = Project(new NoteEvent(0, 480, 48, 100));
        project.Tracks[0].Notation.Clef = mode;
        XDocument doc = Export(project);
        XElement clef = Measures(doc)[0].Element("attributes")!.Element("clef")!;
        Assert.Equal(sign, clef.Element("sign")!.Value);
        Assert.Equal(line, clef.Element("line")!.Value);
        Assert.Equal(octave, clef.Element("clef-octave-change")?.Value);
        Assert.Equal(pitch, Pitch(Notes(Measures(doc)[0])[0]));
    }

    [Fact]
    public void U_MX_15_大譜表は2つの譜表_backupで戻る()
    {
        SequencerProject project = Project(new NoteEvent(0, 1920, 72, 100), new NoteEvent(0, 1920, 48, 100));
        project.Tracks[0].Notation.Clef = ClefMode.Grand;
        XDocument doc = Export(project);
        XElement measure = Measures(doc)[0];
        XElement attributes = measure.Element("attributes")!;
        Assert.Equal("2", attributes.Element("staves")!.Value);
        Assert.Equal(new[] { "1", "2" }, attributes.Elements("clef").Select(c => c.Attribute("number")!.Value));
        Assert.Equal("1920", measure.Element("backup")!.Element("duration")!.Value);
        List<XElement> notes = Notes(measure);
        Assert.Equal(("1", "1", "C0/5"), (notes[0].Element("staff")!.Value, notes[0].Element("voice")!.Value, Pitch(notes[0])));
        Assert.Equal(("2", "2", "C0/3"), (notes[1].Element("staff")!.Value, notes[1].Element("voice")!.Value, Pitch(notes[1])));
    }

    [Fact]
    public void U_MX_16_複数トラック_ドラムと音声は除く_テンポとコードは最初のパートだけ()
    {
        SequencerProject project = Project(new NoteEvent(0, 480, 60, 100));
        project.Tracks.Add(new SequencerTrack { Name = "ドラム", IsDrum = true, Notes = { new NoteEvent(0, 120, 36, 100) } });
        project.Tracks.Add(new SequencerTrack { Name = "音声", Kind = TrackKind.Audio });
        project.Tracks.Add(new SequencerTrack { Name = "ベース", Notes = { new NoteEvent(0, 480, 40, 100) } });
        project.ChordTrack.Add(new ChordRegion(0, 1920, "C"));

        XDocument doc = Export(project);
        Assert.Equal(new[] { "メロディ", "ベース" }, doc.Root!.Element("part-list")!.Elements("score-part").Select(p => p.Element("part-name")!.Value));
        Assert.Equal(new[] { "P1", "P2" }, doc.Root.Elements("part").Select(p => p.Attribute("id")!.Value));
        Assert.NotNull(Measures(doc, 0)[0].Element("direction"));
        Assert.NotNull(Measures(doc, 0)[0].Element("harmony"));
        Assert.Null(Measures(doc, 1)[0].Element("direction"));
        Assert.Null(Measures(doc, 1)[0].Element("harmony"));
        Assert.Equal(2, MusicXmlExporter.ExportableTracks(project).Count);
    }

    [Fact]
    public void U_MX_17_パートの長さが違えば短い方は小節休符で埋める()
    {
        SequencerProject project = Project(new NoteEvent(0, 480, 60, 100));
        project.Tracks.Add(new SequencerTrack { Name = "長い", Notes = { new NoteEvent(1920 * 6, 480, 60, 100) } });
        XDocument doc = Export(project);
        Assert.Equal(7, Measures(doc, 0).Count);
        Assert.Equal(7, Measures(doc, 1).Count);
        Assert.All(Measures(doc, 0).Skip(1), m => Assert.Equal("yes", Assert.Single(Notes(m)).Element("rest")!.Attribute("measure")?.Value));
    }

    [Fact]
    public void U_MX_18_コード名_ずれはoffset_読めない名前は飛ばす_音のない小節にも書く()
    {
        SequencerProject project = Project(new NoteEvent(0, 1920, 60, 100));
        project.KeyRoot = 5; // F メジャー（♭系）
        project.ChordTrack.Add(new ChordRegion(0, 960, "F"));
        project.ChordTrack.Add(new ChordRegion(960, 960, "Bb7/D"));
        project.ChordTrack.Add(new ChordRegion(1920, 1920, "読めない"));
        project.ChordTrack.Add(new ChordRegion(1920 * 2, 1920, "Cadd9"));
        project.ChordTrack.Add(new ChordRegion(1920 * 6, 1920, "Dm"));  // 譜面（最小4小節＋1）より後ろ

        XDocument doc = Export(project);
        List<XElement> measures = Measures(doc);
        Assert.Equal(7, measures.Count);
        List<XElement> h1 = measures[0].Elements("harmony").ToList();
        Assert.Equal(2, h1.Count);
        Assert.Equal("F", h1[0].Element("root")!.Element("root-step")!.Value);
        Assert.Null(h1[0].Element("offset"));
        Assert.Equal("B", h1[1].Element("root")!.Element("root-step")!.Value);
        Assert.Equal("-1", h1[1].Element("root")!.Element("root-alter")!.Value);
        Assert.Equal("dominant", h1[1].Element("kind")!.Value);
        Assert.Equal("7", h1[1].Element("kind")!.Attribute("text")!.Value);
        Assert.Equal("D", h1[1].Element("bass")!.Element("bass-step")!.Value);
        Assert.Null(h1[1].Element("bass")!.Element("bass-alter"));
        Assert.Equal("960", h1[1].Element("offset")!.Value);

        Assert.Empty(measures[1].Elements("harmony"));                // 読めない名前は書かない
        XElement add9 = measures[2].Element("harmony")!;              // 小節休符の前
        Assert.Equal("9", add9.Element("degree")!.Element("degree-value")!.Value);
        Assert.Equal("add", add9.Element("degree")!.Element("degree-type")!.Value);
        Assert.Equal("D", measures[6].Element("harmony")!.Element("root")!.Element("root-step")!.Value);
        Assert.Equal("yes", Assert.Single(Notes(measures[6])).Element("rest")!.Attribute("measure")!.Value);
    }

    [Fact]
    public void U_MX_19_TAB譜_譜表とチューニングと弦_弾けない音は弦なし()
    {
        SequencerProject project = Project(
            new NoteEvent(0, 480, 40, 100),                       // 6弦開放
            new NoteEvent(480, 480, 64, 100) { TabString = 2 },   // 2弦5フレット
            new NoteEvent(960, 480, 30, 100));                    // 音域の外
        SequencerTrack track = project.Tracks[0];
        track.Notation.Clef = ClefMode.Treble8vb;
        track.Notation.TuningNotes = new List<int> { 63, 58, 54, 49, 44, 39 };   // 半音下げ（C メジャーなので ♯ 系の D# で書く）
        XDocument doc = Export(project, new MusicXmlExportOptions(TabTrack: track));
        XElement measure = Measures(doc)[0];
        XElement attributes = measure.Element("attributes")!;
        Assert.Equal("2", attributes.Element("staves")!.Value);
        XElement tabClef = attributes.Elements("clef").Single(c => c.Attribute("number")!.Value == "2");
        Assert.Equal("TAB", tabClef.Element("sign")!.Value);
        XElement details = attributes.Element("staff-details")!;
        Assert.Equal("2", details.Attribute("number")!.Value);
        Assert.Equal("6", details.Element("staff-lines")!.Value);
        List<XElement> tunings = details.Elements("staff-tuning").ToList();
        Assert.Equal(("1", "D", "1", "2"), (tunings[0].Attribute("line")!.Value, tunings[0].Element("tuning-step")!.Value, tunings[0].Element("tuning-alter")?.Value, tunings[0].Element("tuning-octave")!.Value));
        Assert.Equal(("6", "D", "1", "4"), (tunings[5].Attribute("line")!.Value, tunings[5].Element("tuning-step")!.Value, tunings[5].Element("tuning-alter")?.Value, tunings[5].Element("tuning-octave")!.Value));

        List<XElement> tabNotes = Notes(measure).Where(n => n.Element("staff")?.Value == "2" && n.Element("pitch") is not null).ToList();
        Assert.Equal(3, tabNotes.Count);
        XElement first = tabNotes[0].Element("notations")!.Element("technical")!;
        Assert.Equal(("6", "1"), (first.Element("string")!.Value, first.Element("fret")!.Value));
        XElement second = tabNotes[1].Element("notations")!.Element("technical")!;
        Assert.Equal(("2", "6"), (second.Element("string")!.Value, second.Element("fret")!.Value));
        Assert.Null(tabNotes[2].Element("notations"));
        Assert.All(tabNotes, n => Assert.Null(n.Element("stem")));
        Assert.All(Notes(measure).Where(n => n.Element("staff")?.Value == "1"), n => Assert.Null(n.Element("notations")?.Element("technical")));
    }

    [Fact]
    public void U_MX_20_TAB譜_大譜表なら3つ目の譜表_タイも書く()
    {
        SequencerProject project = Project(new NoteEvent(1440, 960, 72, 100), new NoteEvent(0, 480, 48, 100));
        SequencerTrack track = project.Tracks[0];
        track.Notation.Clef = ClefMode.Grand;
        XDocument doc = Export(project, new MusicXmlExportOptions(TabTrack: track));
        List<XElement> measures = Measures(doc);
        Assert.Equal("3", measures[0].Element("attributes")!.Element("staves")!.Value);
        Assert.Equal(2, measures[0].Elements("backup").Count());
        XElement tabTie = Notes(measures[0]).Last(n => n.Element("staff")!.Value == "3");
        Assert.Equal("start", tabTie.Element("notations")!.Element("tied")!.Attribute("type")!.Value);
        Assert.Null(tabTie.Element("accidental"));
        XElement tabStop = Notes(measures[1]).First(n => n.Element("staff")!.Value == "3");
        Assert.Equal("stop", tabStop.Element("tie")!.Attribute("type")!.Value);
    }

    [Fact]
    public void U_MX_21_TABのトラックが書き出すトラックにないなら付けない_指定のグリッドで揃える()
    {
        SequencerProject project = Project(new NoteEvent(10, 470, 60, 100));
        var drum = new SequencerTrack { IsDrum = true };
        project.Tracks.Add(drum);
        XDocument doc = Export(project, new MusicXmlExportOptions(GridTicks: 480, TabTrack: drum));
        XElement measure = Measures(doc)[0];
        Assert.Null(measure.Element("attributes")!.Element("staves"));
        Assert.Equal("480", Notes(measure)[0].Element("duration")!.Value);
    }

    [Fact]
    public void U_MX_22_ストリームは閉じない_小節数()
    {
        var ms = new MemoryStream();
        Assert.Equal(1, MusicXmlExporter.Export(Project(new NoteEvent(0, 480, 60, 100)), ms));
        Assert.True(ms.CanWrite);
        Assert.True(ms.Length > 0);
    }

    [Fact]
    public void U_MX_23_知らないスケールはメジャー扱い_TABのトラックが短ければ小節休符_フラット系のチューニング()
    {
        SequencerProject project = Project(new NoteEvent(0, 480, 64, 100));
        project.ScaleName = "知らないスケール";
        project.KeyRoot = 5;   // F メジャー（♭1つ）
        project.Tracks.Add(new SequencerTrack { Name = "長い", Notes = { new NoteEvent(1920 * 6, 480, 60, 100) } });
        SequencerTrack tab = project.Tracks[0];
        tab.Notation.TuningNotes = new List<int> { 63, 58, 54, 49, 44, 39 };
        XDocument doc = Export(project, new MusicXmlExportOptions(TabTrack: tab));
        List<XElement> measures = Measures(doc);
        XElement key = measures[0].Element("attributes")!.Element("key")!;
        Assert.Equal(("-1", "major"), (key.Element("fifths")!.Value, key.Element("mode")!.Value));
        XElement tuning = measures[0].Element("attributes")!.Element("staff-details")!.Element("staff-tuning")!;
        Assert.Equal(("E", "-1"), (tuning.Element("tuning-step")!.Value, tuning.Element("tuning-alter")!.Value));
        Assert.Equal(7, measures.Count);
        Assert.All(Notes(measures[6]), n => Assert.Equal("yes", n.Element("rest")!.Attribute("measure")!.Value));
        Assert.Equal(2, Notes(measures[6]).Count);   // 五線と TAB の小節休符
    }

    [Fact]
    public void U_TC_57_MusicXMLは拍子の変化点で小節の長さと拍子を変え_途中のテンポも書く()
    {
        // Issue #164：2 小節目から 3/4、3 小節目から 4/4 に戻す。テンポは 2 小節目の頭で 90、その 1 拍後で 100
        SequencerProject project = Project(new NoteEvent(0, 480, 60, 100), new NoteEvent(1920, 1440, 62, 100), new NoteEvent(5280, 480, 64, 100));
        project.Tracks.Add(new SequencerTrack { Name = "2つ目", Notes = { new NoteEvent(0, 480, 48, 100) } });
        project.MeterChanges.Add(new MeterChange(1, 3, 4));
        project.MeterChanges.Add(new MeterChange(2, 4, 4));
        project.TempoChanges.Add(new TempoChange(1920, 90));
        project.TempoChanges.Add(new TempoChange(2400, 100));
        project.TempoChanges.Add(new TempoChange(0, 60)); // 位置 0 の点（読み込み時の補正前）は最初のテンポと重ねて書かない
        XDocument doc = Export(project);

        List<XElement> first = Measures(doc);
        Assert.Equal(4, first.Count); // 最後の音の終わり 5760 を小節に切り上げて 4 小節
        static string? Time(XElement m) => m.Element("attributes")?.Element("time") is { } t ? $"{t.Element("beats")!.Value}/{t.Element("beat-type")!.Value}" : null;
        Assert.Equal(new[] { "4/4", "3/4", "4/4", null }, first.Select(Time));
        Assert.Null(first[1].Element("attributes")!.Element("divisions")); // 途中は拍子だけ

        // 3/4 の小節の長さは 1440（付点 2 分音符 1 つ）
        Assert.Equal(1440, Notes(first[1]).Sum(n => int.Parse(n.Element("duration")!.Value)));

        static List<(string Tempo, string? Offset)> Tempos(XElement m) =>
            m.Elements("direction").Select(d => (d.Element("sound")!.Attribute("tempo")!.Value, d.Element("offset")?.Value)).ToList();
        Assert.Equal(new[] { ("120", (string?)null) }, Tempos(first[0]));
        Assert.Equal(new[] { ("90", (string?)null), ("100", (string?)"480") }, Tempos(first[1]));
        Assert.Empty(Tempos(first[2]));

        // テンポは最初のパートだけ。拍子はすべてのパートに書く
        List<XElement> second = Measures(doc, 1);
        Assert.Equal(new[] { "4/4", "3/4", "4/4", null }, second.Select(Time));
        Assert.All(second, m => Assert.Empty(m.Elements("direction")));
    }
}
