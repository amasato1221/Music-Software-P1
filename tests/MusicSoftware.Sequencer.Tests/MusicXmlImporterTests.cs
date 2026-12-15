using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// MusicXmlImporter（MusicXML の読み込み）のテスト（U-MX-30〜）。
/// 条件の組み合わせは docs/tests/シーケンサー_テスト仕様書.md 3.24 の MCC 表。
/// </summary>
public class MusicXmlImporterTests
{
    private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE score-partwise PUBLIC \"-//Recordare//DTD MusicXML 4.0 Partwise//EN\" \"http://www.musicxml.org/dtds/partwise.dtd\">\n";

    /// <summary>1パートの楽譜（measures は measure 要素を並べた文字列）。</summary>
    private static string Score(string measures, string partName = "<part-name>ギター</part-name>") =>
        Head + $"<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\">{partName}</score-part></part-list><part id=\"P1\">{measures}</part></score-partwise>";

    private static string Note(string step, int octave, int duration, string extra = "", int alter = 0) =>
        $"<note><pitch><step>{step}</step>{(alter != 0 ? $"<alter>{alter}</alter>" : string.Empty)}<octave>{octave}</octave></pitch><duration>{duration}</duration>{extra}</note>";

    private static string Attr(string inner = "") => $"<attributes><divisions>1</divisions>{inner}</attributes>";

