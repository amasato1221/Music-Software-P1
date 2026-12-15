using Avalonia;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>ピアノロールの欄の判定・ホイール・カーソル・線の間隔のテスト（画面を出さない）。複合条件は MCC 表のとおり。</summary>
public class PianoRollLayoutTests
{
    private static readonly Size Size = new(600, 400);

    [Fact]
    public void 欄の大きさは鍵盤とルーラーとベロシティ欄を除く()
    {
        Assert.Equal(544, PianoRollLayout.NotesWidth(Size));
        Assert.Equal(304, PianoRollLayout.NotesHeight(Size));

        // 小さすぎるときは 0
        Assert.Equal(0, PianoRollLayout.NotesWidth(new Size(10, 10)));
        Assert.Equal(0, PianoRollLayout.NotesHeight(new Size(10, 10)));
    }

    // CanDraw：幅 > 鍵盤 ∧ 高さ > ルーラー＋ベロシティ欄（MCC：TT・FT・TF）
    [Theory]
    [InlineData(57, 97, true)]
    [InlineData(56, 200, false)]
    [InlineData(100, 96, false)]
    public void 描ける大きさか(double w, double h, bool expected) =>
        Assert.Equal(expected, PianoRollLayout.CanDraw(new Size(w, h)));

    // 欄の判定：ノートの欄の下端は 24＋304＝328
    [Theory]
    [InlineData(100, 10, RollArea.Ruler)] // Y<24 ∧ X≥56
    [InlineData(56, 0, RollArea.Ruler)] // 境目
    [InlineData(10, 10, RollArea.None)] // 左上の角（Y<24 ∧ X<56）
    [InlineData(10, 100, RollArea.Keys)] // X<56 ∧ Y≥24 ∧ Y<328
    [InlineData(55, 24, RollArea.Keys)] // 境目
    [InlineData(10, 350, RollArea.None)] // 左下の「強さ」の文字（X<56 ∧ Y≥328）
    [InlineData(100, 350, RollArea.Velocity)] // X≥56 ∧ Y≥328
    [InlineData(56, 328, RollArea.Velocity)] // 境目
    [InlineData(100, 100, RollArea.Notes)] // X≥56 ∧ 24≤Y<328
    [InlineData(56, 24, RollArea.Notes)] // 境目
    [InlineData(-5, -5, RollArea.None)]
    public void 欄を判定する(double x, double y, RollArea expected) =>
        Assert.Equal(expected, PianoRollLayout.AreaAt(new Point(x, y), Size));

    // ホイール：Ctrl・Shift・横・縦の組み合わせ
    [Theory]
    [InlineData(true, false, 0, 1, WheelAction.Zoom)]
    [InlineData(true, true, 0, -1, WheelAction.Zoom)]
    [InlineData(true, false, 0, 0, WheelAction.None)]
    [InlineData(true, false, 5, 0, WheelAction.None)] // Ctrl は横の動きを使わない
    [InlineData(true, true, 5, 0, WheelAction.None)]
    [InlineData(false, true, 0, 1, WheelAction.ScrollTime)]
    [InlineData(false, true, 0, 0, WheelAction.None)]
    [InlineData(false, true, 3, 0, WheelAction.ScrollTime)] // Shift＋横（縦がない）
    [InlineData(false, false, 3, 1, WheelAction.ScrollTime)] // 横＞縦
    [InlineData(false, false, -3, 1, WheelAction.ScrollTime)]
    [InlineData(false, false, 1, 1, WheelAction.ScrollNotes)] // 横＝縦なら縦
    [InlineData(false, false, 1, 3, WheelAction.ScrollNotes)]
    [InlineData(false, false, 0, -1, WheelAction.ScrollNotes)]
    [InlineData(false, false, 0, 0, WheelAction.None)]
    public void ホイールの操作を決める(bool ctrl, bool shift, double dx, double dy, WheelAction expected) =>
        Assert.Equal(expected, PianoRollLayout.ClassifyWheel(ctrl, shift, dx, dy));

    // Alt（Mac は Option）つき（Issue #167）。判定 !ctrl ∧ alt ∧ 縦≠0 の複数条件網羅と、Ctrl が先に効くこと
    [Theory]
    [InlineData(false, true, false, 0, 1, WheelAction.ZoomNotes)]    // T T T → 縦の拡大
    [InlineData(false, true, true, 0, -1, WheelAction.ZoomNotes)]    // Shift より Alt が先
    [InlineData(true, true, false, 0, 1, WheelAction.Zoom)]          // Ctrl が先（!ctrl が F）
    [InlineData(false, true, false, 2, 0, WheelAction.ScrollTime)]   // 縦が 0 → Alt なしと同じ（横スワイプ）
    [InlineData(false, true, false, 0, 0, WheelAction.None)]         // 縦が 0・横も 0
    [InlineData(false, false, false, 0, 1, WheelAction.ScrollNotes)] // Alt なし
    [InlineData(true, false, false, 0, 1, WheelAction.Zoom)]
    public void ホイールの操作を決める_Altつき(bool ctrl, bool alt, bool shift, double dx, double dy, WheelAction expected) =>
        Assert.Equal(expected, PianoRollLayout.ClassifyWheel(ctrl, alt, shift, dx, dy));

