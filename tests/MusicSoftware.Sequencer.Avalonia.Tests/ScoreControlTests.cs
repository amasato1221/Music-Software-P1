using Avalonia.Controls;
using Avalonia.Input;
using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;
using MusicSoftware.Sequencer.ViewModels;
using Point = Avalonia.Point;
using Size = Avalonia.Size;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>楽譜の欄（ScoreControl）のテスト。</summary>
public class ScoreControlTests
{
    /// <summary>音を 4 つ置き、楽譜＋TAB にコードダイアグラムを入れた ViewModel を作る。</summary>
    private static SequencerViewModel CreateVm()
    {
        SequencerViewModel vm = TestVm.Create();
        SequencerTrack track = vm.Document.SelectedTrack!;
        for (int i = 0; i < 4; i++)
        {
            track.Notes.Add(new NoteEvent { Note = 60 + (i * 2), StartTick = i * 480, LengthTicks = 480, Velocity = 100 });
        }

        vm.Display = SequencerDisplay.ScoreAndTab;
        vm.Score.DiagramChordText = "C";
        vm.InsertChordDiagramCommand.Execute(null);
        return vm;
    }

    /// <summary>当たり判定で条件に合う位置を探す。</summary>
    private static Point Find(ScoreLayout layout, Func<ScoreHit?, bool> match)
    {
        for (double y = 0; y < layout.TotalHeight; y += 1)
        {
            for (double x = 0; x < 600; x += 1)
            {
                if (match(layout.HitTest(x, y)))
                {
                    return new Point(x, y);
                }
            }
        }

        throw new InvalidOperationException("見つかりません");
    }

    [Fact]
    public void 説明は音名と弦フレットかコード名()
    {
        var note = new NoteEvent { Note = 60 };
        var hitNote = new ScoreHit(ScoreHitArea.Staff, 0, 0, Note: note);
        Assert.Equal("C4（5弦 3フレット）", ScoreControl.Describe(hitNote, new FretPosition(5, 3)));
        Assert.Equal("C4", ScoreControl.Describe(hitNote, null));
        Assert.Equal("Am", ScoreControl.Describe(new ScoreHit(ScoreHitArea.Diagram, 0, 0, Diagram: new ChordDiagramMark(0, "Am", new[] { 0 })), null));
        Assert.Null(ScoreControl.Describe(new ScoreHit(ScoreHitArea.Staff, 0, 0), null));
        Assert.Throws<ArgumentNullException>(() => ScoreControl.Describe(null!, null));
    }

    [Fact]
    public void ViewModelがなくても描け操作しても何もしない() => Ui.Run(() =>
    {
        var score = new ScoreControl { DataContext = "楽譜ではない" };
        using var w = new TestWindow(score);
        w.Render();
        w.Down(100, 100);
        w.Move(120, 100);
        w.Up(120, 100);
        Assert.Null(ToolTip.GetTip(score));
        Assert.Null(score.SystemBoundsAt(0));
    });

    [Fact]
    public void 譜面を出さないトラックでは何も描かず説明も出さない() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        vm.ApplyTrackSettings(vm.Tracks[0], "ドラム", null, true);
        Assert.Null(vm.Score.Layout);
        var score = new ScoreControl { DataContext = vm };
        using var w = new TestWindow(score);
        w.Render();
        score.Measure(new Size(500, 1000));
        Assert.Equal(0, score.DesiredSize.Height);
        Assert.Null(score.SystemBoundsAt(0));
        w.Move(100, 100);
        Assert.Null(ToolTip.GetTip(score));
    });

    [Fact]
    public void 幅に合わせて段を組み高さを決める() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var score = new ScoreControl { DataContext = vm };

        // 幅が決まっていないときは既定の幅
        score.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.Equal(ScoreControl.DefaultWidth, score.DesiredSize.Width);
        Assert.Equal(vm.Score.Layout!.TotalHeight, score.DesiredSize.Height);

        // ScoreViewModel を直接渡しても同じ。付け替えた後は前の ViewModel の知らせを受けない
        var direct = new ScoreControl { DataContext = vm.Score };
        direct.Measure(new Size(500, 1000));
        Assert.Equal(500, direct.DesiredSize.Width);
        direct.DataContext = null;
        direct.Measure(new Size(500, 1000));
        Assert.Equal(0, direct.DesiredSize.Height);
        vm.Score.Rebuild();
    });

    [Fact]
    public void 再生位置と段の範囲() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var score = new ScoreControl { DataContext = vm };
        using var w = new TestWindow(score);
        w.Render();

        Assert.Null(score.Playhead);
        score.Playhead = 480;
        score.Playhead = 480;
        Assert.Equal(480, score.Playhead);
        w.Render();

        (double top, double height) = score.SystemBoundsAt(480)!.Value;
        Assert.Equal(vm.Score.Layout!.Systems[0].Top, top);
        Assert.True(height > 0);
        Assert.Null(score.SystemBoundsAt(999999));
    });

    [Fact]
    public void 押すと選び離すと終え動かすと説明を出す() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var score = new ScoreControl { DataContext = vm, Os = OsKind.Windows };
        using var w = new TestWindow(score);
        w.Render();
        ScoreLayout layout = vm.Score.Layout!;
        Point note = Find(layout, h => h?.Note is not null && h.Area == ScoreHitArea.Staff);
        Point tab = Find(layout, h => h?.Note is not null && h.Area == ScoreHitArea.Tab);
        Point diagram = Find(layout, h => h?.Diagram is not null);

        // 右ボタンは何もしない
        w.Down(note.X, note.Y, MouseButton.Right);
        w.Up(note.X, note.Y, MouseButton.Right);
        Assert.Empty(vm.PianoRoll.Selection);

        // 左で選ぶ
        w.Down(note.X, note.Y);
        w.Up(note.X, note.Y);
        Assert.Single(vm.PianoRoll.Selection);

        // Ctrl を押しながら何もないところを押しても選択は外れない
        w.Down(2, 2, modifiers: RawInputModifiers.Control);
        w.Up(2, 2);
        Assert.Single(vm.PianoRoll.Selection);

        // 説明：五線の音・TAB の音（弦とフレット）・ダイアグラム・何もないところ
        w.Move(note.X, note.Y);
        Assert.Equal(ScoreControl.Describe(layout.HitTest(note.X, note.Y)!, vm.Score.PositionOf(layout.HitTest(note.X, note.Y)!.Note!)), ToolTip.GetTip(score));
        w.Move(tab.X, tab.Y);
        Assert.Contains("フレット", (string?)ToolTip.GetTip(score));
        w.Move(diagram.X, diagram.Y);
        Assert.Equal("C", ToolTip.GetTip(score));
        w.Move(2, 2);
        Assert.Null(ToolTip.GetTip(score));
    });

    [Fact]
    public void MacではCommandで選択に足す() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var score = new ScoreControl { DataContext = vm, Os = OsKind.MacOS };
        using var w = new TestWindow(score);
        w.Render();
        ScoreLayout layout = vm.Score.Layout!;
        Point first = Find(layout, h => h?.Note is { StartTick: 0 } && h.Area == ScoreHitArea.Staff);
        Point second = Find(layout, h => h?.Note is { StartTick: 480 } && h.Area == ScoreHitArea.Staff);
        w.Down(first.X, first.Y);
        w.Up(first.X, first.Y);
        w.Down(second.X, second.Y, modifiers: RawInputModifiers.Meta);
        w.Up(second.X, second.Y);
        Assert.Equal(2, vm.PianoRoll.Selection.Count);
    });
}
