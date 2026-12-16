using System.Windows.Input;
using Avalonia;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MusicSoftware.Core.Theme;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>レベルメーター・スペクトラム・波形のテスト。</summary>
public class DrawingControlTests
{
    [Fact]
    public void メーターの区間は横は左から縦は下から伸びる()
    {
        var size = new Size(107, 57);
        var seg = new MeterSegment(0.2, 0.6, MeterZone.Low);
        // 帯は音割れの印（6）とすき間（1）を除いた範囲（横 100、縦 50）
        Assert.Equal(new Rect(20, 0, 40, 57), LevelMeterView.SegmentRect(size, seg, Orientation.Horizontal));
        Assert.Equal(new Rect(0, 27, 107, 20), LevelMeterView.SegmentRect(size, seg, Orientation.Vertical));
    }

    [Theory]
    [InlineData(0.0, Orientation.Horizontal)]
    [InlineData(0.95, Orientation.Horizontal)]
    [InlineData(0.95, Orientation.Vertical)]
    public void メーターを描ける(double level, Orientation orientation) => Ui.Run(() =>
    {
        var meter = new LevelMeterView { Level = level, Orientation = orientation };
        Assert.Equal(level, meter.Level);
        Assert.Equal(orientation, meter.Orientation);
        using var w = new TestWindow(meter);
        w.Render();
    });

    [Theory]
    [InlineData(0.8, true, Orientation.Horizontal)]
    [InlineData(0.8, false, Orientation.Vertical)]
    public void ピークの線と音割れの印を描ける(double peak, bool clipped, Orientation orientation) => Ui.Run(() =>
    {
        var meter = new LevelMeterView { Level = 0.5, PeakLevel = peak, IsClipped = clipped, Orientation = orientation };
        Assert.Equal(peak, meter.PeakLevel);
        Assert.Equal(clipped, meter.IsClipped);
        using var w = new TestWindow(meter);
        w.Render();
    });

    [Fact]
    public void 印が点いていれば押して消え_点いていなければ何もしない() => Ui.Run(() =>
    {
        var meter = new LevelMeterView();
        Assert.False(meter.ClearClip());
        meter.IsClipped = true;
        Assert.True(meter.ClearClip());
        Assert.False(meter.IsClipped);
    });

    [Fact]
    public void 印は双方向にバインドされる() => Ui.Run(() =>
    {
        var source = new ClipSource { Clipped = true };
        var meter = new LevelMeterView { DataContext = source };
        meter.Bind(LevelMeterView.IsClippedProperty, new global::Avalonia.Data.Binding(nameof(ClipSource.Clipped)));
        Assert.True(meter.IsClipped);
        meter.ClearClip();
        Assert.False(source.Clipped);
    });