    [Theory]
    [InlineData(WheelAction.ScrollTime, true, 0.5, 1, 120)] // Shift ∧ 縦≠0 → 縦
    [InlineData(WheelAction.ScrollTime, true, 0.5, 0, 60)] // Shift ∧ 縦＝0 → 横
    [InlineData(WheelAction.ScrollTime, false, -1, 0.5, -120)] // Shift なし → 横
    [InlineData(WheelAction.Zoom, false, 3, -1, -120)]
    [InlineData(WheelAction.ScrollNotes, false, 0, 2, 240)]
    [InlineData(WheelAction.None, false, 0, 0, 0)]
    public void ホイールの量を120単位にする(WheelAction action, bool shift, double dx, double dy, double expected) =>
        Assert.Equal(expected, PianoRollLayout.WheelAmount(action, shift, dx, dy));

    [Theory]
    [InlineData(RollArea.Ruler, EditTool.Eraser, true, true, RollCursor.Arrow)]
    [InlineData(RollArea.Keys, EditTool.Pencil, false, false, RollCursor.Arrow)]
    [InlineData(RollArea.Notes, EditTool.Eraser, true, true, RollCursor.Cross)]
    [InlineData(RollArea.Notes, EditTool.Select, true, true, RollCursor.SizeWestEast)]
    [InlineData(RollArea.Notes, EditTool.Pencil, true, false, RollCursor.SizeAll)]
    [InlineData(RollArea.Notes, EditTool.Select, false, true, RollCursor.Arrow)] // 当たりなしの端は無視
    [InlineData(RollArea.Notes, EditTool.Pencil, false, false, RollCursor.Hand)]
    [InlineData(RollArea.Notes, EditTool.Chord, false, false, RollCursor.Hand)]
    [InlineData(RollArea.Notes, EditTool.Select, false, false, RollCursor.Arrow)]
    public void カーソルの形を決める(RollArea area, EditTool tool, bool hit, bool edge, RollCursor expected) =>
        Assert.Equal(expected, PianoRollLayout.CursorFor(area, tool, hit, edge));

    [Theory]
    [InlineData(120, 0.1, 120)] // グリッドが 12px → グリッド
    [InlineData(0, 0.1, 480)] // グリッド 0 は 1 とみなし細かすぎ → 拍（48px）
    [InlineData(120, 0.005, 1920)] // 拍も 2.4px → 小節
    public void 縦線の間隔を決める(long grid, double ppt, long expected) =>
        Assert.Equal(expected, PianoRollLayout.LineStep(grid, 480, 1920, ppt));

    [Theory]
    [InlineData(0.1, 1)]
    [InlineData(0.001, 16)]
    public void 小節番号を書く間隔(double ppt, long expected) =>
        Assert.Equal(expected, PianoRollLayout.LabelEvery(1920, ppt));

    // ループの帯：終わり＞始まり ∧ （ルーラー ∨ 有効）
    [Theory]
    [InlineData(0, 0, true, true, false)]
    [InlineData(100, 50, true, true, false)]
    [InlineData(0, 100, true, false, true)]
    [InlineData(0, 100, false, true, true)]
    [InlineData(0, 100, false, false, false)]
    public void ループの帯を描くか(long start, long end, bool inRuler, bool enabled, bool expected) =>
        Assert.Equal(expected, PianoRollLayout.ShowsLoop(new LoopRange { StartTick = start, EndTick = end, Enabled = enabled }, inRuler));

    [Theory]
    [InlineData(170, 120, 120)]
    [InlineData(181, 120, 240)]
    [InlineData(-200, 120, 0)]
    [InlineData(33.4, 0, 33)]
    public void ルーラーの位置をグリッドに合わせる(double tick, int grid, long expected) =>
        Assert.Equal(expected, PianoRollLayout.SnapTick(tick, grid));

    [Theory]
    [InlineData(3, 8, 3)]
    [InlineData(9, 8, 1)]
    [InlineData(-1, 8, 7)]
    public void 色の番号を回す(int index, int count, int expected) =>
        Assert.Equal(expected, PianoRollLayout.ColorIndex(index, count));
}
