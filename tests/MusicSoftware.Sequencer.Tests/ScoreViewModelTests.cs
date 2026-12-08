using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>楽譜・TAB譜の画面の状態（ScoreViewModel）と、関連する変更のテスト。</summary>
public sealed class ScoreViewModelTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _seq;

    public void Dispose() => _seq?.Dispose();

    private static (ScoreViewModel Score, SequencerDocument Doc, PianoRollViewModel Roll, SequencerTrack Track) Create(params NoteEvent[] notes)
    {
        var doc = new SequencerDocument();
        doc.Project.Tracks[0].Notes.AddRange(notes);
        var roll = new PianoRollViewModel(doc);
        var score = new ScoreViewModel(doc, roll);
        score.SetWidth(3000);
        return (score, doc, roll, doc.Project.Tracks[0]);
    }

    private static (double X, double Y) StaffPoint(ScoreViewModel score, long tick, int position, int staff = 0)
    {
        SystemLayout s = score.Layout!.Systems[0];
        MeasureLayout m = s.Measures.First(ml => tick >= ml.Measure.StartTick && tick < ml.Measure.EndTick);
        return (m.XOf(tick) + 2, score.Layout.HeadY(s.StaffTops[staff], position));
    }

    // ---- 作成・表示 ----

    [Fact]
    public void 作成_引数()
    {
        var doc = new SequencerDocument();
        Assert.Throws<ArgumentNullException>(() => new ScoreViewModel(null!, new PianoRollViewModel(doc)));
        Assert.Throws<ArgumentNullException>(() => new ScoreViewModel(doc, null!));
    }

    [Fact]
    public void 作成_初期値()
    {
        var (score, _, _, _) = Create();
        Assert.Equal(ScoreView.Score, score.View);
        Assert.Equal(120, score.SelectedGrid.Ticks);
        Assert.Equal("4分", score.InputDuration.Label);
        Assert.Equal(ClefMode.Auto, score.Clef);
        Assert.Same(TabTunings.GuitarStandard, score.SelectedTuning);
        Assert.Equal("E4 B3 G3 D3 A2 E2", score.TuningText);
        Assert.Equal(6, score.StringCount);
        Assert.Null(score.Message);
        Assert.NotNull(score.Score);
        Assert.NotNull(score.Layout);
        Assert.Equal(5, score.ClefModes.Count);
        Assert.Same(ScoreBuilder.Grids, score.Grids);
        Assert.Same(NoteDurations.All, score.InputDurations);
        Assert.Same(TabTunings.Presets, score.Tunings);
        Assert.Empty(score.Selection);
    }

    [Fact]
    public void 表示の切り替えと幅_変わったときだけ配置し直す()
    {
        var (score, _, roll, _) = Create();
        int count = 0;
        score.Invalidated += (_, _) => count++;
        score.View = ScoreView.Tab;
        Assert.Equal(1, count);
        Assert.Empty(score.Layout!.Systems[0].StaffTops);
        score.View = ScoreView.Tab;
        Assert.Equal(1, count);
        score.SetWidth(3000.2);
        score.SetWidth(0);
        Assert.Equal(1, count);
        score.SetWidth(500);
        Assert.Equal(2, count);
        roll.Invalidate();
        Assert.Equal(3, count);
    }

    [Fact]
    public void グリッドと入力の長さ_nullは無視()
    {
        var (score, _, _, _) = Create(new NoteEvent(130, 480, 60, 100));
        score.SelectedGrid = ScoreBuilder.Grids[0];
        Assert.Equal(480, score.Score!.GridTicks);
        score.SelectedGrid = null!;
        Assert.Equal(480, score.SelectedGrid.Ticks);
        score.InputDuration = NoteDurations.All[0];
        score.InputDuration = null!;
        Assert.Equal("全音符", score.InputDuration.Label);
    }

    [Fact]
    public void ドラムトラックとトラックなし_譜面を出さない()
    {
        var (score, doc, _, track) = Create();
        track.IsDrum = true;
        score.Rebuild();
        Assert.Null(score.Score);
        Assert.Null(score.Layout);
        Assert.Contains("ドラム", score.Message);
        Assert.False(score.InsertChordDiagram(0));
        Assert.Null(score.MouseDown(10, 10, false));
        Assert.Null(score.LayoutFor(500, 7));

        doc.Load(new SequencerProject(), null);
        Assert.Equal("トラックがありません。", score.Message);
        Assert.Equal(ClefMode.Auto, score.Clef);
        Assert.Null(score.SelectedTuning);
        Assert.Equal(TabTunings.GuitarStandard.OpenNotes, score.CurrentTuning);
        score.Clef = ClefMode.Bass;
        score.SelectedTuning = TabTunings.Presets[1];
        Assert.False(score.InsertChordDiagram(0));
        Assert.False(score.RemoveChordDiagram(new ChordDiagramMark()));
    }

    [Fact]
    public void 音部記号_変えると保存の対象_同じなら何もしない()
    {
        var (score, doc, _, track) = Create();
        score.Clef = ClefMode.Auto;
        Assert.False(doc.IsDirty);
        score.Clef = ClefMode.Grand;
        Assert.Equal(ClefMode.Grand, track.Notation.Clef);
        Assert.True(doc.IsDirty);
        Assert.Equal(2, score.Score!.Staves.Count);
    }

    [Fact]
    public void チューニング_プリセット_文字_誤り()
    {
        var (score, doc, _, track) = Create();
        score.SelectedTuning = null;
        Assert.False(doc.IsDirty);
        score.SelectedTuning = TabTunings.Find("ベース 4弦");
        Assert.Equal(4, score.StringCount);
        Assert.Equal("ベース 4弦", track.Notation.TuningName);
        Assert.True(doc.IsDirty);

        // 同じものを選んでも変わらない
        doc.MarkSaved("x.msproj");
        score.SelectedTuning = TabTunings.Find("ベース 4弦");
        Assert.False(doc.IsDirty);

        score.TuningText = "E4 B3 G3 D3 A2 D2";
        Assert.Equal("ギター Drop D", track.Notation.TuningName);
        Assert.Null(score.TuningError);

        score.TuningText = "D4 A3 F3 D3 A2 D2";
        Assert.Equal(TabTunings.CustomName, track.Notation.TuningName);
        Assert.Null(score.SelectedTuning);

        score.TuningText = "あ";
        Assert.NotNull(score.TuningError);
        Assert.Equal("あ", score.TuningText);
        Assert.Equal(new[] { 62, 57, 53, 50, 45, 38 }, track.Notation.TuningNotes);

        // トラックを変えると入力中の文字と誤りは消える
        doc.History.Execute(new AddTrackCommand(doc.Project, new SequencerTrack(), 1));
        doc.SelectedTrackIndex = 1;
        Assert.Null(score.TuningError);
        Assert.Equal("E4 B3 G3 D3 A2 E2", score.TuningText);
    }

    [Fact]
    public void チューニングが不正なトラックは標準で表示()
    {
        var (score, _, _, track) = Create();
        track.Notation.TuningNotes = new List<int> { 1 };
        Assert.Equal(TabTunings.GuitarStandard.OpenNotes, score.CurrentTuning);
    }

    // ---- マウス操作 ----

    [Fact]
    public void 選択ツール_音符を選ぶ_Ctrlで追加と解除_空いた所で解除_試し弾き()
    {
        var a = new NoteEvent(0, 480, 72, 100);
        var b = new NoteEvent(960, 480, 72, 100);
        var (score, _, roll, _) = Create(a, b);
        var previews = new List<NotePreviewEventArgs>();
        score.PreviewRequested += (_, e) => previews.Add(e);

        var (ax, ay) = StaffPoint(score, 0, 5);
        Assert.Same(a, score.MouseDown(ax, ay, false)!.Note);
        Assert.Equal(new[] { a }, roll.Selection);
        Assert.True(previews[^1].IsOn);
        score.MouseUp();
        Assert.False(previews[^1].IsOn);
        Assert.Equal(72, previews[^1].Note);

        var (bx, by) = StaffPoint(score, 960, 5);
        score.MouseDown(bx, by, true);
        Assert.Equal(2, roll.Selection.Count);
        score.MouseDown(bx, by, true);
        Assert.Equal(new[] { a }, roll.Selection);

        // 空いた所：Ctrl ありは残す、なしは外す
        var (ex, ey) = StaffPoint(score, 480, 0);
        score.MouseDown(ex, ey, true);
        Assert.Single(roll.Selection);
        score.MouseDown(ex, ey, false);
        Assert.Empty(roll.Selection);

        // 譜面の外：Ctrl ありは残す、なしは外す
        roll.SelectNote(a, false);
        Assert.Null(score.MouseDown(-50, -50, true));
        Assert.Single(roll.Selection);
        Assert.Null(score.MouseDown(-50, -50, false));
        Assert.Empty(roll.Selection);
    }

    [Fact]
    public void 鉛筆ツール_五線を押すと音符を追加_グリッドに切り捨て_元に戻せる()
    {
        var (score, doc, roll, track) = Create();
        roll.Tool = EditTool.Pencil;
        score.InputDuration = NoteDurations.All[6];
        var (x, y) = StaffPoint(score, 500, 1);
        score.MouseDown(x, y, false);
        NoteEvent added = Assert.Single(track.Notes);
        Assert.Equal(65, added.Note);
        Assert.Equal(480, added.StartTick);
        Assert.Equal(240, added.LengthTicks);
        Assert.Equal(new[] { added }, roll.Selection);
        Assert.True(doc.History.Undo());
        Assert.Empty(track.Notes);
    }

    [Fact]
    public void 鉛筆ツール_調号どおりの音_置けない音は置かない()
    {
        var (score, doc, roll, track) = Create();
        doc.Project.KeyRoot = 7;
        score.Rebuild();
        roll.Tool = EditTool.Chord;
        var messages = new List<string>();
        score.StatusMessage += (_, m) => messages.Add(m);

        var (x, y) = StaffPoint(score, 0, 1);
        score.MouseDown(x, y, false);
        Assert.Equal(66, track.Notes.Single().Note);

        score.IsNoteAllowed = _ => false;
        (x, y) = StaffPoint(score, 960, 3);
        score.MouseDown(x, y, false);
        Assert.Single(track.Notes);
        Assert.Contains("置けません", messages[^1]);
    }

    [Fact]
    public void 鉛筆ツール_音符の上なら選択_TABでは追加しない_ダイアグラムの欄なら挿入()
    {
        var a = new NoteEvent(0, 480, 72, 100);
        var (score, _, roll, track) = Create(a);
        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(1920, "G", new[] { 3, 0, 0, 0, 2, 3 }));
        score.View = ScoreView.ScoreAndTab;
        score.Rebuild();
        roll.Tool = EditTool.Pencil;
        var messages = new List<string>();
        score.StatusMessage += (_, m) => messages.Add(m);

        var (ax, ay) = StaffPoint(score, 0, 5);
        score.MouseDown(ax, ay, false);
        Assert.Single(track.Notes);
        Assert.Equal(new[] { a }, roll.Selection);

        SystemLayout s = score.Layout!.Systems[0];
        MeasureLayout m = s.Measures[0];
        score.MouseDown(m.XOf(960), s.TabTop!.Value + 1, false);
        Assert.Single(track.Notes);
        Assert.Contains("五線譜で追加", messages[^1]);

        score.DiagramChordText = "Am";
        score.MouseDown(m.XOf(960), s.DiagramTop!.Value + 4, false);
        Assert.Equal(2, track.Notation.ChordDiagrams.Count);
        Assert.Equal(960, track.Notation.ChordDiagrams[^1].Tick);
    }

    [Fact]
    public void 消しゴム_音符とダイアグラムを消す_何もない所は何もしない()
    {
        var a = new NoteEvent(0, 480, 72, 100);
        var (score, doc, roll, track) = Create(a);
        var mark = new ChordDiagramMark(960, "C", new[] { 0, 1, 0, 2, 3, -1 });
        track.Notation.ChordDiagrams.Add(mark);
        score.Rebuild();
        roll.Tool = EditTool.Eraser;

        var (ax, ay) = StaffPoint(score, 0, 5);
        score.MouseDown(ax, ay, false);
        Assert.Empty(track.Notes);

        SystemLayout s = score.Layout!.Systems[0];
        score.MouseDown(s.Measures[0].XOf(960), s.DiagramTop!.Value + 4, false);
        Assert.Empty(track.Notation.ChordDiagrams);

        int before = doc.History.UndoName is null ? 0 : 1;
        (ax, ay) = StaffPoint(score, 480, 0);
        score.MouseDown(ax, ay, false);
        Assert.Equal("コードダイアグラムの削除", doc.History.UndoName);
        Assert.Equal(1, before);
        Assert.True(doc.History.Undo());
        Assert.Single(track.Notation.ChordDiagrams);
    }

    // ---- 弦の変更 ----

    [Fact]
    public void 弦の変更_低い弦へ_高い弦へ_これ以上ない()
    {
        var a = new NoteEvent(0, 480, 64, 100);
        var (score, doc, roll, _) = Create(a);
        var messages = new List<string>();
        score.StatusMessage += (_, m) => messages.Add(m);
        Assert.False(score.ChangeString(1));
        roll.SelectNote(a, false);
        Assert.False(score.ChangeString(0));

        Assert.True(score.ChangeString(1));
        Assert.Equal(2, a.TabString);
        Assert.Equal(new FretPosition(2, 5), score.PositionOf(a));
        Assert.Equal("弦の変更", doc.History.UndoName);

        Assert.True(score.ChangeString(1));
        Assert.True(score.ChangeString(1));
        Assert.True(score.ChangeString(1));
        Assert.True(score.ChangeString(1));
        Assert.Equal(new FretPosition(6, 24), score.PositionOf(a));
        Assert.False(score.ChangeString(1));
        Assert.Contains("ほかの弦", messages[^1]);

        Assert.True(score.ChangeString(-1));
        Assert.Equal(5, a.TabString);
    }

    [Fact]
    public void 弦の変更_TABに出ない音は動かさない_弦の指定だけの音は使う()
    {
        var low = new NoteEvent(0, 480, 10, 100);
        var (score, _, roll, _) = Create(low);
        roll.SelectNote(low, false);
        Assert.Null(score.PositionOf(low));
        Assert.False(score.ChangeString(1));

        // TAB の位置がないが弦の指定がある（ほかのトラックを表示中など）
        var (score2, doc2, roll2, track2) = Create();
        var b = new NoteEvent(0, 480, 64, 100) { TabString = 2 };
        doc2.History.Execute(new AddNotesCommand(track2, new[] { b }));
        roll2.SelectNote(b, false);
        track2.IsDrum = true;
        score2.Rebuild();
        Assert.True(score2.ChangeString(-1));
        Assert.Equal(1, b.TabString);
    }

    [Fact]
    public void 弦を自動に戻す()
    {
        var a = new NoteEvent(0, 480, 64, 100) { TabString = 3 };
        var b = new NoteEvent(480, 480, 64, 100);
        var (score, doc, roll, _) = Create(a, b);
        Assert.False(score.ResetStrings());
        roll.SelectNote(b, false);
        Assert.False(score.ResetStrings());
        roll.SelectNote(a, true);
        Assert.True(score.ResetStrings());
        Assert.Null(a.TabString);
        Assert.True(doc.History.Undo());
        Assert.Equal(3, a.TabString);
    }

    [Fact]
    public void 長さの適用()
    {
        var a = new NoteEvent(0, 480, 64, 100) { TabString = 2 };
        var (score, _, roll, _) = Create(a);
        Assert.False(score.ApplyInputDurationToSelection());
        roll.SelectNote(a, false);
        score.InputDuration = NoteDurations.All[0];
        Assert.True(score.ApplyInputDurationToSelection());
        Assert.Equal(1920, a.LengthTicks);
        Assert.Equal(2, a.TabString);
    }

    // ---- コードダイアグラム ----

    [Fact]
    public void ダイアグラム_挿入_誤り_重複_削除()
    {
        var (score, doc, _, track) = Create();
        score.DiagramChordText = "Zz";
        Assert.False(score.InsertChordDiagram(0));
        Assert.Contains("読めません", score.DiagramError);
        score.DiagramChordText = null!;
        Assert.Null(score.DiagramError);
        Assert.Equal(string.Empty, score.DiagramChordText);

        score.DiagramChordText = "Am";
        Assert.True(score.InsertChordDiagram(130));
        ChordDiagramMark mark = track.Notation.ChordDiagrams.Single();
        Assert.Equal(120, mark.Tick);
        Assert.Equal("Am", mark.ChordName);
        Assert.Equal(new[] { 0, 1, 2, 2, 0, -1 }, mark.Frets);

        Assert.False(score.InsertChordDiagram(125));
        Assert.Contains("同じ位置", score.DiagramError);

        Assert.True(score.RemoveChordDiagram(mark));
        Assert.Empty(track.Notation.ChordDiagrams);
        Assert.False(score.RemoveChordDiagram(mark));
        Assert.True(doc.History.Undo());
        Assert.Single(track.Notation.ChordDiagrams);
    }

    [Fact]
    public void ダイアグラム_押さえ方が見つからない()
    {
        var (score, _, _, track) = Create();
        track.Notation.TuningNotes = new List<int> { 60, 60, 60, 60 };
        score.DiagramChordText = "C9";
        Assert.False(score.InsertChordDiagram(0));
        Assert.Contains("押さえ方", score.DiagramError);
    }

    [Fact]
    public void ダイアグラムの操作_引数()
    {
        Assert.Throws<ArgumentNullException>(() => new AddChordDiagramCommand(null!, new ChordDiagramMark()));
        Assert.Throws<ArgumentNullException>(() => new AddChordDiagramCommand(new SequencerTrack(), null!));
        Assert.Throws<ArgumentNullException>(() => new RemoveChordDiagramCommand(null!, new ChordDiagramMark()));
        Assert.Throws<ArgumentNullException>(() => new RemoveChordDiagramCommand(new SequencerTrack(), null!));
    }

    // ---- 印刷用の配置 ----

    [Fact]
    public void 印刷用の配置は指定の幅()
    {
        var (score, _, _, _) = Create(new NoteEvent(0, 480, 60, 100));
        ScoreLayout layout = score.LayoutFor(500, 7)!;
        Assert.Equal(500, layout.Options.Width);
        Assert.Equal(7, layout.Options.StaffSpace);
    }

    // ---- ピアノロールに追加したもの ----

    [Fact]
    public void ピアノロール_ノートを選ぶ_ほかのトラックのノートは無視()
    {
        var a = new NoteEvent(0, 480, 64, 100);
        var (_, _, roll, _) = Create(a);
        Assert.Throws<ArgumentNullException>(() => roll.SelectNote(null!, false));
        roll.SelectNote(new NoteEvent(), false);
        Assert.Empty(roll.Selection);
        roll.SelectNote(a, true);
        Assert.Single(roll.Selection);

        var doc = new SequencerDocument();
        doc.Load(new SequencerProject(), null);
        var empty = new PianoRollViewModel(doc);
        empty.SelectNote(a, false);
        Assert.Empty(empty.Selection);
    }

    [Fact]
    public void ピアノロール_長さの変更_0以下は無視()
    {
        var a = new NoteEvent(0, 480, 64, 100);
        var (_, _, roll, _) = Create(a);
        roll.SelectNote(a, false);
        Assert.False(roll.SetSelectedLength(0));
        Assert.True(roll.SetSelectedLength(240));
        Assert.Equal(240, a.LengthTicks);
    }

    [Fact]
    public void ピアノロール_高さを変えると弦の指定は自動に戻る_クオンタイズでは残る()
    {
        var a = new NoteEvent(5, 480, 64, 100) { TabString = 2 };
        var (_, _, roll, _) = Create(a);
        roll.SelectNote(a, false);
        Assert.True(roll.Quantize());
        Assert.Equal(2, a.TabString);
        Assert.True(roll.Transpose(1));
        Assert.Null(a.TabString);
    }

    // ---- 保存と複製 ----

    [Fact]
    public void ノートの複製と写しに弦の指定が入る()
    {
        var a = new NoteEvent(0, 480, 64, 100) { TabString = 4 };
        Assert.Equal(4, a.Clone().TabString);
        var b = new NoteEvent();
        b.CopyFrom(a);
        Assert.Equal(4, b.TabString);
    }

    [Fact]
    public void 保存と読み込み_設定が残る()
    {
        var project = SequencerProject.CreateDefault();
        SequencerTrack track = project.Tracks[0];
        track.Notation.Clef = ClefMode.Treble8vb;
        track.Notation.TuningNotes = new List<int> { 43, 38, 33, 28 };
        track.Notation.TuningName = "ベース 4弦";
        track.Notation.ChordDiagrams.Add(new ChordDiagramMark(480, "E", new[] { 0, 2, 2, 0 }));
        track.Notes.Add(new NoteEvent(0, 480, 40, 100) { TabString = 3 });
        SequencerProject loaded = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(project));
        TrackNotation n = loaded.Tracks[0].Notation;
        Assert.Equal(ClefMode.Treble8vb, n.Clef);
        Assert.Equal(new[] { 43, 38, 33, 28 }, n.TuningNotes);
        Assert.Equal("ベース 4弦", n.TuningName);
        Assert.Equal("E", n.ChordDiagrams.Single().ChordName);
        Assert.Equal(new[] { 0, 2, 2, 0 }, n.ChordDiagrams.Single().Frets);
        Assert.Equal(3, loaded.Tracks[0].Notes[0].TabString);
    }

    [Fact]
    public void 読み込み_古いファイルは既定値_範囲外は直す()
    {
        string old = """{"version":1,"tracks":[{"name":"a","notes":[{"startTick":0,"lengthTicks":10,"note":60,"velocity":100,"tabString":9}]}],"ticksPerQuarter":480}""";
        SequencerTrack t = ProjectSerializer.Deserialize(old).Tracks[0];
        Assert.Equal(ClefMode.Auto, t.Notation.Clef);
        Assert.Equal(TabTunings.GuitarStandard.OpenNotes, t.Notation.TuningNotes);
        Assert.Null(t.Notes[0].TabString);

        string bad = """
            {"version":1,"ticksPerQuarter":480,"tracks":[
              {"name":"a","notation":null,"notes":[{"startTick":0,"lengthTicks":10,"note":60,"tabString":0}]},
              {"name":"b","notation":{"clef":99,"tuningNotes":[1,2],"tuningName":"x","chordDiagrams":null}},
              {"name":"c","notation":{"tuningNotes":[60,55,50,45],"tuningName":null,"chordDiagrams":[null,{"tick":-1,"chordName":"C","frets":[0]},{"tick":0,"chordName":" ","frets":[0]},{"tick":0,"chordName":"C","frets":null},{"tick":0,"chordName":"C","frets":[0]}]}},
              {"name":"d","notation":{"tuningNotes":[64,59,55,50,45,40],"tuningName":null}}
            ]}
            """;
        SequencerProject p = ProjectSerializer.Deserialize(bad);
        Assert.NotNull(p.Tracks[0].Notation);
        Assert.Null(p.Tracks[0].Notes[0].TabString);
        Assert.Equal(ClefMode.Auto, p.Tracks[1].Notation.Clef);
        Assert.Equal(TabTunings.GuitarStandard.Name, p.Tracks[1].Notation.TuningName);
        Assert.Empty(p.Tracks[1].Notation.ChordDiagrams);
        Assert.Equal(TabTunings.CustomName, p.Tracks[2].Notation.TuningName);
        Assert.Single(p.Tracks[2].Notation.ChordDiagrams);
        Assert.Equal(TabTunings.GuitarStandard.Name, p.Tracks[3].Notation.TuningName);
    }

    // ---- シーケンサー画面とのつながり ----

    [Fact]
    public void シーケンサー_表示の切り替え()
    {
        _seq = new SequencerViewModel(_env.CreateContext());
        Assert.Equal(SequencerDisplay.PianoRoll, _seq.Display);
        Assert.True(_seq.IsPianoRollVisible);
        Assert.False(_seq.IsScoreVisible);
        Assert.Equal(4, _seq.Displays.Count);

        _seq.Display = SequencerDisplay.Tab;
        Assert.Equal(ScoreView.Tab, _seq.Score.View);
        Assert.True(_seq.IsScoreVisible);
        _seq.Display = SequencerDisplay.ScoreAndTab;
        Assert.Equal(ScoreView.ScoreAndTab, _seq.Score.View);
        _seq.Display = SequencerDisplay.Score;
        Assert.Equal(ScoreView.Score, _seq.Score.View);
        _seq.Display = SequencerDisplay.PianoRoll;
        Assert.Equal(ScoreView.Score, _seq.Score.View);
        Assert.True(_seq.IsPianoRollVisible);
    }

    [Fact]
    public void シーケンサー_ボタン_試し弾きとメッセージ()
    {
        _seq = new SequencerViewModel(_env.CreateContext());
        SequencerTrack track = _seq.Document.SelectedTrack!;
        var a = new NoteEvent(480, 480, 64, 100);
        _seq.Document.History.Execute(new AddNotesCommand(track, new[] { a }));
        _seq.Score.SetWidth(3000);

        // ダイアグラム：選択がなければ再生位置、あれば選択中の最初の音
        _seq.Score.DiagramChordText = "C";
        _seq.InsertChordDiagramCommand.Execute(null);
        Assert.Equal(0, track.Notation.ChordDiagrams[^1].Tick);
        _seq.PianoRoll.SelectNote(a, false);
        _seq.InsertChordDiagramCommand.Execute(null);
        Assert.Equal(480, track.Notation.ChordDiagrams[^1].Tick);

        _seq.StringDownCommand.Execute(null);
        Assert.Equal(2, a.TabString);
        _seq.StringUpCommand.Execute(null);
        Assert.Equal(1, a.TabString);
        _seq.ResetStringsCommand.Execute(null);
        Assert.Null(a.TabString);
        _seq.Score.InputDuration = NoteDurations.All[2];
        _seq.ApplyLengthCommand.Execute(null);
        Assert.Equal(960, a.LengthTicks);

        _seq.StringUpCommand.Execute(null);
        Assert.Contains("ほかの弦", _env.Status.Messages[^1]);

        // 譜面で音符を押すと試し弾きする（シンセに届く）
        var (x, y) = StaffPoint(_seq.Score, 480, 0);
        _seq.Score.MouseDown(x, y, false);
        _seq.Score.MouseUp();
        Assert.Contains(_env.Factory.Created, s => s.Log.Any(l => l.StartsWith("on 64", StringComparison.Ordinal)));
    }

    // ---- 網羅のための追加 ----

    [Fact]
    public void 受け取る人がいなくても通知で落ちない()
    {
        var a = new NoteEvent(0, 480, 64, 100);
        var low = new NoteEvent(480, 480, 41, 100);
        var (score, _, roll, track) = Create(a, low);

        // 再描画・試し弾き・メッセージの受け取り手なし
        roll.Invalidate();
        var (x, y) = StaffPoint(score, 0, 12);
        score.MouseDown(x, y, false);
        score.MouseUp();
        roll.SelectNote(low, false);
        Assert.False(score.ChangeString(-1));
        roll.Tool = EditTool.Pencil;
        score.View = ScoreView.Tab;
        SystemLayout s = score.Layout!.Systems[0];
        score.MouseDown(s.Measures[0].XOf(960), s.TabTop!.Value, false);
        score.View = ScoreView.Score;
        score.IsNoteAllowed = _ => false;
        (x, y) = StaffPoint(score, 960, 0);
        score.MouseDown(x, y, false);
        Assert.Equal(2, track.Notes.Count);
    }

    [Fact]
    public void 弦の変更_途中の弦で弾けなければその先の弦()
    {
        // F2(41) は 6弦1フレット。高い弦へ：5弦（A2=45）では弾けない → その先もすべて弾けない
        var low = new NoteEvent(0, 480, 41, 100);

        // G3(55) を 4弦5フレットに指定 → 高い弦へは 3弦開放
        var g = new NoteEvent(480, 480, 55, 100) { TabString = 4 };
        var (score, _, roll, _) = Create(low, g);
        roll.SelectNote(low, false);
        Assert.False(score.ChangeString(-1));
        roll.SelectNote(g, false);
        Assert.True(score.ChangeString(-1));
        Assert.Equal(3, g.TabString);
    }

    [Fact]
    public void TABの位置_譜面にないノートはnull_表示の切り替え_同じ値()
    {
        var (score, _, _, track) = Create();
        Assert.Null(score.PositionOf(new NoteEvent(0, 1, 60, 1)));
        track.IsDrum = true;
        score.Rebuild();
        Assert.Null(score.PositionOf(new NoteEvent(0, 1, 60, 1)));

        _seq = new SequencerViewModel(_env.CreateContext());
        int count = 0;
        _seq.PropertyChanged += (_, e) => count += e.PropertyName == nameof(SequencerViewModel.IsScoreVisible) ? 1 : 0;
        _seq.Display = SequencerDisplay.PianoRoll;
        Assert.Equal(0, count);
    }

    [Fact]
    public void ダイアグラム_挿入の名前と元に戻す()
    {
        var (score, doc, _, track) = Create();
        Assert.True(score.InsertChordDiagram(0));
        Assert.Equal("コードダイアグラムの挿入", doc.History.UndoName);
        Assert.True(doc.History.Undo());
        Assert.Empty(track.Notation.ChordDiagrams);
    }
}
