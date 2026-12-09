using Avalonia;
using Avalonia.Input;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>鍵盤のテスト。1オクターブ（C4～C5、白鍵8つ）を幅 160・高さ 100 で出す（白鍵の幅 20）。</summary>
public class PianoKeyboardViewTests
{
    private static (PianoKeyboardView View, TestWindow Window, List<string> Log) Create()
    {
        var view = new PianoKeyboardView { LowestNote = 60, OctaveCount = 1 };
        var log = new List<string>();
        view.NotePressed += (_, e) => log.Add($"on {e.Note} {e.Velocity:0.00}");
        view.NoteReleased += (_, e) => log.Add($"off {e.Note}");
        return (view, new TestWindow(view, 160, 100), log);
    }

    [Theory]
    [InlineData(0, 100, 0.3f)]
    [InlineData(100, 100, 1.0f)]
    [InlineData(-100, 100, 0.1f)]
    [InlineData(500, 100, 1.0f)]
    [InlineData(0, 0, 0.3f)] // 高さ 0 でも 0 で割らない
    public void 押した高さから強さを求める(double y, double height, float expected) =>
        Assert.Equal(expected, PianoKeyboardView.VelocityAt(y, height), 3);

    [Fact]
    public void 黒鍵を先に調べ鍵盤の外はマイナス1() => Ui.Run(() =>
    {
        (PianoKeyboardView view, TestWindow w, _) = Create();
        using (w)
        {
            Assert.Equal(61, view.HitTestNote(new Point(20, 10))); // C# は C と D の境目の上の方
            Assert.Equal(60, view.HitTestNote(new Point(5, 90))); // 下の方は白鍵
            Assert.Equal(72, view.HitTestNote(new Point(150, 50)));
            Assert.Equal(-1, view.HitTestNote(new Point(-5, 50)));
        }
    });

    [Fact]
    public void 押すとなぞると離すで知らせる() => Ui.Run(() =>
    {
        (PianoKeyboardView view, TestWindow w, List<string> log) = Create();
        using (w)
        {
            w.Move(5, 90); // 押していないときは何もしない
            w.Down(5, 90);
            Assert.Equal(60, view.MouseNote);
            w.Move(6, 90); // 同じ鍵盤の中では何もしない
            w.Move(25, 90); // 隣の鍵盤へ
            w.Up(25, 90);
            Assert.Equal(-1, view.MouseNote);
            Assert.Equal(new[] { "on 60 0.93", "off 60", "on 62 0.93", "off 62" }, log);
        }
    });

    [Fact]
    public void 右ボタンでは鳴らさず鍵盤の外へなぞると止める() => Ui.Run(() =>
    {
        (PianoKeyboardView view, TestWindow w, List<string> log) = Create();
        using (w)
        {
            w.Down(5, 90, MouseButton.Right);
            w.Up(5, 90, MouseButton.Right);
            Assert.Empty(log);
            w.Down(5, 90);
            w.Move(-20, 90); // つかんだまま鍵盤の外へ
            Assert.Equal(-1, view.MouseNote);
            w.Up(-20, 90);
            Assert.Equal(new[] { "on 60 0.93", "off 60" }, log);
        }
    });

    [Fact]
    public void つかみを失うと離したことにする() => Ui.Run(() =>
    {
        (PianoKeyboardView view, TestWindow w, List<string> log) = Create();
        using (w)
        {
            w.Down(5, 90);
            w.Window.Content = null;
            TestWindow.Flush();
            Assert.Equal("off 60", log[^1]);
            Assert.Equal(-1, view.MouseNote);
        }
    });

    [Fact]
    public void 押された鍵盤とマウスの鍵盤を描ける() => Ui.Run(() =>
    {
        (PianoKeyboardView view, TestWindow w, List<string> log) = Create();
        using (w)
        {
            view.PressedNotes = new[] { 61, 64 };
            Assert.Equal(2, view.PressedNotes.Count);
            w.Render();
            w.Down(5, 90);
            w.Render();
            view.PressedNotes = null;
            w.Render();
            w.Up(5, 90);
            Assert.Equal(60, view.LowestNote);
            Assert.Equal(1, view.OctaveCount);
            view.NotePressed -= (_, _) => { };
            view.NoteReleased -= (_, _) => { };
        }
    });
}
