using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>譜面の組み立て（ScoreBuilder）と配置（ScoreLayout）のテスト。</summary>
public class ScoreTests
{
    private static (SequencerProject Project, SequencerTrack Track) Create(params NoteEvent[] notes)
    {
        var project = SequencerProject.CreateDefault();
        project.Tracks[0].Notes.AddRange(notes);
        return (project, project.Tracks[0]);
    }

    private static ScoreDocument Build(params NoteEvent[] notes)
    {
        var (project, track) = Create(notes);
        return ScoreBuilder.Build(project, track);
    }

    // ---- ScoreBuilder ----

    [Fact]
    public void 空のトラック_4小節の全休符_ト音記号()
    {
        ScoreDocument doc = Build();
        Assert.Equal(new[] { StaffKind.Treble }, doc.Staves);
        Assert.Equal(ScoreBuilder.MinMeasures, doc.Measures.Count);
        Assert.All(doc.Measures, m => Assert.True(Assert.Single(m.Staves[0]).IsMeasureRest));
        Assert.Equal(new long[] { 0 }, doc.Measures[0].Columns);
        Assert.Equal(TabTunings.GuitarStandard.OpenNotes, doc.Tuning);
        Assert.Equal(120, doc.GridTicks);
        Assert.Equal(4, doc.Numerator);
        Assert.Equal(4, doc.Denominator);
        Assert.Throws<ArgumentNullException>(() => ScoreBuilder.Build(null!, new SequencerTrack()));
        Assert.Throws<ArgumentNullException>(() => ScoreBuilder.Build(new SequencerProject(), null!));
    }

    [Fact]
    public void 音符と休符_位置と長さ()
    {
        // 2拍目に4分音符 C5、3拍目から付点4分 E4
        var c5 = new NoteEvent(480, 480, 72, 100);
        var e4 = new NoteEvent(960, 720, 64, 100);
        ScoreDocument doc = Build(c5, e4);
        var m = doc.Measures[0].Staves[0];
        Assert.Equal(4, m.Count);
        Assert.True(m[0].IsRest);
        Assert.Equal("4分", m[0].Duration.Label);
        Assert.Equal(5, m[1].Heads[0].Position);
        Assert.False(m[1].StemUp);
        Assert.Equal("付点4分", m[2].Duration.Label);
        Assert.Equal(0, m[2].Heads[0].Position);
        Assert.True(m[2].StemUp);
        Assert.Equal("8分", m[3].Duration.Label);
        Assert.True(m[3].IsRest);
        Assert.Equal(new long[] { 0, 480, 960, 1680 }, doc.Measures[0].Columns);
        Assert.Equal(4, doc.Measures.Count);
    }

    [Fact]
    public void 小節をまたぐ音はタイでつなぐ()
    {
        var n = new NoteEvent(1440, 960, 67, 100);
        ScoreDocument doc = Build(n);
        ScoreElement last = doc.Measures[0].Staves[0][^1];
        ScoreElement next = doc.Measures[1].Staves[0][0];
        Assert.True(last.TieToNext);
        Assert.False(last.Heads[0].TiedFromPrevious);
        Assert.True(next.Heads[0].TiedFromPrevious);
        Assert.False(next.TieToNext);
        Assert.Equal(1920, next.StartTick);
    }

    [Fact]
    public void 書けない長さは分けてタイ_重なる音は次の開始で区切る()
    {
        // 5/16 の長さ（4分＋16分）
        var a = new NoteEvent(0, 600, 60, 100);

        // 長い音の途中で次の音が始まる
        var b = new NoteEvent(960, 960, 62, 100);
        var c = new NoteEvent(1440, 240, 65, 100);
        ScoreDocument doc = Build(a, b, c);
        var m = doc.Measures[0].Staves[0];
        Assert.Equal("4分", m[0].Duration.Label);
        Assert.True(m[0].TieToNext);
        Assert.Equal("16分", m[1].Duration.Label);
        Assert.True(m[1].Heads[0].TiedFromPrevious);
        Assert.Equal(960, m[3].StartTick);
        Assert.Equal("4分", m[3].Duration.Label);
        Assert.Equal(1440, m[4].StartTick);
    }

