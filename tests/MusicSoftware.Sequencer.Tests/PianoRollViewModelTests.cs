using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// PianoRollViewModel のテスト。既定の表示：1ティック＝0.1px（4分音符＝48px）、1段＝12px、いちばん上＝84。
/// ノート60の段は y=288～300。
/// </summary>
public class PianoRollViewModelTests
{
    private const double Y60 = 290;

    private static (PianoRollViewModel Roll, SequencerDocument Doc, SequencerTrack Track) Create(params NoteEvent[] notes)
    {
        var doc = new SequencerDocument();
        doc.Project.Tracks[0].Notes.AddRange(notes);
        var roll = new PianoRollViewModel(doc);
        return (roll, doc, doc.Project.Tracks[0]);
    }

    private static (PianoRollViewModel Roll, SequencerDocument Doc) CreateWithoutTrack()
    {
        var doc = new SequencerDocument();
        doc.Load(new SequencerProject(), null);
        return (new PianoRollViewModel(doc), doc);
    }

    [Fact]
    public void 作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PianoRollViewModel(null!));
    }

    [Fact]
    public void 座標の変換()
    {
        var (roll, _, _) = Create();
        roll.ScrollTick = 480;
        Assert.Equal(48, roll.TickToX(960), 6);
        Assert.Equal(960, roll.XToTick(48), 6);
        Assert.Equal(288, roll.NoteToY(60));
        Assert.Equal(60, roll.YToNote(Y60));
        Assert.Equal(127, roll.YToNote(-1000));
        Assert.Equal(0, roll.YToNote(100000));
    }

    [Fact]
    public void 表示範囲_範囲に丸め_変わったら再描画()
    {
        var (roll, _, _) = Create();
        int count = 0;
        roll.Invalidated += (_, _) => count++;
        roll.PixelsPerTick = 100;
        Assert.Equal(PianoRollViewModel.MaxPixelsPerTick, roll.PixelsPerTick);
        roll.PixelsPerTick = 0;
        Assert.Equal(PianoRollViewModel.MinPixelsPerTick, roll.PixelsPerTick);
        roll.NoteHeight = 1;
        Assert.Equal(4, roll.NoteHeight);
        roll.ScrollTick = -5;
        Assert.Equal(0, roll.ScrollTick);
        roll.TopNote = 500;
        Assert.Equal(127, roll.TopNote);
        Assert.Equal(4, count);

        // 同じ値なら再描画しない
        roll.TopNote = 127;
        roll.ScrollTick = 0;
        roll.NoteHeight = 4;
        roll.PixelsPerTick = 0;
        Assert.Equal(4, count);
    }

    [Fact]
    public void 拡大_指定位置のティックは動かない()
    {
        var (roll, _, _) = Create();
        roll.ScrollTick = 1000;
        double tick = roll.XToTick(100);
        roll.ZoomAt(2, 100);
        Assert.Equal(0.2, roll.PixelsPerTick, 6);
        Assert.Equal(tick, roll.XToTick(100), 6);
    }

    [Fact]
    public void 横の長さ_最低64小節_ノートがあれば最後から4小節先まで()
    {
        var (roll, _, track) = Create();
        Assert.Equal(1920 * 64, roll.ContentTicks);
        track.Notes.Add(new NoteEvent(1920 * 100, 10, 60, 100));
        Assert.Equal((1920 * 104) + 10, roll.ContentTicks);
    }

    [Fact]
    public void 当たり判定()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var b = new NoteEvent(240, 480, 60, 100);
        var shortNote = new NoteEvent(960, 40, 60, 100);
        var (roll, _, _) = Create(a, b, shortNote);
        Assert.Equal((b, false), roll.HitTest(30, Y60));
        Assert.Equal((a, false), roll.HitTest(10, Y60));
        Assert.Equal((b, true), roll.HitTest(70, Y60));
        Assert.Equal((null, false), roll.HitTest(80, Y60));
        Assert.Equal((null, false), roll.HitTest(10, Y60 + 12));
        Assert.Equal((null, false), roll.HitTest(10, -1));

        // 短いノートは右半分だけが長さ変更の取っ手
        Assert.Equal((shortNote, false), roll.HitTest(96.5, Y60));
        Assert.Equal((shortNote, true), roll.HitTest(99.5, Y60));
    }

    [Fact]
    public void トラックがなければ何もしない()
    {
        var (roll, _) = CreateWithoutTrack();
        Assert.Equal((null, false), roll.HitTest(0, 0));
        roll.MouseDown(0, Y60, false);
        roll.MouseMove(10, Y60);
        roll.MouseUp();
        roll.VelocityMouseDown(0, 0, 10);
        roll.VelocityMouseMove(0, 0, 10);
        roll.VelocityMouseUp();
        roll.SelectAll();
        Assert.Empty(roll.Selection);
        Assert.False(roll.DeleteSelection());
        Assert.False(roll.Paste(0));
        Assert.False(roll.Quantize());
    }

    [Fact]
    public void 鉛筆_空いた場所に置いてドラッグで長さ_1つの操作で元に戻せる()
    {
        var (roll, doc, track) = Create();
        roll.Tool = EditTool.Pencil;
        var previews = new List<NotePreviewEventArgs>();
        roll.PreviewRequested += (_, e) => previews.Add(e);

        roll.MouseDown(30, Y60, false);
        NoteEvent n = Assert.Single(track.Notes);
        Assert.Equal((240L, 120L, 60, 100), (n.StartTick, n.LengthTicks, n.Note, n.Velocity));
        Assert.True(roll.IsSelected(n));
        roll.MouseMove(72, Y60);
        Assert.Equal(480, n.LengthTicks);
        roll.MouseUp();
        Assert.Equal(new[] { true, false }, previews.Select(p => p.IsOn));
        Assert.All(previews, p => Assert.Equal(60, p.Note));

        // 次に置くノートは前の長さ
        roll.MouseDown(200, Y60, false);
        roll.MouseUp();
        Assert.Equal(480, track.Notes[1].LengthTicks);

        doc.History.Undo();
        doc.History.Undo();
        Assert.Empty(track.Notes);
        Assert.Empty(roll.Selection);
    }

    [Fact]
    public void 鉛筆_ノートの上なら移動()
    {
        var n = new NoteEvent(0, 480, 60, 100);
        var (roll, _, track) = Create(n);
        roll.Tool = EditTool.Pencil;
        roll.MouseDown(10, Y60, false);
        roll.MouseMove(10 + 48, Y60 - 12);
        roll.MouseUp();
        Assert.Single(track.Notes);
        Assert.Equal((480L, 61), (n.StartTick, n.Note));
    }

    [Fact]
    public void 選択_ドラッグで移動しグリッドに合わせる_元に戻せる()
    {
        var n = new NoteEvent(0, 480, 60, 100);
        var (roll, doc, _) = Create(n);
        roll.MouseDown(10, Y60, false);
        Assert.True(roll.IsSelected(n));
        roll.MouseMove(10 + 100, Y60 - 24);
        Assert.Equal(960, n.StartTick);
        Assert.Equal(62, n.Note);
        roll.MouseUp();
        Assert.Equal("ノートの移動", doc.History.UndoName);
        doc.History.Undo();
        Assert.Equal((0L, 60), (n.StartTick, n.Note));
    }

    [Fact]
    public void 選択_移動は0より前と音域の外に出さない()
    {
        var a = new NoteEvent(480, 120, 126, 100);
        var b = new NoteEvent(960, 120, 120, 100);
        var (roll, _, _) = Create(a, b);
        roll.SelectAll();
        roll.TopNote = 127;
        double y = roll.NoteToY(126) + 1;
        roll.MouseDown(roll.TickToX(500), y, false);
        roll.MouseMove(roll.TickToX(500) - 500, y - 120);
        Assert.Equal((0L, 127), (a.StartTick, a.Note));
        Assert.Equal((480L, 121), (b.StartTick, b.Note));
        roll.MouseMove(roll.TickToX(500), y + 10000);
        Assert.Equal(0, Math.Min(a.Note, b.Note));
    }

    [Fact]
    public void 選択_動かさずに離したら履歴に積まない()
    {
        var (roll, doc, _) = Create(new NoteEvent(0, 480, 60, 100));
        roll.MouseDown(10, Y60, false);
        roll.MouseUp();
        Assert.False(doc.History.CanUndo);
    }

    [Fact]
    public void 選択_右端のドラッグで長さ変更_最短は1マス()
    {
        var n = new NoteEvent(0, 480, 60, 100);
        var (roll, doc, _) = Create(n);
        roll.MouseDown(46, Y60, false);
        roll.MouseMove(96, Y60);
        Assert.Equal(960, n.LengthTicks);
        roll.MouseMove(-100, Y60);
        Assert.Equal(120, n.LengthTicks);
        roll.MouseUp();
        Assert.Equal("ノートの長さ変更", doc.History.UndoName);
    }

    [Fact]
    public void 選択_グリッドなしなら長さの最短は1ティック()
    {
        var n = new NoteEvent(0, 480, 60, 100);
        var (roll, _, _) = Create(n);
        roll.GridTicks = 0;
        roll.MouseDown(46, Y60, false);
        roll.MouseMove(-100, Y60);
        Assert.Equal(1, n.LengthTicks);
    }

    [Fact]
    public void 選択_選択済みのノートをつかむと全体を動かす()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var b = new NoteEvent(0, 480, 64, 100);
        var (roll, _, _) = Create(a, b);
        roll.SelectAll();
        roll.MouseDown(10, Y60, false);
        roll.MouseMove(58, Y60);
        roll.MouseUp();
        Assert.Equal(480, a.StartTick);
        Assert.Equal(480, b.StartTick);
    }

    [Fact]
    public void 選択_Ctrlクリックで選択の切り替え_ドラッグしない()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var b = new NoteEvent(960, 480, 60, 100);
        var (roll, _, _) = Create(a, b);
        roll.MouseDown(10, Y60, false);
        roll.MouseUp();
        roll.MouseDown(100, Y60, true);
        Assert.Equal(2, roll.Selection.Count);
        roll.MouseMove(200, Y60);
        Assert.Equal(960, b.StartTick);
        roll.MouseUp();
        roll.MouseDown(100, Y60, true);
        roll.MouseUp();
        Assert.Equal(new[] { a }, roll.Selection);
    }

    [Fact]
    public void 選択_空いた場所からの範囲選択_Ctrlなら追加()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var b = new NoteEvent(960, 480, 60, 100);
        var c = new NoteEvent(960, 480, 70, 100);
        var (roll, _, _) = Create(a, b, c);
        roll.MouseDown(10, Y60, false);
        roll.MouseUp();
        roll.MouseDown(90, Y60 + 20, false);
        Assert.Empty(roll.Selection);
        roll.MouseMove(110, Y60 - 5);
        Assert.NotNull(roll.SelectionRectangle);
        Assert.Equal(new[] { b }, roll.Selection);
        roll.MouseUp();
        Assert.Null(roll.SelectionRectangle);

        roll.MouseDown(90, Y60 - 120, true);
        roll.MouseMove(110, Y60 - 130);
        roll.MouseUp();
        Assert.Equal(2, roll.Selection.Count);
        Assert.Contains(c, roll.Selection);
    }

    [Fact]
    public void 消しゴム_クリックとドラッグで消す_まとめて元に戻せる()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var b = new NoteEvent(960, 480, 60, 100);
        var (roll, doc, track) = Create(a, b);
        roll.Tool = EditTool.Eraser;
        roll.SelectAll();
        roll.MouseDown(10, Y60, false);
        Assert.DoesNotContain(a, roll.Selection);
        roll.MouseMove(50, Y60);
        roll.MouseMove(100, Y60);
        roll.MouseUp();
        Assert.Empty(track.Notes);
        doc.History.Undo();
        Assert.Equal(2, track.Notes.Count);

        // 何も消さなければ履歴に積まない
        doc.History.Clear();
        roll.MouseDown(500, Y60, false);
        roll.MouseUp();
        Assert.False(doc.History.CanUndo);
    }

    [Fact]
    public void ボタンを押していないときの移動は何もしない()
    {
        var n = new NoteEvent(0, 480, 60, 100);
        var (roll, _, _) = Create(n);
        roll.MouseMove(100, Y60);
        Assert.Equal(0, n.StartTick);
    }

    [Fact]
    public void ドラッグ中にトラックがなくなっても安全に終わる()
    {
        var (roll, doc, _) = Create(new NoteEvent(0, 480, 60, 100));
        roll.MouseDown(10, Y60, false);
        doc.Load(new SequencerProject(), null);
        roll.MouseUp();
        Assert.False(doc.History.CanUndo);
    }

    [Fact]
    public void ベロシティ欄_位置のノートの強さを変える_まとめて元に戻せる()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var b = new NoteEvent(480, 480, 60, 100);
        var (roll, doc, _) = Create(a, b);
        roll.VelocityMouseDown(1, 0, 100);
        Assert.Equal(127, a.Velocity);
        roll.VelocityMouseMove(47, 50, 100);
        Assert.Equal(64, b.Velocity);
        roll.VelocityMouseMove(300, 100, 100);
        roll.VelocityMouseUp();
        Assert.Equal("ベロシティの変更", doc.History.UndoName);
        doc.History.Undo();
        Assert.Equal(100, a.Velocity);
        Assert.Equal(100, b.Velocity);
    }

    [Fact]
    public void ベロシティ欄_選択があれば選択中だけ_高さ0は無視_押していなければ無視()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var b = new NoteEvent(0, 480, 64, 100);
        var (roll, doc, _) = Create(a, b);
        roll.VelocityMouseMove(0, 0, 100);
        Assert.Equal(100, a.Velocity);
        roll.MouseDown(10, Y60, false);
        roll.MouseUp();
        roll.VelocityMouseDown(0, 100, 100);
        Assert.Equal(1, a.Velocity);
        Assert.Equal(100, b.Velocity);
        roll.VelocityMouseMove(0, 0, 0);
        Assert.Equal(1, a.Velocity);
        roll.VelocityMouseUp();
        roll.VelocityMouseUp();
        Assert.Equal("ベロシティの変更", doc.History.UndoName);
    }

    [Fact]
    public void 選択中の強さをまとめて変える()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var (roll, doc, _) = Create(a);
        roll.SetSelectedVelocity(50);
        Assert.Equal(100, a.Velocity);
        Assert.False(doc.History.CanUndo);
        roll.SelectAll();
        roll.SetSelectedVelocity(500);
        Assert.Equal(127, a.Velocity);
    }

    [Fact]
    public void 削除_選択がなければ何もしない_あれば元に戻せる()
    {
        var a = new NoteEvent(0, 480, 60, 100);
        var (roll, doc, track) = Create(a);
        Assert.False(roll.DeleteSelection());
        roll.SelectAll();
        Assert.True(roll.DeleteSelection());
        Assert.Empty(track.Notes);
        doc.History.Undo();
        Assert.Single(track.Notes);
    }

    [Fact]
    public void コピーと貼り付け_位置はグリッドに切り捨て_貼り付けたものを選択()
    {
        var a = new NoteEvent(480, 120, 60, 100);
        var b = new NoteEvent(600, 120, 62, 90);
        var (roll, _, track) = Create(a, b);
        Assert.False(roll.Copy());
        Assert.False(roll.Paste(0));
        roll.SelectAll();
        var changed = new List<string?>();
        roll.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.True(roll.Copy());
        Assert.True(roll.HasClipboard);
        Assert.Contains(nameof(roll.HasClipboard), changed);
        Assert.True(roll.Paste(1930));
        Assert.Equal(4, track.Notes.Count);
        Assert.Equal(new long[] { 1920, 2040 }, roll.Selection.Select(n => n.StartTick).OrderBy(t => t));
        Assert.True(roll.Paste(-100));
        Assert.Contains(track.Notes, n => n.StartTick == 0 && n.Note == 60 && !ReferenceEquals(n, a));
    }

    [Fact]
    public void 切り取り()
    {
        var a = new NoteEvent(0, 120, 60, 100);
        var (roll, _, track) = Create(a);
        Assert.False(roll.Cut());
        roll.SelectAll();
        Assert.True(roll.Cut());
        Assert.Empty(track.Notes);
        Assert.True(roll.HasClipboard);
    }

    [Fact]
    public void 高さの変更_範囲外になるなら何もしない()
    {
        var a = new NoteEvent(0, 120, 120, 100);
        var (roll, _, _) = Create(a);
        Assert.False(roll.Transpose(1));
        roll.SelectAll();
        Assert.True(roll.Transpose(7));
        Assert.Equal(127, a.Note);
        Assert.False(roll.Transpose(1));
        Assert.False(roll.Transpose(-128));
    }

    [Fact]
    public void 前後への移動_0より前には出さない()
    {
        var a = new NoteEvent(120, 120, 60, 100);
        var (roll, _, _) = Create(a);
        Assert.False(roll.Nudge(120));
        roll.SelectAll();
        Assert.True(roll.Nudge(-120));
        Assert.Equal(0, a.StartTick);
        Assert.False(roll.Nudge(-1));
    }

    [Fact]
    public void クオンタイズ_選択がなければ全部_変化がなければ何もしない()
    {
        var a = new NoteEvent(130, 100, 60, 100);
        var b = new NoteEvent(250, 100, 62, 100);
        var (roll, doc, _) = Create(a, b);
        Assert.True(roll.Quantize());
        Assert.Equal((120L, 120L), (a.StartTick, a.LengthTicks));
        Assert.Equal((240L, 120L), (b.StartTick, b.LengthTicks));
        Assert.Equal("クオンタイズ", doc.History.UndoName);
        Assert.False(roll.Quantize());

        a.StartTick = 170;
        b.StartTick = 250;
        roll.MouseDown(roll.TickToX(180), Y60, false);
        roll.MouseUp();
        roll.GridTicks = 240;
        Assert.True(roll.Quantize());
        Assert.Equal(240, a.StartTick);
        Assert.Equal(250, b.StartTick);
    }

    [Fact]
    public void 元に戻すで消えたノートは選択から外れる_トラックを変えたら選択を外す()
    {
        var (roll, doc, track) = Create();
        roll.Tool = EditTool.Pencil;
        roll.MouseDown(10, Y60, false);
        roll.MouseUp();
        Assert.Single(roll.Selection);
        doc.History.Undo();
        Assert.Empty(roll.Selection);

        doc.History.Redo();
        roll.SelectAll();
        doc.Project.Tracks.Add(new SequencerTrack());
        doc.SelectedTrackIndex = 1;
        Assert.Empty(roll.Selection);
        Assert.Single(track.Notes);
    }

    [Fact]
    public void 選択を外す()
    {
        var (roll, _, _) = Create(new NoteEvent(0, 10, 60, 100));
        roll.SelectAll();
        roll.ClearSelection();
        Assert.Empty(roll.Selection);
    }

    [Fact]
    public void 鉛筆_Ctrlを押していても選択の切り替えにはしない()
    {
        var n = new NoteEvent(0, 480, 60, 100);
        var (roll, _, _) = Create(n);
        roll.Tool = EditTool.Pencil;
        roll.MouseDown(10, Y60, true);
        roll.MouseMove(58, Y60);
        roll.MouseUp();
        Assert.Equal(480, n.StartTick);
    }

    [Fact]
    public void 範囲選択_四角形の上下左右の外にあるノートは選ばない()
    {
        // 四角形は x=100～200（ティック 1000～2000）、ノート 59～61 の段
        var inside = new NoteEvent(1200, 240, 60, 100);
        var left = new NoteEvent(0, 240, 60, 100);
        var right = new NoteEvent(2400, 240, 60, 100);
        var above = new NoteEvent(1200, 240, 70, 100);
        var below = new NoteEvent(1200, 240, 50, 100);
        var (roll, _, _) = Create(inside, left, right, above, below);
        roll.MouseDown(100, roll.NoteToY(61) + 1, false);
        roll.MouseMove(200, roll.NoteToY(59) + 1);
        roll.MouseUp();
        Assert.Equal(new[] { inside }, roll.Selection);
    }

    // ───── コードツール・置ける音の制限 ─────

    [Fact]
    public void コード_クリックした段のオクターブに和音を置き_ドラッグで全部の長さ_1つの操作()
    {
        var (roll, doc, track) = Create();
        roll.Tool = EditTool.Chord;
        roll.Chord = ChordSymbol.Parse("Am");
        var previews = new List<NotePreviewEventArgs>();
        roll.PreviewRequested += (_, e) => previews.Add(e);
        roll.MouseDown(30, Y60, false);
        Assert.Equal(new[] { 69, 72, 76 }, track.Notes.Select(n => n.Note).OrderBy(n => n));
        Assert.Equal(3, roll.Selection.Count);
        roll.MouseMove(72, Y60);
        roll.MouseUp();
        Assert.All(track.Notes, n => Assert.Equal((240L, 480L), (n.StartTick, n.LengthTicks)));
        Assert.Equal(3, previews.Count(p => p.IsOn));
        Assert.Equal(3, previews.Count(p => !p.IsOn));
        Assert.Equal("コードの入力", doc.History.UndoName);
        doc.History.Undo();
        Assert.Empty(track.Notes);
    }

    [Fact]
    public void コード_転回形()
    {
        var (roll, _, track) = Create();
        roll.Tool = EditTool.Chord;
        roll.Chord = ChordSymbol.Parse("C");
        roll.Inversion = 1;
        roll.MouseDown(0, Y60, false);
        roll.MouseUp();
        Assert.Equal(new[] { 64, 67, 72 }, track.Notes.Select(n => n.Note).OrderBy(n => n));
    }

    [Fact]
    public void コード_コード名が読めないとき_高さが範囲外のときは置かずに知らせる()
    {
        var (roll, doc, track) = Create();
        roll.Tool = EditTool.Chord;
        var messages = new List<string>();
        roll.PlacementRejected += (_, m) => messages.Add(m);
        roll.MouseDown(0, Y60, false);
        roll.MouseUp();
        Assert.Contains("コード名を入力してください", messages[0]);

        // ルートを 132（範囲外）に置く Cm/Bb の分数コードでも、範囲内の音があれば置く。すべて範囲外なら置かない
        roll.Chord = ChordSymbol.Parse("B");
        roll.Inversion = 2;
        roll.TopNote = 127;
        roll.MouseDown(0, roll.NoteToY(127) + 1, false);
        roll.MouseUp();
        Assert.Empty(track.Notes);
        Assert.Contains("この高さにはコードを置けません", messages[1]);
        Assert.False(doc.History.CanUndo);
    }

    [Fact]
    public void コード_置ける音の制限を受けない()
    {
        var (roll, _, track) = Create();
        roll.IsNoteAllowed = n => n % 12 == 0;
        roll.Tool = EditTool.Chord;
        roll.Chord = ChordSymbol.Parse("C");
        roll.MouseDown(0, Y60, false);
        roll.MouseUp();
        Assert.Equal(3, track.Notes.Count);
    }

    [Fact]
    public void 鉛筆_置けない段には置かない()
    {
        var (roll, doc, track) = Create();
        roll.IsNoteAllowed = n => n != 60;
        roll.Tool = EditTool.Pencil;
        string? message = null;
        roll.PlacementRejected += (_, m) => message = m;
        roll.MouseDown(0, Y60, false);
        roll.MouseUp();
        Assert.Empty(track.Notes);
        Assert.Contains("この段には置けません", message);
        Assert.False(doc.History.CanUndo);
        roll.MouseDown(0, Y60 - 12, false);
        roll.MouseUp();
        Assert.Single(track.Notes);
    }

    [Fact]
    public void 置けないときの通知_受け取り手がいなくても例外にならない()
    {
        var (roll, _, track) = Create();

        // コード未入力
        roll.Tool = EditTool.Chord;
        roll.MouseDown(0, Y60, false);
        roll.MouseUp();

        // コードの音がすべて範囲外
        roll.Chord = ChordSymbol.Parse("B");
        roll.Inversion = 2;
        roll.TopNote = 127;
        roll.MouseDown(0, roll.NoteToY(127) + 1, false);
        roll.MouseUp();

        // 鉛筆で置けない段
        roll.Tool = EditTool.Pencil;
        roll.IsNoteAllowed = _ => false;
        roll.MouseDown(0, 10, false);
        roll.MouseUp();
        Assert.Empty(track.Notes);
    }

    [Fact]
    public void 移動_置けない段に来るときは前の高さのまま()
    {
        var n = new NoteEvent(0, 480, 60, 100);
        var (roll, _, _) = Create(n);

        // 60・62・64 だけ置ける
        roll.IsNoteAllowed = x => x is 60 or 62 or 64;
        roll.MouseDown(10, Y60, false);
        roll.MouseMove(10, Y60 - 12);
        Assert.Equal(60, n.Note);
        roll.MouseMove(10, Y60 - 24);
        Assert.Equal(62, n.Note);
        roll.MouseMove(10, Y60 - 36);
        Assert.Equal(62, n.Note);
        roll.MouseMove(10, Y60);
        Assert.Equal(60, n.Note);
        roll.MouseUp();
    }

    [Fact]
    public void 高さの変更_制限があれば置ける段まで進める_1オクターブ先までなければ何もしない()
    {
        var n = new NoteEvent(0, 480, 60, 100);
        var (roll, _, _) = Create(n);
        roll.SelectAll();
        roll.IsNoteAllowed = x => x is 60 or 63 or 72;
        Assert.True(roll.Transpose(1));
        Assert.Equal(63, n.Note);
        Assert.True(roll.Transpose(1));
        Assert.Equal(72, n.Note);
        Assert.True(roll.Transpose(-1));
        Assert.Equal(63, n.Note);
        roll.IsNoteAllowed = x => x == 63;
        Assert.False(roll.Transpose(1));
        Assert.False(roll.Transpose(0));
        Assert.Equal(63, n.Note);
    }
}
