using Avalonia;
using Avalonia.Input;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>コードトラックの帯とノートの縮小表示のテスト。</summary>
public class SmallControlTests
{
    [Theory]
    [InlineData(480L, true)]
    [InlineData(0L, false)]
    public void 開始位置が同じコードを選んだものとみなす(long selectedStart, bool expected) =>
        Assert.Equal(expected, ChordLaneControl.IsSelected(new ChordRegion(480, 480, "C"), new ChordRegion(selectedStart, 960, "Am")));

    [Fact]
    public void 何も選んでいなければ選ばれていない() =>
        Assert.False(ChordLaneControl.IsSelected(new ChordRegion(0, 480, "C"), null));

    // 見える範囲：右端≥0 ∧ 左端≤幅
    [Theory]
    [InlineData(-50, -1, 100, false)]
    [InlineData(-50, 0, 100, true)]
    [InlineData(100, 150, 100, true)]
    [InlineData(101, 150, 100, false)]
    public void 帯が見えるか(double x1, double x2, double width, bool expected) =>
        Assert.Equal(expected, ChordLaneControl.IsInView(x1, x2, width));

    [Fact]
    public void コードの帯を描きクリックで選ぶ() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.ProgressionText = "C | Am";
        Assert.True(vm.Accompaniment.ProgressionToChordTrack());
        var lane = new ChordLaneControl { DataContext = vm };
        Assert.Equal(ChordLaneControl.LaneHeight, lane.Height);
        using var w = new TestWindow(lane, 600, 24);
        w.Render();

        // 2小節目（Am、tick 1920～）を押す：x＝56＋200
        w.Down(256, 10);
        w.Up(256, 10);
        Assert.Equal("Am", vm.Accompaniment.SelectedRegion?.Name);
        w.Render();

        // 鍵盤の幅の中・右ボタンでは選ばない
        w.Down(20, 10);
        w.Up(20, 10);
        w.Down(60, 10, MouseButton.Right);
        w.Up(60, 10, MouseButton.Right);
        Assert.Equal("Am", vm.Accompaniment.SelectedRegion?.Name);

        // 縮めて文字が入らない・スクロールして見えない
        vm.PianoRoll.PixelsPerTick = 0.01;
        w.Render();
        vm.PianoRoll.ScrollTick = 100000;
        w.Render();

        // コードトラックの変更でも描き直す
        Assert.True(vm.Accompaniment.ClearChordTrack());
        w.Render();
    });

    [Fact]
    public void コードの帯はViewModelがなくても狭くても描ける() => Ui.Run(() =>
    {
        var lane = new ChordLaneControl();
        using (var w = new TestWindow(lane, 600, 24))
        {
            w.Render();
            w.Down(200, 10);
        }

        SequencerViewModel vm = TestVm.Create();
        var narrow = new ChordLaneControl { DataContext = vm };
        using (var w = new TestWindow(narrow, 40, 24))
        {
            w.Render();
        }

        // 替えると前の通知を外す
        SequencerViewModel other = TestVm.Create();
        narrow.DataContext = other;
        narrow.DataContext = null;
        vm.PianoRoll.Invalidate();
    });

    [Fact]
    public void ノートの縮小表示の四角() 
    {
        var notes = new[] { new MiniNote(0.5, 0.25, 1), new MiniNote(0, 0.001, 0) };
        IReadOnlyList<Rect> rects = MiniNotesControl.NoteRects(notes, new Size(100, 20));
        Assert.Equal(new Rect(50, 16, 25, 3), rects[0]);
        Assert.Equal(new Rect(0, 1, 2, 3), rects[1]); // 幅は最低 2
    }

    [Theory]
    [InlineData(false, 100, 20)] // ノートなし
    [InlineData(true, 0, 20)] // 幅なし
    [InlineData(true, 100, 4)] // 高さが 4 以下
    public void ノートの縮小表示で描かないとき(bool hasNotes, double w, double h) =>
        Assert.Empty(MiniNotesControl.NoteRects(hasNotes ? new[] { new MiniNote(0, 1, 0) } : Array.Empty<MiniNote>(), new Size(w, h)));

    [Fact]
    public void ノートがnullなら描かない() => Assert.Empty(MiniNotesControl.NoteRects(null, new Size(100, 20)));

    [Fact]
    public void ノートの縮小表示を描ける() => Ui.Run(() =>
    {
        var view = new MiniNotesControl { Notes = new[] { new MiniNote(0.1, 0.2, 0.5) } };
        Assert.Single(view.Notes!);
        using var w = new TestWindow(view, 200, 30);
        w.Render();
    });
}