    [Fact]
    public void 和音_同時の音はまとめる_グリッドに揃える()
    {
        var notes = new[] { new NoteEvent(5, 470, 60, 100), new NoteEvent(0, 480, 64, 100), new NoteEvent(0, 480, 67, 100) };
        ScoreDocument doc = Build(notes);
        ScoreElement e = doc.Measures[0].Staves[0][0];
        Assert.Equal(3, e.Heads.Count);
        Assert.Equal(new[] { -2, 0, 2 }, e.Heads.Select(h => h.Position));
        Assert.Equal(0, e.StartTick);
    }

    [Fact]
    public void グリッド_選べない値は16分()
    {
        var (project, track) = Create(new NoteEvent(130, 480, 60, 100));
        Assert.Equal(120, ScoreBuilder.Build(project, track, 160).GridTicks);
        ScoreDocument quarter = ScoreBuilder.Build(project, track, 480);
        Assert.Equal(480, quarter.GridTicks);
        Assert.Equal(0, quarter.Measures[0].Staves[0][0].StartTick);
    }

    [Fact]
    public void 臨時記号_小節の中で一度だけ_調号と違うとき()
    {
        // ハ長調：F#4, F#4, F4, 次の小節で F#4
        var notes = new[]
        {
            new NoteEvent(0, 480, 66, 100), new NoteEvent(480, 480, 66, 100), new NoteEvent(960, 480, 65, 100),
            new NoteEvent(1920, 480, 66, 100),
        };
        ScoreDocument doc = Build(notes);
        var m0 = doc.Measures[0].Staves[0];
        Assert.Equal(Accidental.Sharp, m0[0].Heads[0].Accidental);
        Assert.Equal(Accidental.None, m0[1].Heads[0].Accidental);
        Assert.Equal(Accidental.Natural, m0[2].Heads[0].Accidental);
        Assert.Equal(Accidental.Sharp, doc.Measures[1].Staves[0][0].Heads[0].Accidental);
    }

    [Fact]
    public void 臨時記号_ト長調の_F_にはナチュラル_タイの続きには付けない()
    {
        var (project, track) = Create(new NoteEvent(0, 480, 65, 100), new NoteEvent(1440, 960, 70, 100));
        project.KeyRoot = 7;
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        Assert.Equal(1, doc.Fifths);
        Assert.Equal(Accidental.Natural, doc.Measures[0].Staves[0][0].Heads[0].Accidental);
        Assert.Equal(Accidental.Sharp, doc.Measures[0].Staves[0][^1].Heads[0].Accidental);
        Assert.Equal(Accidental.None, doc.Measures[1].Staves[0][0].Heads[0].Accidental);
    }

    [Fact]
    public void 臨時記号_フラット()
    {
        var elements = new List<ScoreElement>
        {
            new()
            {
                Duration = NoteDurations.Quarter,
                Heads = new[] { new ScoreHead { Source = new NoteEvent(), Pitch = PitchSpeller.Spell(63, -1), Position = 4 } },
            },
        };
        ScoreBuilder.MarkAccidentals(elements, -1);
        Assert.Equal(Accidental.Flat, elements[0].Heads[0].Accidental);
    }

    [Theory]
    [InlineData(ClefMode.Treble, 48, StaffKind.Treble)]
    [InlineData(ClefMode.Treble8vb, 48, StaffKind.Treble8vb)]
    [InlineData(ClefMode.Bass, 72, StaffKind.Bass)]
    [InlineData(ClefMode.Auto, 59, StaffKind.Bass)]
    [InlineData(ClefMode.Auto, 60, StaffKind.Treble)]
    public void 音部記号の選び方(ClefMode clef, int note, StaffKind expected)
    {
        var (project, track) = Create(new NoteEvent(0, 480, note, 100));
        track.Notation.Clef = clef;
        Assert.Equal(new[] { expected }, ScoreBuilder.Build(project, track).Staves);
    }

    [Fact]
    public void 大譜表_C4で分ける()
    {
        var (project, track) = Create(new NoteEvent(0, 480, 60, 100), new NoteEvent(0, 480, 59, 100));
        track.Notation.Clef = ClefMode.Grand;
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        Assert.Equal(new[] { StaffKind.Treble, StaffKind.Bass }, doc.Staves);
        Assert.Equal(60, doc.Measures[0].Staves[0][0].Heads.Single().Source.Note);
        Assert.Equal(59, doc.Measures[0].Staves[1][0].Heads.Single().Source.Note);
        Assert.Equal(-2, doc.Measures[0].Staves[0][0].Heads[0].Position);
        Assert.Equal(9, doc.Measures[0].Staves[1][0].Heads[0].Position);
    }