    [Fact]
    public void メーターを右クリックしても消えず_左クリックすると印が消える() => Ui.Run(() =>
    {
        var meter = new LevelMeterView
        {
            IsClipped = true, Width = 100, Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        using var w = new TestWindow(meter);
        w.Render();
        w.Down(50, 10, MouseButton.Right);   // 右ボタンでは消えない（MP-3 No.3）
        w.Up(50, 10, MouseButton.Right);
        Assert.True(meter.IsClipped);
        w.Down(50, 10);
        w.Up(50, 10);
        Assert.False(meter.IsClipped);
    });

    private sealed class ClipSource
    {
        public bool Clipped { get; set; }
    }

    [Fact]
    public void スペクトラムの棒は範囲に収めすき間を空ける()
    {
        var rects = SpectrumView.BarRects(new[] { -1f, 0.5f, 2f, 1f }, new Size(40, 100));
        Assert.Equal(4, rects.Count);
        Assert.Equal(new Rect(1, 100, 8, 0), rects[0]);
        Assert.Equal(new Rect(11, 50, 8, 50), rects[1]);
        Assert.Equal(new Rect(21, 0, 8, 100), rects[2]);

        // 棒が細すぎるときは幅 1
        Assert.Equal(1, SpectrumView.BarRects(new float[10], new Size(10, 10))[0].Width);
    }

    [Fact]
    public void スペクトラムの棒がないとき()
    {
        Assert.Empty(SpectrumView.BarRects(null, new Size(10, 10)));
        Assert.Empty(SpectrumView.BarRects(Array.Empty<float>(), new Size(10, 10)));
        Assert.Empty(SpectrumView.BarRects(new[] { 1f }, new Size(0, 10)));
    }

    [Fact]
    public void スペクトラムを描ける() => Ui.Run(() =>
    {
        var view = new SpectrumView { Values = new[] { 0.2f, 0.8f }, BarBrush = Brushes.Red, Background = Brushes.Black };
        Assert.Same(Brushes.Red, view.BarBrush);
        Assert.Same(Brushes.Black, view.Background);
        Assert.Equal(2, view.Values!.Length);
        using var w = new TestWindow(view);
        w.Render();
        view.Values = null;
        w.Render();
    });

    [Theory]
    [InlineData(50, 100, 0.5)]
    [InlineData(-5, 100, 0.0)]
    [InlineData(500, 100, 1.0)]
    public void 波形の位置を割合にする(double x, double width, double expected) =>
        Assert.Equal(expected, WaveformView.RatioAt(x, width));

    [Fact]
    public void 波形の幅がないときはシークしない()
    {
        Assert.Null(WaveformView.RatioAt(10, 0));
        Assert.Null(WaveformView.RatioAt(10, -1));
    }

    [Fact]
    public void 波形を描ける() => Ui.Run(() =>
    {
        var view = new WaveformView { Peaks = new[] { 0.1f, 0.9f, 2f, 0f }, Progress = 0.5 };
        Assert.Equal(0.5, view.Progress);
        using var w = new TestWindow(view);
        w.Render();
        view.Peaks = null;
        w.Render();
        view.Peaks = new[] { 1f };
        w.Window.Width = 0; // 幅がないときは波形を描かない
        w.Render();
    });

    [Fact]
    public void 波形を押してなぞるとシークする() => Ui.Run(() =>
    {
        var command = new RecordingCommand(canExecute: true);
        var view = new WaveformView { SeekCommand = command };
        Assert.Same(command, view.SeekCommand);
        using var w = new TestWindow(view, 200, 100);
        w.Move(50, 50); // 押していないときはシークしない
        Assert.Empty(command.Values);
        w.Down(50, 50);
        w.Move(100, 50);
        w.Up(100, 50);
        w.Move(150, 50);
        Assert.Equal(new[] { 0.25, 0.5 }, command.Values);
    });

    [Fact]
    public void 波形は右ボタン_実行できない命令_命令なしではシークしない() => Ui.Run(() =>
    {
        var refused = new RecordingCommand(canExecute: false);
        var view = new WaveformView { SeekCommand = refused };
        using var w = new TestWindow(view, 200, 100);
        w.Down(50, 50, MouseButton.Right);
        w.Up(50, 50, MouseButton.Right);
        w.Down(50, 50);
        w.Up(50, 50);
        Assert.Empty(refused.Values);
        view.SeekCommand = null;
        w.Down(50, 50);
        w.Up(50, 50);
    });

    [Fact]
    public void 波形の幅がなくなったらシークしない() => Ui.Run(() =>
    {
        var command = new RecordingCommand(canExecute: true);
        var view = new WaveformView { SeekCommand = command, HorizontalAlignment = HorizontalAlignment.Left, Width = 200 };
        using var w = new TestWindow(view, 200, 100);
        w.Down(50, 50);
        view.Width = 0;
        TestWindow.Flush();
        w.Move(60, 50);
        w.Up(60, 50);
        Assert.Equal(new[] { 0.25 }, command.Values);
    });

    [Fact]
    public void 波形はつかみを失うとシークをやめる() => Ui.Run(() =>
    {
        var command = new RecordingCommand(canExecute: true);
        var view = new WaveformView { SeekCommand = command };
        using var w = new TestWindow(view, 200, 100);
        w.Down(50, 50);
        w.Window.Content = null;
        TestWindow.Flush();
        w.Window.Content = view;
        TestWindow.Flush();
        w.Move(100, 50);
        Assert.Equal(new[] { 0.25 }, command.Values);
    });

    /// <summary>受け取った値を覚える命令。</summary>
    private sealed class RecordingCommand(bool canExecute) : ICommand
    {
        public List<double> Values { get; } = new();

        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => canExecute;

        public void Execute(object? parameter) => Values.Add((double)parameter!);
    }
}