    private static MusicXmlImportResult Import(string xml) => MusicXmlImporter.Import(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    private static (long, long, int)[] Notes(MusicXmlImportResult r) => r.Track.Notes.Select(n => (n.StartTick, n.LengthTicks, n.Note)).ToArray();

    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in entries)
            {
                using Stream s = zip.CreateEntry(name).Open();
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                s.Write(bytes, 0, bytes.Length);
            }
        }

        return ms.ToArray();
    }

    [Fact]
    public void U_MX_30_基本_パート名_音符_休符_divisionsの換算()
    {
        string xml = Score("<measure number=\"1\">" + Attr() + Note("C", 4, 1) + "<note><rest/><duration>1</duration></note>" + Note("E", 4, 2) + "</measure>");
        MusicXmlImportResult r = Import(xml);
        Assert.Equal("ギター", r.Track.Name);
        Assert.Equal(new[] { (0L, 480L, 60), (960L, 960L, 64) }, Notes(r));
        Assert.Equal(1, r.PartCount);
        Assert.Empty(r.Notes);
        Assert.Null(r.Tempo);
        Assert.Null(r.Time);
        Assert.Null(r.Key);
        Assert.Empty(r.Chords);
        Assert.Equal(ClefMode.Auto, r.Track.Notation.Clef);
        Assert.Throws<ArgumentNullException>(() => MusicXmlImporter.Import(null!));
    }

    [Theory]
    [InlineData("", MusicXmlImporter.DefaultTrackName)]                       // part-name がない
    [InlineData("<part-name>  </part-name>", MusicXmlImporter.DefaultTrackName)]  // 空白だけ
    public void U_MX_31_パート名がないときの名前(string partName, string expected) =>
        Assert.Equal(expected, Import(Score("<measure>" + Attr() + Note("C", 4, 1) + "</measure>", partName)).Track.Name);

    [Fact]
    public void U_MX_32_複数パートは最初だけ_知らせる()
    {
        string xml = Head + "<score-partwise><part-list><score-part id=\"P1\"><part-name>A</part-name></score-part><score-part id=\"P2\"><part-name>B</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure>" + Attr() + Note("C", 4, 1) + "</measure></part><part id=\"P2\"><measure>" + Attr() + Note("G", 4, 1) + "</measure></part></score-partwise>";
        MusicXmlImportResult r = Import(xml);
        Assert.Equal("A", r.Track.Name);
        Assert.Equal(2, r.PartCount);
        Assert.Contains("2 パートのうち、最初のパートだけを読み込みました。", r.Notes);
        Assert.Single(r.Track.Notes);
    }

    [Theory]
    [InlineData("<score-timewise/>", "score-timewise")]
    [InlineData("<html/>", "MusicXML の楽譜ではありません")]
    [InlineData("<score-partwise><part-list/></score-partwise>", "パートがありません")]
    [InlineData("<score-partwise><part>", "MusicXML として読めません")]
    public void U_MX_33_読めないファイルはInvalidDataException(string xml, string message)
    {
        var ex = Assert.Throws<InvalidDataException>(() => Import(xml));
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public void U_MX_34_中身のないXDocumentは例外() =>
        Assert.Throws<InvalidDataException>(() => MusicXmlImporter.Read(new XDocument()));

    [Fact]
    public void U_MX_35_和音_backup_forward_小節の進み()
    {
        // 1小節目：C+E の和音（2拍）→ backup で戻って別の声部で G（1拍後から forward）
        // 2小節目：空（4/4 の1小節ぶん進む）、3小節目：A
        string m1 = "<measure>" + Attr("<time><beats>4</beats><beat-type>4</beat-type></time>") + Note("C", 4, 2) + Note("E", 4, 2, "<chord/>")
            + "<backup><duration>2</duration></backup><forward><duration>1</duration></forward>" + Note("G", 4, 1) + "<forward><duration>2</duration></forward></measure>";
        string xml = Score(m1 + "<measure/>" + "<measure>" + Note("A", 4, 4) + "</measure>");
        MusicXmlImportResult r = Import(xml);
        Assert.Equal(new[] { (0L, 960L, 60), (0L, 960L, 64), (480L, 480L, 67), (3840L, 1920L, 69) }, Notes(r));
        Assert.Equal((4, 4), r.Time);
    }

    [Fact]
    public void U_MX_36_弱起の小節は書いてある長さだけ進む_拍子がなければ4分の4で進む()
    {
        string pickup = Score("<measure implicit=\"yes\">" + Attr() + Note("G", 4, 1) + "</measure><measure>" + Note("C", 5, 4) + "</measure>");
        Assert.Equal(new[] { (0L, 480L, 67), (480L, 1920L, 72) }, Notes(Import(pickup)));

        string empty = Score("<measure>" + Attr() + "</measure><measure>" + Note("C", 5, 4) + "</measure>");
        Assert.Equal(1920L, Import(empty).Track.Notes[0].StartTick);
    }

    [Fact]
    public void U_MX_37_装飾音_キュー_打楽器_範囲外_長さ0は読まない()
    {
        string xml = Score("<measure>" + Attr()
            + "<note><grace/><pitch><step>D</step><octave>4</octave></pitch></note>"
            + "<note><cue/><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration></note>"
            + "<note><unpitched><display-step>C</display-step><display-octave>5</display-octave></unpitched><duration>1</duration></note>"
            + Note("C", 10, 1)
            + Note("X", 4, 1)
            + "<note><pitch><step>C</step><octave>4</octave></pitch><duration>0</duration></note>"
            + Note("E", 4, 1) + "</measure>");
        MusicXmlImportResult r = Import(xml);
        Assert.Equal(new[] { (1920L, 480L, 64) }, Notes(r));
        Assert.Contains("装飾音符は読み込んでいません。", r.Notes);
        Assert.Contains("音の高さのない音符（打楽器など）は読み込んでいません。", r.Notes);
        Assert.Contains("範囲外の高さの音符は読み込んでいません。", r.Notes);
    }

    [Fact]
    public void U_MX_38_タイでつなぐ_tie要素とtied記号_つながらないタイ()
    {
        string tieStart = "<tie type=\"start\"/>";
        string tieStop = "<tie type=\"stop\"/>";
        string tiedStart = "<notations><tied type=\"start\"/></notations>";
        string tiedStop = "<notations><tied type=\"stop\"/></notations>";
        string xml = Score("<measure>" + Attr()
            + Note("C", 4, 2, tieStart)                              // 0-2 → 次へ
            + Note("C", 4, 2, tieStop + tiedStart)                   // 2-4（続けてタイ）
            + "</measure><measure>"
            + Note("C", 4, 1, tiedStop)                              // 4-5 → 合わせて 5拍
            + Note("D", 4, 1, tieStop)                               // 前がないタイの終わり → 別の音
            + Note("E", 4, 1, tieStart)
            + "<note><rest/><duration>1</duration></note>"
            + "</measure><measure>"
            + Note("E", 4, 1, tieStop)                               // 前の E と離れている → 別の音
            + "</measure>");
        MusicXmlImportResult r = Import(xml);
        Assert.Equal(new[] { (0L, 2400L, 60), (2400L, 480L, 62), (2880L, 480L, 64), (3840L, 480L, 64) }, Notes(r));
    }

    [Fact]
    public void U_MX_39_強さは強さ属性から_なければ100()
    {
        string xml = Score("<measure>" + Attr() + "<note dynamics=\"50\"><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration></note>"
            + "<note dynamics=\"500\"><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration></note>"
            + Note("C", 4, 1) + "</measure>");
        Assert.Equal(new[] { 45, 127, 100 }, Import(xml).Track.Notes.Select(n => n.Velocity));
    }

    [Theory]
    [InlineData("<key><fifths>-3</fifths><mode>minor</mode></key>", 0, "マイナー")]   // C マイナー
    [InlineData("<key><fifths>2</fifths></key>", 2, "メジャー")]                       // D メジャー（mode なし）
    [InlineData("<key><fifths>9</fifths></key>", 1, "メジャー")]                       // 範囲外は 7（C#）に収める
    public void U_MX_40_調(string key, int root, string scale)
    {
        MusicXmlImportResult r = Import(Score("<measure>" + Attr(key) + Note("C", 4, 1) + "</measure>"));
        Assert.Equal(root, r.Key!.Value.Root);
        Assert.Equal(scale, r.Key.Value.Scale.Name);
    }

    [Fact]
    public void U_MX_41_途中の調と拍子_同じなら黙って_変われば知らせる()
    {
        string same = Score("<measure>" + Attr("<key><fifths>1</fifths></key><time><beats>3</beats><beat-type>4</beat-type></time>") + Note("C", 4, 3) + "</measure>"
            + "<measure><attributes><key><fifths>1</fifths></key><time><beats>3</beats><beat-type>4</beat-type></time></attributes>" + Note("C", 4, 3) + "</measure>");
        MusicXmlImportResult r1 = Import(same);
        Assert.Empty(r1.Notes);
        Assert.Equal((3, 4), r1.Time);

        string changed = Score("<measure>" + Attr("<key><fifths>1</fifths></key><time><beats>3</beats><beat-type>4</beat-type></time>") + Note("C", 4, 3) + "</measure>"
            + "<measure><attributes><key><fifths>2</fifths></key><time><beats>2</beats><beat-type>4</beat-type></time></attributes>" + Note("C", 4, 2) + "</measure>");
        MusicXmlImportResult r2 = Import(changed);
        Assert.Contains("途中の調の変更は読み込んでいません（最初の調を使います）。", r2.Notes);
        Assert.Contains("途中の拍子の変更は読み込んでいません（最初の拍子を使います）。", r2.Notes);
        Assert.Equal(7, r2.Key!.Value.Root);
        Assert.Equal((3, 4), r2.Time);
    }

    [Theory]
    [InlineData("<time><beats>3+2</beats><beat-type>8</beat-type></time>")]   // 分子が読めない
    [InlineData("<time><beats>4</beats><beat-type>3</beat-type></time>")]     // 使えない分母
    [InlineData("<time><beats>40</beats><beat-type>4</beat-type></time>")]    // 分子が大きすぎる
    [InlineData("<time><beats>0</beats><beat-type>4</beat-type></time>")]     // 分子が 0
    [InlineData("<time><beats>4</beats></time>")]                             // 分母がない
    public void U_MX_42_使えない拍子は読まない(string time)
    {
        MusicXmlImportResult r = Import(Score("<measure>" + Attr(time) + Note("C", 4, 1) + "</measure>"));
        Assert.Null(r.Time);
        Assert.Contains("使えない拍子のため、拍子は読み込んでいません。", r.Notes);
    }

    [Fact]
    public void U_MX_43_テンポ_directionとsound_最初のものだけ_0は読まない_範囲に収める()
    {
        string inDirection = Score("<measure>" + Attr() + "<direction><direction-type><words>x</words></direction-type><sound tempo=\"0\"/><sound tempo=\"88.5\"/></direction><sound tempo=\"140\"/>" + Note("C", 4, 1) + "</measure>");
        Assert.Equal(88.5, Import(inDirection).Tempo);
        string direct = Score("<measure>" + Attr() + "<sound tempo=\"500\"/>" + Note("C", 4, 1) + "</measure>");
        Assert.Equal(SequencerProject.MaxTempo, Import(direct).Tempo);
        string noTempo = Score("<measure>" + Attr() + "<sound dynamics=\"80\"/>" + Note("C", 4, 1) + "</measure>");
        Assert.Null(Import(noTempo).Tempo);
    }

    [Fact]
    public void U_MX_44_コード名_位置とoffset_長さ_同じ位置は後のもの_読めないものは知らせる()
    {
        string harmony(string step, string kind, string extra = "") => $"<harmony><root><root-step>{step}</root-step></root><kind>{kind}</kind>{extra}</harmony>";
        string xml = Score("<measure>" + Attr("<time><beats>4</beats><beat-type>4</beat-type></time>")
            + harmony("C", "major") + harmony("A", "minor")                          // 同じ位置 → Am
            + Note("C", 4, 2)
            + harmony("G", "dominant", "<offset>1</offset>")                          // 2拍目＋1拍
            + harmony("F", "major", "<bass><bass-step>A</bass-step></bass>").Replace("<root><root-step>F</root-step></root>", string.Empty)   // ルートなし → 読まない
            + harmony("D", "謎")                                                      // 読めない
            + Note("D", 4, 2)
            + "</measure><measure>" + harmony("F", "major", "<bass><bass-step>A</bass-step></bass>") + Note("F", 4, 4) + "</measure>");
        MusicXmlImportResult r = Import(xml);
        Assert.Equal(new[] { (0L, 1440L, "Am"), (1440L, 480L, "G7"), (1920L, 1920L, "F/A") }, r.Chords.Select(c => (c.StartTick, c.LengthTicks, c.Name)));
        Assert.Contains("読めないコード名は読み込んでいません。", r.Notes);
    }

    [Fact]
    public void U_MX_45_最後のコードは曲の終わりまで_少なくとも1小節()
    {
        string xml = Score("<measure>" + Attr() + Note("C", 4, 4) + "<harmony><root><root-step>C</root-step></root><kind>major</kind></harmony></measure>");
        ChordRegion c = Assert.Single(Import(xml).Chords);
        Assert.Equal((1920L, 1920L), (c.StartTick, c.LengthTicks));
    }

    [Theory]
    [InlineData("<clef><sign>G</sign><line>2</line></clef>", ClefMode.Treble)]
    [InlineData("<clef><sign>G</sign><line>2</line><clef-octave-change>-1</clef-octave-change></clef>", ClefMode.Treble8vb)]
    [InlineData("<clef><sign>F</sign><line>4</line></clef>", ClefMode.Bass)]
    [InlineData("<staves>2</staves><clef number=\"1\"><sign>G</sign></clef><clef number=\"2\"><sign>F</sign></clef>", ClefMode.Grand)]
    [InlineData("<staves>2</staves><clef number=\"1\"><sign>G</sign></clef><clef number=\"2\"><sign>G</sign></clef>", ClefMode.Auto)]   // ト音2つ
    [InlineData("<staves>2</staves><clef number=\"1\"><sign>F</sign></clef><clef number=\"2\"><sign>G</sign></clef>", ClefMode.Auto)]   // ヘ音が上
    [InlineData("<clef><sign>TAB</sign><line>5</line></clef>", ClefMode.Treble8vb)]   // TAB だけ
    [InlineData("<clef><sign>C</sign><line>3</line></clef>", ClefMode.Auto)]          // ハ音記号
    [InlineData("<clef><line>2</line></clef>", ClefMode.Auto)]                         // sign がない
    [InlineData("", ClefMode.Auto)]                                                    // 書いてない
    public void U_MX_46_音部記号(string clef, ClefMode expected) =>
        Assert.Equal(expected, Import(Score("<measure>" + Attr(clef) + Note("C", 4, 1) + "</measure>")).Track.Notation.Clef);

    private static string TabStaff(int lines, string tunings, int number = 1, bool withLines = true) =>
        $"<staff-details number=\"{number}\">{(withLines ? $"<staff-lines>{lines}</staff-lines>" : string.Empty)}{tunings}</staff-details>";

    private static string Tuning(int line, string step, int octave, int alter = 0) =>
        $"<staff-tuning line=\"{line}\"><tuning-step>{step}</tuning-step>{(alter != 0 ? $"<tuning-alter>{alter}</tuning-alter>" : string.Empty)}<tuning-octave>{octave}</tuning-octave></staff-tuning>";

    private static readonly string Bass4 = Tuning(1, "E", 1) + Tuning(2, "A", 1) + Tuning(3, "D", 2) + Tuning(4, "G", 2);

    [Fact]
    public void U_MX_47_チューニング_プリセットに合う_合わなければカスタム()
    {
        MusicXmlImportResult r = Import(Score("<measure>" + Attr("<clef><sign>TAB</sign></clef>" + TabStaff(4, Bass4)) + Note("E", 1, 1, "<notations><technical><string>4</string><fret>0</fret></technical></notations>") + "</measure>"));
        Assert.Equal(new[] { 43, 38, 33, 28 }, r.Track.Notation.TuningNotes);
        Assert.Equal("ベース 4弦", r.Track.Notation.TuningName);
        Assert.Equal(4, r.Track.Notes[0].TabString);

        string custom = Tuning(1, "E", 1, -1) + Tuning(2, "A", 1) + Tuning(3, "D", 2) + Tuning(4, "G", 2);
        MusicXmlImportResult c = Import(Score("<measure>" + Attr(TabStaff(4, custom, withLines: false)) + Note("C", 4, 1) + "</measure>"));
        Assert.Equal(new[] { 43, 38, 33, 27 }, c.Track.Notation.TuningNotes);
        Assert.Equal(TabTunings.CustomName, c.Track.Notation.TuningName);
    }

    [Theory]
    [InlineData(4)]    // 線は4本なのに3本しか書いていない → 読まない
    [InlineData(3)]    // 3本（4～8本でない）→ 読まない
    public void U_MX_48_使えないチューニングは既定のまま(int lines)
    {
        // 読めない音名の行（9本目）と、何本目かのない行は数えない
        string tunings = Tuning(1, "E", 2) + Tuning(2, "A", 2) + Tuning(3, "D", 3)
            + "<staff-tuning><tuning-step>G</tuning-step><tuning-octave>3</tuning-octave></staff-tuning>"
            + "<staff-tuning line=\"9\"><tuning-step>Q</tuning-step><tuning-octave>2</tuning-octave></staff-tuning>";
        MusicXmlImportResult r = Import(Score("<measure>" + Attr(TabStaff(lines, tunings)) + Note("C", 4, 1) + "</measure>"));
        Assert.Equal(TabTunings.GuitarStandard.OpenNotes, r.Track.Notation.TuningNotes);
        Assert.Equal(TabTunings.GuitarStandard.Name, r.Track.Notation.TuningName);
    }

    [Fact]
    public void U_MX_49_五線とTABが両方なら五線の音を使い_TABから弦をもらう()
    {
        string attrs = "<staves>2</staves><clef number=\"1\"><sign>G</sign><clef-octave-change>-1</clef-octave-change></clef><clef number=\"2\"><sign>TAB</sign></clef>" + TabStaff(4, Bass4, 2);
        string xml = Score("<measure>" + Attr(attrs)
            + Note("A", 1, 1, "<staff>1</staff>") + Note("D", 2, 1, "<staff>1</staff>") + Note("G", 2, 1, "<staff>1</staff><notations><technical><string>9</string></technical></notations>")
            + "<backup><duration>3</duration></backup>"
            + Note("A", 1, 1, "<staff>2</staff><notations><technical><string>4</string><fret>5</fret></technical></notations>")
            + Note("D", 2, 1, "<staff>2</staff>")
            + Note("G", 2, 1, "<staff>2</staff><notations><technical><string>1</string><fret>0</fret></technical></notations>")
            + "</measure>");
        MusicXmlImportResult r = Import(xml);
        Assert.Equal(3, r.Track.Notes.Count);
        Assert.Equal(new int?[] { 4, null, null }, r.Track.Notes.Select(n => n.TabString));   // 3つ目は五線に書いた範囲外の弦（9）が優先され、捨てる
        Assert.Equal(ClefMode.Treble8vb, r.Track.Notation.Clef);
    }

    [Fact]
    public void U_MX_50_圧縮したMusicXML_containerのrootfile_なければ最初のxml()
    {
        string score = Score("<measure>" + Attr() + Note("C", 4, 1) + "</measure>");
        string container = "<?xml version=\"1.0\"?><container><rootfiles><rootfile full-path=\"score/song.musicxml\"/></rootfiles></container>";
        byte[] withContainer = Zip(("META-INF/container.xml", container), ("other.xml", "<x/>"), ("score/song.musicxml", score));
        Assert.Single(MusicXmlImporter.Import(new MemoryStream(withContainer)).Track.Notes);

        byte[] noContainer = Zip(("readme.txt", "x"), ("META-INF/a.xml", "<x/>"), ("song.xml", score));
        Assert.Single(MusicXmlImporter.Import(new MemoryStream(noContainer)).Track.Notes);

        byte[] wrongPath = Zip(("META-INF/container.xml", container), ("song.MUSICXML", score));
        Assert.Single(MusicXmlImporter.Import(new MemoryStream(wrongPath)).Track.Notes);

        byte[] noRootfile = Zip(("META-INF/container.xml", "<container/>"), ("song.musicxml", score));
        Assert.Single(MusicXmlImporter.Import(new MemoryStream(noRootfile)).Track.Notes);
    }

    [Fact]
    public void U_MX_51_圧縮したMusicXML_楽譜がない_大きすぎる()
    {
        var ex = Assert.Throws<InvalidDataException>(() => MusicXmlImporter.Import(new MemoryStream(Zip(("readme.txt", "x")))));
        Assert.Contains("楽譜のファイルが見つかりません", ex.Message);

        byte[] zip = Zip(("song.musicxml", Score("<measure/>")));
        var big = Assert.Throws<InvalidDataException>(() => MusicXmlImporter.LoadCompressed(new MemoryStream(zip), 10));
        Assert.Contains("大きすぎます", big.Message);
    }

    [Theory]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00 }, true)]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x05 }, false)]
    [InlineData(new byte[] { 0x50, 0x4C, 0x03, 0x04 }, false)]
    [InlineData(new byte[] { 0x51, 0x4B, 0x03, 0x04 }, false)]
    [InlineData(new byte[] { 0x50, 0x4B, 0x04, 0x04 }, false)]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03 }, false)]
    public void U_MX_52_ZIPの印(byte[] head, bool expected)
    {
        var ms = new MemoryStream(head);
        Assert.Equal(expected, MusicXmlImporter.IsZip(ms));
        Assert.Equal(0, ms.Position);
    }

    [Theory]
    [InlineData(0, false, 0, "メジャー")]
    [InlineData(-1, false, 5, "メジャー")]
    [InlineData(3, true, 6, "マイナー")]     // A メジャーの平行調 F# マイナー
    [InlineData(-7, false, 11, "メジャー")]  // C♭ = B
    public void U_MX_53_調号から主音とスケール(int fifths, bool minor, int root, string scale)
    {
        (int r, ScaleType s) = MusicXmlImporter.KeyFromFifths(fifths, minor);
        Assert.Equal((root, scale), (r, s.Name));
    }

    [Theory]
    [InlineData("C", 0.0, 4, 60)]
    [InlineData("b", -1.0, 3, 58)]
    [InlineData("C", 0.0, -1, 0)]
    [InlineData("G", 0.0, 9, 127)]
    [InlineData("G", 1.0, 9, null)]     // 128 は範囲外
    [InlineData("C", -1.0, -1, null)]   // -1 は範囲外
    [InlineData("H", 0.0, 4, null)]
    [InlineData(null, 0.0, 4, null)]
    [InlineData("C", 0.0, null, null)]
    public void U_MX_54_音の高さ(string? step, double alter, int? octave, int? expected) =>
        Assert.Equal(expected, MusicXmlImporter.MidiOf(step, alter, octave));

    [Fact]
    public void U_MX_55_divisionsが0や負は読み飛ばす_途中で変えられる()
    {
        string xml = Score("<measure><attributes><divisions>0</divisions></attributes>" + Note("C", 4, 1) + "<attributes><divisions>2</divisions></attributes>" + Note("D", 4, 1) + "</measure>");
        Assert.Equal(new[] { (0L, 480L, 60), (480L, 240L, 62) }, Notes(Import(xml)));
    }

    [Fact]
    public void U_MX_56_書き出して読み込むと同じ譜面になる()
    {
        var project = new SequencerProject { Tempo = 100, Numerator = 3, Denominator = 4, KeyRoot = 9, ScaleName = Scales.NaturalMinor.Name };
        var track = new SequencerTrack { Name = "ギター" };
        track.Notation.Clef = ClefMode.Treble8vb;
        track.Notation.TuningName = "ギター Drop D";
        track.Notation.TuningNotes = new List<int> { 64, 59, 55, 50, 45, 38 };
        track.Notes.AddRange(new[]
        {
            new NoteEvent(0, 480, 45, 100),
            new NoteEvent(0, 480, 52, 100),
            new NoteEvent(480, 1440, 57, 100) { TabString = 4 },   // 小節をまたぐ（タイ）
            new NoteEvent(1920, 240, 61, 100),
        });
        project.Tracks.Add(track);
        project.ChordTrack.Add(new ChordRegion(0, 1440, "Am"));
        project.ChordTrack.Add(new ChordRegion(1440, 1440, "E7/G#"));

        var ms = new MemoryStream();
        MusicXmlExporter.Export(project, ms, new MusicXmlExportOptions(TabTrack: track, Title: "往復"));
        MusicXmlImportResult r = MusicXmlImporter.Import(new MemoryStream(ms.ToArray()));

        Assert.Equal(track.Notes.Select(n => (n.StartTick, n.LengthTicks, n.Note)), Notes(r));
        Assert.Equal(new int?[] { 5, 4, 4, 3 }, r.Track.Notes.Select(n => n.TabString));
        Assert.Equal(ClefMode.Treble8vb, r.Track.Notation.Clef);
        Assert.Equal("ギター Drop D", r.Track.Notation.TuningName);
        Assert.Equal(100, r.Tempo);
        Assert.Equal((3, 4), r.Time);
        Assert.Equal((9, "マイナー"), (r.Key!.Value.Root, r.Key.Value.Scale.Name));
        Assert.Equal(new[] { (0L, 1440L, "Am"), (1440L, 1440L, "E7/G#") }, r.Chords.Select(c => (c.StartTick, c.LengthTicks, c.Name)));
        Assert.Empty(r.Notes);
    }

    [Fact]
    public void U_MX_57_part_listがない_fifthsのないkeyは読まない()
    {
        string xml = Head + "<score-partwise><part id=\"P1\"><measure>" + Attr("<key><mode>minor</mode></key>") + Note("C", 4, 1) + "</measure></part></score-partwise>";
        MusicXmlImportResult r = Import(xml);
        Assert.Equal(MusicXmlImporter.DefaultTrackName, r.Track.Name);
        Assert.Null(r.Key);
    }

    [Fact]
    public void U_MX_58_弦の番号が0なら使わない()
    {
        MusicXmlImportResult r = Import(Score("<measure>" + Attr() + Note("E", 4, 1, "<notations><technical><string>0</string></technical></notations>") + "</measure>"));
        Assert.Null(r.Track.Notes[0].TabString);
    }

    [Fact]
    public void U_MX_59_コードの追加音_addだけ使う_読めない番号は飛ばす()
    {
        string degree(string value, string type) => $"<degree><degree-value>{value}</degree-value><degree-alter>0</degree-alter><degree-type>{type}</degree-type></degree>";
        string harmony(string kind, string degrees) => $"<harmony><root><root-step>D</root-step><root-alter>1</root-alter></root><kind>{kind}</kind><bass><bass-step>A</bass-step><bass-alter>1</bass-alter></bass>{degrees}</harmony>";
        string xml = Score("<measure>" + Attr("<time><beats>4</beats><beat-type>4</beat-type></time>")
            + harmony("suspended-fourth", degree("5", "alter") + degree("7", "add")) + Note("C", 4, 1)
            + harmony("major", degree("x", "add")) + Note("C", 4, 1)
            + "<harmony><root><root-step>E</root-step></root><kind>major</kind><degree><degree-value>9</degree-value></degree></harmony>" + Note("C", 4, 2)
            + "</measure>");
        Assert.Equal(new[] { "D#7sus4/A#", "D#/A#", "E" }, Import(xml).Chords.Select(c => c.Name));

        // root-step のない root は読めないコード名
        string noStep = Score("<measure>" + Attr() + "<harmony><root/><kind>major</kind></harmony>" + Note("C", 4, 1) + "</measure>");
        MusicXmlImportResult r = Import(noStep);
        Assert.Empty(r.Chords);
        Assert.Contains("読めないコード名は読み込んでいません。", r.Notes);
    }

    [Theory]
    [InlineData("<beats>4</beats>", "<beats>3</beats><beat-type>4</beat-type>")]                              // 最初が読めない → 後で読める
    [InlineData("<beats>3</beats><beat-type>4</beat-type>", "<beats>4</beats>")]                              // 最初が読める → 後で読めない
    [InlineData("<beats>4</beats>", "<beats>5</beats>")]                                                      // どちらも読めない（同じ扱い）
    public void U_MX_59b_途中の拍子の変更_読めない拍子との組み合わせ(string first, string second)
    {
        string xml = Score("<measure>" + Attr($"<time>{first}</time>") + Note("C", 4, 1) + "</measure><measure><attributes><time>" + second + "</time></attributes>" + Note("C", 4, 1) + "</measure>");
        MusicXmlImportResult r = Import(xml);
        bool bothBad = !first.Contains("beat-type") && !second.Contains("beat-type");
        Assert.Equal(!bothBad, r.Notes.Contains("途中の拍子の変更は読み込んでいません（最初の拍子を使います）。"));
    }
}