    [Fact]
    public void ギター用ト音記号は1オクターブ上に書く_位置から実音に戻せる()
    {
        Assert.Equal(52, ScoreBuilder.WrittenNote(StaffKind.Treble, 52));
        Assert.Equal(64, ScoreBuilder.WrittenNote(StaffKind.Treble8vb, 52));
        Assert.Equal(52, ScoreBuilder.NoteAt(StaffKind.Treble8vb, 0, 0));
        Assert.Equal(64, ScoreBuilder.NoteAt(StaffKind.Treble, 0, 0));
        Assert.Equal(43, ScoreBuilder.NoteAt(StaffKind.Bass, 0, 0));
        Assert.Equal(66, ScoreBuilder.NoteAt(StaffKind.Treble, 1, 1));
        Assert.Equal(127, ScoreBuilder.NoteAt(StaffKind.Treble, 100, 0));
        Assert.Equal(0, ScoreBuilder.NoteAt(StaffKind.Bass, -100, 0));
        Assert.Equal(ScoreBuilder.BassBottomLine, ScoreBuilder.BottomLineOf(StaffKind.Bass));
        Assert.Equal(ScoreBuilder.TrebleBottomLine, ScoreBuilder.BottomLineOf(StaffKind.Treble8vb));
    }

    [Fact]
    public void TAB_弦とフレット_弾けない音はnull_チューニングが不正なら標準()
    {
        var a = new NoteEvent(0, 480, 64, 100);
        var low = new NoteEvent(480, 480, 10, 100);
        var (project, track) = Create(a, low);
        track.Notation.TuningNotes = new List<int> { 1, 2 };
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        Assert.Equal(TabTunings.GuitarStandard.OpenNotes, doc.Tuning);
        Assert.Equal(new FretPosition(1, 0), doc.Measures[0].TabNotes[0].Position);
        Assert.Null(doc.Measures[0].TabNotes[1].Position);
    }

    [Fact]
    public void TAB_ベース4弦()
    {
        var (project, track) = Create(new NoteEvent(0, 480, 28, 100));
        track.Notation.TuningNotes = new List<int>(TabTunings.Find("ベース 4弦")!.OpenNotes);
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        Assert.Equal(4, doc.Tuning.Count);
        Assert.Equal(new FretPosition(4, 0), doc.Measures[0].TabNotes[0].Position);
    }

