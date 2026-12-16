using System.Windows.Input;
using Avalonia.Input;
using MusicSoftware.Core.Controls;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>波形のドラッグで A-B の区間を決める（Issue #173、Mac 版の WaveformView）のテスト。幅 200 の波形で確かめる。</summary>
public class WaveformLoopTests
{
    [Fact]
    public void 区間の命令がなければ今までどおりドラッグでシーク() => Ui.Run(() =>
    {
        var seek = new Recorder<double>();
        var view = new WaveformView { SeekCommand = seek };
        Assert.Null(view.LoopRangeCommand);
        Assert.True(double.IsNaN(view.LoopStart));
        Assert.True(double.IsNaN(view.LoopEnd));
        using var w = new TestWindow(view, 200, 100);
        w.Down(50, 50);
        w.Move(100, 50);
        w.Up(100, 50);
        Assert.Equal(new[] { 0.25, 0.5 }, seek.Values);
    });

    [Fact]
    public void 区間の命令があればドラッグで区間_シークはしない() => Ui.Run(() =>
    {
        var seek = new Recorder<double>();
        var loop = new Recorder<LoopRange>();
        var view = new WaveformView { SeekCommand = seek, LoopRangeCommand = loop };
        using var w = new TestWindow(view, 200, 100);
        w.Down(50, 50);
        w.Move(52, 50);    // まだクリック
        w.Move(100, 50);
        w.Move(150, 50);
        w.Up(150, 50);
        w.Move(180, 50);   // 離した後は何もしない
        Assert.Equal(new[] { new LoopRange(0.25, 0.5), new LoopRange(0.25, 0.75) }, loop.Values);
        Assert.Empty(seek.Values);
    });

    [Fact]
    public void 区間の命令があってもクリックだけならシーク() => Ui.Run(() =>
    {
        var seek = new Recorder<double>();
        var loop = new Recorder<LoopRange>();
        var view = new WaveformView { SeekCommand = seek, LoopRangeCommand = loop };
        using var w = new TestWindow(view, 200, 100);
        w.Down(50, 50);
        w.Up(51, 50);
        Assert.Equal(new[] { 0.25 }, seek.Values);
        Assert.Empty(loop.Values);
    });

    [Fact]
    public void 区間の端をつかむとその端だけ動く_端の上ではカーソルが変わる() => Ui.Run(() =>
    {
        var loop = new Recorder<LoopRange>();
        var view = new WaveformView { LoopRangeCommand = loop, LoopStart = 0.25, LoopEnd = 0.75 };
        using var w = new TestWindow(view, 200, 100);
        w.Move(100, 50);
        Assert.Null(view.Cursor);
        w.Move(151, 50);
        Assert.NotNull(view.Cursor);

        w.Down(151, 50);
        w.Move(180, 50);
        w.Up(180, 50);
        Assert.Equal(new LoopRange(0.25, 0.9), Assert.Single(loop.Values));
        w.Render();   // 区間を描ける
        view.LoopEnd = double.NaN;   // A だけ
        w.Render();
        view.LoopStart = double.NaN;
        w.Render();
    });

    [Fact]
    public void 実行できない区間の命令には渡さない_右ボタンでは何もしない() => Ui.Run(() =>
    {
        var seek = new Recorder<double>();
        var refused = new Recorder<LoopRange>(canExecute: false);
        var view = new WaveformView { SeekCommand = seek, LoopRangeCommand = refused };
        using var w = new TestWindow(view, 200, 100);
        w.Down(50, 50, MouseButton.Right);
        w.Move(120, 50);
        w.Up(120, 50, MouseButton.Right);
        w.Down(50, 50);
        w.Move(120, 50);
        w.Up(120, 50);
        Assert.Empty(refused.Values);
        Assert.Empty(seek.Values);
    });

    private sealed class Recorder<T>(bool canExecute = true) : ICommand
    {
        public List<T> Values { get; } = new();

        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => canExecute;

        public void Execute(object? parameter) => Values.Add((T)parameter!);
    }
}
