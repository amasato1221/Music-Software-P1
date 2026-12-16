using Avalonia.Controls;
using Avalonia.Media;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>譜面の描き方（ScoreRenderer）のテスト。譜面は記号の種類がすべて出るように手で組み立てる。</summary>
public class ScoreRendererTests
{
    private static readonly int[] Guitar = { 64, 59, 55, 50, 45, 40 };

    private static NoteDuration D(NoteValue value, bool dotted = false) => new(value, dotted, value.ToString());

    private static ScoreHead Head(int position, Accidental accidental = Accidental.None, NoteEvent? source = null) =>
        new() { Source = source ?? new NoteEvent { Note = 60 }, Position = position, Accidental = accidental };

    private static ScoreElement Note(long tick, NoteDuration duration, bool stemUp, params ScoreHead[] heads) =>
        new() { StartTick = tick, Duration = duration, StemUp = stemUp, Heads = heads };

    private static ScoreElement Rest(long tick, NoteDuration duration) => new() { StartTick = tick, Duration = duration };

    /// <summary>
    /// 1 小節目：あらゆる音符・休符。2 小節目：全休符の小節と TAB の「?」。3 小節目：ダイアグラム（最後の小節）。
    /// staves の数だけ同じ並びを置く。
    /// </summary>
    private static ScoreDocument Document(IReadOnlyList<StaffKind> staves, int fifths, NoteEvent selected, IReadOnlyList<int> tuning)
    {
        IReadOnlyList<ScoreElement> Bar1() => new[]
        {
            Note(0, D(NoteValue.Whole), true, Head(-4, Accidental.Sharp), Head(12, Accidental.Flat)),
            Note(60, D(NoteValue.Half, true), true, Head(4, Accidental.Natural, selected), Head(5), Head(6)),
            Note(120, D(NoteValue.Quarter), false, Head(5)),
            Note(180, D(NoteValue.Eighth), true, Head(2)),
            Note(240, D(NoteValue.Eighth), false, Head(8)),
            Note(300, D(NoteValue.Sixteenth), true, Head(3)),
            Note(360, D(NoteValue.Sixteenth), false, Head(7)),
            Note(420, D(NoteValue.ThirtySecond), true, Head(1)),
            Note(480, D(NoteValue.ThirtySecond), false, Head(9)),
            new() { StartTick = 540, Duration = D(NoteValue.Quarter, true), StemUp = true, Heads = new[] { Head(3) }, TieToNext = true },
            new() { StartTick = 600, Duration = D(NoteValue.Quarter), StemUp = false, Heads = new[] { Head(4) }, TieToNext = true },
            Rest(660, D(NoteValue.Whole)),
            Rest(720, D(NoteValue.Quarter, true)),
            Rest(780, D(NoteValue.Eighth)),
            new() { StartTick = 840, Duration = D(NoteValue.Eighth), StemUp = true, Heads = new[] { Head(4) }, TieToNext = true },
        };

        var columns = Enumerable.Range(0, 15).Select(i => (long)(i * 60)).ToList();
        var measures = new List<ScoreMeasure>
        {
            new()
            {
                Index = 0,
                StartTick = 0,
                EndTick = 1920,
                Staves = staves.Select(_ => Bar1()).ToList(),
                Columns = columns,
                TabNotes = new[]
                {
                    new TabNote(selected, 0, new FretPosition(1, 12)),
                    new TabNote(new NoteEvent(), 60, new FretPosition(6, 0)),
                },
            },
            new()
            {
                Index = 1,
                StartTick = 1920,
                EndTick = 3840,
                Staves = staves.Select(_ => (IReadOnlyList<ScoreElement>)new[] { new ScoreElement { StartTick = 1920, Duration = D(NoteValue.Whole), IsMeasureRest = true } }).ToList(),
                Columns = new List<long> { 1920 },
                TabNotes = new[] { new TabNote(new NoteEvent(), 1920, null) },
            },
            new()
            {
                Index = 2,
                StartTick = 3840,
                EndTick = 5760,
                Staves = staves.Select(_ => (IReadOnlyList<ScoreElement>)Array.Empty<ScoreElement>()).ToList(),
                Columns = new List<long> { 3840, 4320, 4800 },
                Diagrams = new[]
                {
                    new ChordDiagramMark(3840, "Am7", new[] { 0, 1, 0, 2, 0, -1 }),
                    new ChordDiagramMark(4320, "A", new[] { 5, 5, 6, 7, 7, 5 }),
                    new ChordDiagramMark(4800, "広い", new[] { 5, 10, 0, 0, 0, 0 }),
                },
            },
        };
        return new ScoreDocument { Fifths = fifths, Staves = staves, Measures = measures, Tuning = tuning, GridTicks = 60 };
    }