    [Fact]
    public void コードダイアグラム_小節に入る_列になる_小節数を伸ばす()
    {
        var (project, track) = Create();
        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(1920 * 6 + 480, "C", new[] { 0, 1, 0, 2, 3, -1 }));
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        Assert.Equal(8, doc.Measures.Count);
        Assert.Single(doc.Measures[6].Diagrams);
        Assert.Equal(new long[] { 1920 * 6, (1920 * 6) + 480 }, doc.Measures[6].Columns);
    }

    [Fact]
    public void 拍子_3拍子_設定がない古いトラック()
    {
        var (project, track) = Create(new NoteEvent(0, 1440, 60, 100));
        project.Numerator = 3;
        track.Notation = null!;
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        Assert.Equal(3, doc.Numerator);
        Assert.Equal(1440, doc.Measures[0].EndTick);
        Assert.Equal("付点2分", doc.Measures[0].Staves[0][0].Duration.Label);
        Assert.True(doc.Measures[1].Staves[0][0].IsMeasureRest);
    }

    [Fact]
    public void 符幹の向き()
    {
        // 第3線（B4、位置4）は下向き、それより下は上向き
        ScoreDocument doc = Build(new NoteEvent(0, 480, 71, 100), new NoteEvent(480, 480, 69, 100));
        Assert.False(doc.Measures[0].Staves[0][0].StemUp);
        Assert.True(doc.Measures[0].Staves[0][1].StemUp);
    }

    // ---- ScoreLayout ----

    [Fact]
    public void 配置_幅に入るだけ並べて折り返す_最後の段以外は広げる()
    {
        var notes = Enumerable.Range(0, 64).Select(i => new NoteEvent(i * 240, 240, 60 + (i % 12), 100)).ToArray();
        ScoreDocument doc = Build(notes);
        ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(600, ScoreView.Score));
        Assert.True(layout.Systems.Count >= 2);
        Assert.Equal(doc.Measures.Count, layout.Systems.Sum(s => s.Measures.Count));
        foreach (SystemLayout s in layout.Systems.Take(layout.Systems.Count - 1))
        {
            Assert.Equal(600 - 16, s.Right, 3);
        }

        Assert.True(layout.Systems[^1].Right <= 600 - 16 + 0.001);
        Assert.True(layout.Systems[0].ShowTimeSignature);
        Assert.False(layout.Systems[1].ShowTimeSignature);
        Assert.Single(layout.Systems[0].StaffTops);
        Assert.Null(layout.Systems[0].TabTop);
        Assert.Null(layout.Systems[0].DiagramTop);
        Assert.Equal(layout.Systems[^1].Top + layout.Systems[^1].Height + 16, layout.TotalHeight, 6);
        Assert.True(layout.ShowStaves);
        Assert.False(layout.ShowTab);
    }

    [Fact]
    public void 配置_狭すぎる幅でも1小節は置く_縮める()
    {
        ScoreDocument doc = Build(new NoteEvent(0, 120, 60, 100));
        ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(50, ScoreView.ScoreAndTab));
        Assert.Equal(doc.Measures.Count, layout.Systems.Count);
        Assert.All(layout.Systems, s => Assert.Single(s.Measures));
        Assert.NotNull(layout.Systems[0].TabTop);
        Assert.Throws<ArgumentNullException>(() => ScoreLayout.Compute(null!, new ScoreLayoutOptions(50, ScoreView.Score)));
        Assert.Throws<ArgumentNullException>(() => ScoreLayout.Compute(doc, null!));
    }

    [Fact]
    public void 配置_TABだけ_大譜表とTAB_ダイアグラムの欄()
    {
        var (project, track) = Create(new NoteEvent(0, 480, 72, 100), new NoteEvent(0, 480, 48, 100));
        track.Notation.Clef = ClefMode.Grand;
        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(0, "C", new[] { 0, 1, 0, 2, 3, -1 }));
        ScoreDocument doc = ScoreBuilder.Build(project, track);

        ScoreLayout tabOnly = ScoreLayout.Compute(doc, new ScoreLayoutOptions(2000, ScoreView.Tab));
        Assert.Empty(tabOnly.Systems[0].StaffTops);
        Assert.Equal(16 + (8 * 8) + (3 * 8), tabOnly.Systems[0].TabTop);
        Assert.False(tabOnly.ShowStaves);
        Assert.True(tabOnly.ShowTab);

        ScoreLayout both = ScoreLayout.Compute(doc, new ScoreLayoutOptions(2000, ScoreView.ScoreAndTab));
        SystemLayout s = both.Systems[0];
        Assert.Equal(16, s.DiagramTop);
        Assert.Equal(2, s.StaffTops.Count);
        Assert.Equal(s.StaffTops[0] + (11 * 8), s.StaffTops[1]);
        Assert.Equal(s.StaffTops[1] + (8 * 8), s.TabTop);
        Assert.Equal(132, both.HeadY(100, 0));
        Assert.Equal(124, both.StringY(100, 3));
        Assert.Equal(12, both.TabSpacing);
    }

    [Fact]
    public void 配置_列の位置とティックの変換()
    {
        ScoreDocument doc = Build(new NoteEvent(0, 480, 60, 100), new NoteEvent(960, 480, 62, 100));
        ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(3000, ScoreView.Score));
        MeasureLayout m = layout.Systems[0].Measures[0];
        double x0 = m.XOf(0);
        double x2 = m.XOf(960);
        Assert.True(x2 > x0);
        Assert.Equal(x0, m.XOf(-5));
        Assert.Equal(m.EndX, m.XOf(99999));
        Assert.Equal((m.XOf(480) + x2) / 2, m.XOf(720), 6);
        Assert.Equal(960, m.TickAt(x2));
        Assert.Equal(0, m.TickAt(m.X - 10));
        Assert.Equal(1919, m.TickAt(m.EndX + 1));
        Assert.Equal(1920, m.Measure.EndTick);
    }

    [Fact]
    public void 配置_列が重なるときのティック()
    {
        var measure = new ScoreMeasure { StartTick = 0, EndTick = 100, Staves = Array.Empty<IReadOnlyList<ScoreElement>>(), Columns = new long[] { 0, 50 } };
        var m = new MeasureLayout(measure, 0, 10, new (long, double)[] { (0, 5), (50, 5) }, 10);
        Assert.Equal(0, m.TickAt(5));
        Assert.Equal(75, m.TickAt(7.5));
    }

    [Fact]
    public void 列の幅_臨時記号_付点_ダイアグラム_2桁のフレット()
    {
        var (project, track) = Create(new NoteEvent(0, 720, 61, 100), new NoteEvent(960, 480, 76, 100));
        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(1440, "C", new[] { 0 }));
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        ScoreMeasure m = doc.Measures[0];
        double[] widths = ScoreLayout.ColumnWidths(m, 10, showStaves: true, showTab: true);
        Assert.Equal((3.0 + 1.2 + 0.8) * 10, widths[0], 6);

        // 76 は 1弦12フレット（2桁）
        Assert.Equal(30, widths[2], 6);
        Assert.Equal(60, widths[3], 6);

        double[] tabOnly = ScoreLayout.ColumnWidths(m, 10, showStaves: false, showTab: false);
        Assert.Equal(24, tabOnly[0], 6);
    }

    [Theory]
    [InlineData(NoteValue.Whole, 42)]
    [InlineData(NoteValue.Half, 34)]
    [InlineData(NoteValue.Quarter, 30)]
    [InlineData(NoteValue.Eighth, 28)]
    [InlineData(NoteValue.Sixteenth, 26)]
    [InlineData(NoteValue.ThirtySecond, 24)]
    public void 音符の幅(NoteValue value, double expected)
    {
        var e = new ScoreElement { Duration = new NoteDuration(value, false, "x") };
        Assert.Equal(expected, ScoreLayout.ElementWidth(e, 10), 6);
    }

    [Fact]
    public void 段の先頭の幅()
    {
        var doc = new ScoreDocument { Fifths = -3 };
        Assert.Equal((4.5 + 3 + 2.5) * 10, ScoreLayout.HeaderWidth(doc, 10, first: true, showStaves: true), 6);
        Assert.Equal(4.5 * 10, ScoreLayout.HeaderWidth(doc, 10, first: false, showStaves: false), 6);
    }

    [Fact]
    public void ページ分け()
    {
        Assert.Empty(ScoreLayout.Paginate(Array.Empty<double>(), 100, 100));
        Assert.Equal(new[] { (0, 2), (2, 3) }, ScoreLayout.Paginate(new double[] { 40, 40, 30, 30, 30 }, 90, 100));

        // 1段がページより高くても1段は置く
        Assert.Equal(new[] { (0, 1), (1, 1) }, ScoreLayout.Paginate(new double[] { 500, 10 }, 100, 5));
        Assert.Throws<ArgumentNullException>(() => ScoreLayout.Paginate(null!, 1, 1));
    }

    [Fact]
    public void 押した場所_五線_音符_TAB_ダイアグラム_外()
    {
        var c5 = new NoteEvent(0, 480, 72, 100);
        var (project, track) = Create(c5);
        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(960, "C", new[] { 0, 1, 0, 2, 3, -1 }));
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(3000, ScoreView.ScoreAndTab));
        SystemLayout s = layout.Systems[0];
        MeasureLayout m = s.Measures[0];
        double staffTop = s.StaffTops[0];

        // 音符の上
        ScoreHit hit = layout.HitTest(m.XOf(0) + 2, layout.HeadY(staffTop, 5) + 1)!;
        Assert.Equal(ScoreHitArea.Staff, hit.Area);
        Assert.Same(c5, hit.Note);
        Assert.Equal(5, hit.Position);
        Assert.Equal(0, hit.StaffIndex);

        // 音符のない段
        ScoreHit empty = layout.HitTest(m.XOf(960), layout.HeadY(staffTop, 2))!;
        Assert.Null(empty.Note);
        Assert.Equal(2, empty.Position);
        Assert.Equal(960, empty.Tick);

        // TAB の1弦（C5 = 1弦8フレット）
        double tabTop = s.TabTop!.Value;
        ScoreHit tab = layout.HitTest(m.XOf(0) + 3, tabTop + 1)!;
        Assert.Equal(ScoreHitArea.Tab, tab.Area);
        Assert.Equal(1, tab.StringNumber);
        Assert.Same(c5, tab.Note);
        ScoreHit tab6 = layout.HitTest(m.XOf(0), layout.StringY(tabTop, 6) - 2)!;
        Assert.Equal(6, tab6.StringNumber);
        Assert.Null(tab6.Note);

        // ダイアグラムの欄
        ScoreHit diagram = layout.HitTest(m.XOf(960), s.DiagramTop!.Value + 10)!;
        Assert.Equal(ScoreHitArea.Diagram, diagram.Area);
        Assert.Equal("C", diagram.Diagram!.ChordName);
        Assert.Null(layout.HitTest(m.XOf(1800), s.DiagramTop!.Value + 10)!.Diagram);

        // 外：段の外、小節の外、TAB の下
        Assert.Null(layout.HitTest(m.XOf(0), -100));
        Assert.Null(layout.HitTest(1, staffTop));
        Assert.Null(layout.HitTest(m.XOf(0), layout.StringY(tabTop, 6) + 10));
    }

    [Fact]
    public void 押した場所_TABとダイアグラムがない段()
    {
        ScoreDocument doc = Build(new NoteEvent(0, 480, 72, 100));
        ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(3000, ScoreView.Score));
        SystemLayout s = layout.Systems[0];
        Assert.Equal(ScoreHitArea.Staff, layout.HitTest(s.Measures[0].XOf(0), s.Top + 1)!.Area);
        Assert.Null(layout.HitTest(s.Measures[0].XOf(0), s.StaffTops[0] + (8 * 7.5)));
    }

    // ---- 網羅のための追加 ----

    [Fact]
    public void スケール名が不明ならメジャー()
    {
        var (project, track) = Create(new NoteEvent(0, 480, 60, 100));
        project.KeyRoot = 2;
        project.ScaleName = "なし";
        Assert.Equal(2, ScoreBuilder.Build(project, track).Fifths);
    }

    [Fact]
    public void 列の幅_大譜表の片方が全休符_弾けない音の列()
    {
        var (project, track) = Create(new NoteEvent(0, 480, 72, 100), new NoteEvent(480, 480, 5, 100));
        track.Notation.Clef = ClefMode.Grand;
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        ScoreMeasure m = doc.Measures[0];
        Assert.True(m.Staves[0].Count > 1);
        double[] widths = ScoreLayout.ColumnWidths(m, 10, showStaves: true, showTab: true);
        Assert.Equal(30, widths[0], 6);
        Assert.Null(m.TabNotes[1].Position);
        Assert.Equal(42, widths[1], 6);

        // ヘ音記号の五線は 0 の位置に音がない → 全休符ではない
        Assert.False(m.Staves[1][0].IsMeasureRest);
        Assert.True(doc.Measures[1].Staves[0][0].IsMeasureRest);

        // 2小節目：ト音記号は全休符（列はその小節の始まりだけ）
        ScoreMeasure m1 = doc.Measures[1];
        Assert.Equal(24, ScoreLayout.ColumnWidths(m1, 10, true, true)[0], 6);
    }

    [Fact]
    public void 小節の幅_グリッドが0ならマス数を使わない()
    {
        var measure = new ScoreMeasure { StartTick = 0, EndTick = 1920, Staves = Array.Empty<IReadOnlyList<ScoreElement>>(), Columns = new long[] { 0 } };
        Assert.Equal(60, ScoreLayout.MeasureWidth(measure, new double[] { 24 }, 10, 0), 6);
        Assert.Equal(160, ScoreLayout.MeasureWidth(measure, new double[] { 24 }, 10, 120), 6);
        Assert.Equal(320, ScoreLayout.MeasureWidth(measure, new double[] { 24 }, 10, 60), 6);
        Assert.Equal(1025, ScoreLayout.MeasureWidth(measure, new double[] { 1000 }, 10, 120), 6);
    }

    [Fact]
    public void 押した場所_小節番号_TABに弾けない音がある()
    {
        var (project, track) = Create(new NoteEvent(0, 480, 5, 100), new NoteEvent(0, 480, 64, 100));
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(3000, ScoreView.Tab));
        SystemLayout s = layout.Systems[0];
        ScoreHit hit = layout.HitTest(s.Measures[1].XOf(1920), s.TabTop!.Value)!;
        Assert.Equal(1, hit.MeasureIndex);
        ScoreHit first = layout.HitTest(s.Measures[0].XOf(0), s.TabTop!.Value)!;
        Assert.Equal(64, first.Note!.Note);
    }
}