    /// <summary>描く処理を呼ぶだけの部品。</summary>
    private sealed class DrawHost(Action<DrawingContext> draw) : Control
    {
        public override void Render(DrawingContext context) => draw(context);
    }

    private static void Render(Action<DrawingContext> draw, double width = 900, double height = 1200)
    {
        using var w = new TestWindow(new DrawHost(draw), width, height);
        w.Render();
    }

    [Fact]
    public void 記号の文字()
    {
        Assert.Equal(("", 6), ScoreRenderer.ClefOf(StaffKind.Bass));
        Assert.Equal(("", 2), ScoreRenderer.ClefOf(StaffKind.Treble8vb));
        Assert.Equal(("", 2), ScoreRenderer.ClefOf(StaffKind.Treble));

        Assert.Equal("", ScoreRenderer.HeadOf(NoteValue.Whole));
        Assert.Equal("", ScoreRenderer.HeadOf(NoteValue.Half));
        Assert.Equal("", ScoreRenderer.HeadOf(NoteValue.Quarter));

        Assert.Null(ScoreRenderer.AccidentalOf(Accidental.None));
        Assert.Equal("", ScoreRenderer.AccidentalOf(Accidental.Sharp));
        Assert.Equal("", ScoreRenderer.AccidentalOf(Accidental.Flat));
        Assert.Equal("", ScoreRenderer.AccidentalOf(Accidental.Natural));

        Assert.Equal("", ScoreRenderer.FlagOf(NoteValue.Eighth, true));
        Assert.Equal("", ScoreRenderer.FlagOf(NoteValue.Eighth, false));
        Assert.Equal("", ScoreRenderer.FlagOf(NoteValue.Sixteenth, true));
        Assert.Equal("", ScoreRenderer.FlagOf(NoteValue.Sixteenth, false));
        Assert.Equal("", ScoreRenderer.FlagOf(NoteValue.ThirtySecond, true));
        Assert.Equal("", ScoreRenderer.FlagOf(NoteValue.ThirtySecond, false));
        Assert.Null(ScoreRenderer.FlagOf(NoteValue.Quarter, true));

        Assert.Equal("", ScoreRenderer.RestOf(NoteValue.Whole));
        Assert.Equal("", ScoreRenderer.RestOf(NoteValue.Half));
        Assert.Equal("", ScoreRenderer.RestOf(NoteValue.Quarter));
        Assert.Equal("", ScoreRenderer.RestOf(NoteValue.Eighth));
        Assert.Equal("", ScoreRenderer.RestOf(NoteValue.Sixteenth));
        Assert.Equal("", ScoreRenderer.RestOf(NoteValue.ThirtySecond));

        Assert.Equal("", ScoreRenderer.TimeDigits(4));
        Assert.Equal("", ScoreRenderer.TimeDigits(12));
    }

    [Fact]
    public void 調号と加線と2度のずらしとダイアグラムの点()
    {
        Assert.Equal(new[] { 8, 5 }, ScoreRenderer.KeyPositions(2, StaffKind.Treble));
        Assert.Equal(new[] { 6, 3 }, ScoreRenderer.KeyPositions(2, StaffKind.Bass));
        Assert.Equal(new[] { 4, 7, 3 }, ScoreRenderer.KeyPositions(-3, StaffKind.Treble8vb));
        Assert.Empty(ScoreRenderer.KeyPositions(0, StaffKind.Treble));

        Assert.Equal(new[] { -2, -4 }, ScoreRenderer.LedgerPositions(-4));
        Assert.Equal(new[] { 10, 12 }, ScoreRenderer.LedgerPositions(13));
        Assert.Empty(ScoreRenderer.LedgerPositions(4));

        // 前をずらしていない・すき間 1 → ずらす。前をずらした・すき間 2 → ずらさない
        Assert.True(ScoreRenderer.ShiftsHead(false, 4, 5));
        Assert.False(ScoreRenderer.ShiftsHead(true, 5, 6));
        Assert.False(ScoreRenderer.ShiftsHead(false, 4, 6));

        Assert.False(ScoreRenderer.IsDotInGrid(0));
        Assert.True(ScoreRenderer.IsDotInGrid(0.5));
        Assert.True(ScoreRenderer.IsDotInGrid(4.5));
        Assert.False(ScoreRenderer.IsDotInGrid(5));
    }

    [Fact]
    public void 段のいちばん上と下の線()
    {
        var withStaff = new SystemLayout { Top = 1, StaffTops = new[] { 10.0, 60.0 }, TabTop = 120 };
        var tabOnly = new SystemLayout { Top = 1, TabTop = 120 };
        var neither = new SystemLayout { Top = 1 };
        Assert.Equal(10, ScoreRenderer.TopLineY(withStaff));
        Assert.Equal(120, ScoreRenderer.TopLineY(tabOnly));
        Assert.Equal(1, ScoreRenderer.TopLineY(neither));

        var doc = new ScoreDocument { Tuning = Guitar };
        ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(600, ScoreView.ScoreAndTab));
        Assert.Equal(120 + (5 * 12), ScoreRenderer.BottomLineY(layout, withStaff));
        Assert.Equal(60 + 32, ScoreRenderer.BottomLineY(layout, new SystemLayout { StaffTops = new[] { 10.0, 60.0 } }));
    }

    [Fact]
    public void 五線とTABのすべての記号を描ける() => Ui.Run(() =>
    {
        var selected = new NoteEvent { Note = 64 };
        StaffKind[] staves = { StaffKind.Treble, StaffKind.Bass, StaffKind.Treble8vb };

        // 五線＋TAB、シャープの調。幅を狭くして段を折り返す（2 段目は拍子記号なし）。再生位置は 1 小節目
        ScoreLayout both = ScoreLayout.Compute(Document(staves, 2, selected, Guitar), new ScoreLayoutOptions(500, ScoreView.ScoreAndTab));
        Assert.True(both.Systems.Count > 1);
        Render(dc => ScoreRenderer.Draw(dc, both, 0, both.Systems.Count, 0, new[] { selected }, 480), 900, both.TotalHeight);

        // 五線だけ、フラットの調。再生位置はどの段にもない
        ScoreLayout score = ScoreLayout.Compute(Document(staves, -3, selected, Guitar), new ScoreLayoutOptions(1600, ScoreView.Score));
        Render(dc => ScoreRenderer.Draw(dc, score, 0, 1, 0, Array.Empty<NoteEvent>(), 99999));

        // TAB だけ（範囲の外の段を指定しても描ける）
        ScoreLayout tab = ScoreLayout.Compute(Document(staves, 0, selected, Guitar), new ScoreLayoutOptions(1600, ScoreView.Tab));
        Render(dc => ScoreRenderer.Draw(dc, tab, -1, 5, 10, new[] { selected }, null));
    });

    [Fact]
    public void 途中で拍子が変わる小節に拍子記号を描ける() => Ui.Run(() =>
    {
        // Issue #164：2 小節目から 3/4、3 小節目から 6/8。変わる小節の頭に拍子記号を描く（大譜表は段ごと）
        var project = new SequencerProject();
        project.MeterChanges.Add(new MeterChange(1, 3, 4));
        project.MeterChanges.Add(new MeterChange(2, 6, 8));
        var track = new SequencerTrack();
        track.Notes.Add(new NoteEvent(0, 4800, 60, 100));
        project.Tracks.Add(track);
        ScoreDocument doc = ScoreBuilder.Build(project, track);
        Assert.Equal(new[] { false, true, true }, doc.Measures.Take(3).Select(m => m.ShowsTimeSignature));
        foreach (ScoreView view in new[] { ScoreView.Score, ScoreView.ScoreAndTab })
        {
            ScoreLayout layout = ScoreLayout.Compute(doc, new ScoreLayoutOptions(1600, view));
            Render(dc => ScoreRenderer.Draw(dc, layout, 0, layout.Systems.Count, 0, Array.Empty<NoteEvent>(), null), 1600, layout.TotalHeight);
        }
    });

    [Fact]
    public void 引数がないときは例外()
    {
        ScoreLayout layout = ScoreLayout.Compute(new ScoreDocument(), new ScoreLayoutOptions(600, ScoreView.Score));
        Assert.Throws<ArgumentNullException>(() => ScoreRenderer.Draw(null!, layout, 0, 1, 0, Array.Empty<NoteEvent>(), null));
        Assert.Throws<ArgumentNullException>(() => ScoreRenderer.TopLineY(null!));
        Assert.Throws<ArgumentNullException>(() => ScoreRenderer.BottomLineY(null!, new SystemLayout()));
        Assert.Throws<ArgumentNullException>(() => ScoreRenderer.BottomLineY(layout, null!));
        Ui.Run(() => Render(dc =>
        {
            Assert.Throws<ArgumentNullException>(() => ScoreRenderer.Draw(dc, null!, 0, 1, 0, Array.Empty<NoteEvent>(), null));
            Assert.Throws<ArgumentNullException>(() => ScoreRenderer.Draw(dc, layout, 0, 1, 0, null!, null));
        }));
    }
}
