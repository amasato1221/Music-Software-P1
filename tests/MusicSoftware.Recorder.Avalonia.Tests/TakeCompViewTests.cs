using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using MusicSoftware.Recorder.Avalonia;
using MusicSoftware.Recorder.Avalonia.Controls;
using MusicSoftware.Recorder.Comping;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Avalonia.Tests;

/// <summary>テイク録音の画面（TakeCompView）とテイクのレーン（TakeLanesControl）のテスト。</summary>
public sealed class TakeCompViewTests : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private static T Find<T>(Control root, string name)
        where T : Control =>
        root.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);

    private static ObservableCollection<TakeLaneViewModel> Lanes(int count) =>
        new(Enumerable.Range(1, count).Select(i => new TakeLaneViewModel(i, 4800, new[] { 0.2f, 0.8f, 0.5f, 0.1f })));

    // ───── TakeCompView ─────

    [Fact]
    public void 画面_表示中で画面に置かれている間だけ更新する() => Ui.Run(() =>
    {
        var vm = new RecorderViewModel(_env.Context, _env.Platform);
        var view = new TakeCompView { DataContext = vm.TakeComp };

        // 画面に置く前は動かない
        Assert.False(view.IsTimerRunning);
        using (var window = new TestWindow(view, 1000, 700))
        {
            // 置かれて表示中 → 動く
            Assert.True(view.IsTimerRunning);

            // 隠す → 止まる、また出す → 動く
            view.IsVisible = false;
            Assert.False(view.IsTimerRunning);
            view.IsVisible = true;
            Assert.True(view.IsTimerRunning);

            // 隠したまま外す → 止まったまま、隠したまま置く → 動かない
            view.IsVisible = false;
            window.Window.Content = null;
            Assert.False(view.IsTimerRunning);
            window.Window.Content = view;
            TestWindow.Flush();
            Assert.False(view.IsTimerRunning);
            view.IsVisible = true;
            Assert.True(view.IsTimerRunning);

            // タイマー1回分（ViewModel があってもなくても落ちない）
            view.OnTick();
            view.DataContext = null;
            view.OnTick();
            view.DataContext = vm.TakeComp;

            // テイクフォルダがないときは案内文を出す
            Assert.False(vm.TakeComp.HasFolder);
            Assert.True(Find<TextBlock>(view, "NoFolderText").IsVisible);
            Assert.False(Find<DockPanel>(view, "CompPanel").IsVisible);
            window.Render();
        }

        // ウィンドウから外れたら止まる
        Assert.False(view.IsTimerRunning);
    });

    [Fact]
    public void 画面_一覧のダブルクリック_開けるときだけ開く() => Ui.Run(() =>
    {
        var vm = new RecorderViewModel(_env.Context, _env.Platform);
        var view = new TakeCompView { DataContext = vm.TakeComp };
        using var window = new TestWindow(view, 1000, 700);
        var args = new TappedEventArgs(InputElement.DoubleTappedEvent, null!);

        // フォルダを選んでいない → 開けない（何も起きない）
        Assert.False(vm.TakeComp.OpenFolderCommand.CanExecute(null));
        view.OnFolderDoubleTapped(null, args);
        Assert.False(vm.TakeComp.HasFolder);

        // ViewModel がない → 何もしない
        view.DataContext = null;
        view.OnFolderDoubleTapped(null, args);
        view.DataContext = vm.TakeComp;

        // フォルダを選ぶ → 開く
        string folder = MakeTakeFolder();
        vm.TakeComp.RefreshFoldersCommand.Execute(null);
        vm.TakeComp.SelectedFolder = vm.TakeComp.Folders.Single(f => f.Path == folder);
        Assert.True(vm.TakeComp.OpenFolderCommand.CanExecute(null));
        view.OnFolderDoubleTapped(null, args);
        Assert.True(vm.TakeComp.HasFolder);
        TestWindow.Flush();
        Assert.True(Find<DockPanel>(view, "CompPanel").IsVisible);
        Assert.Equal(vm.TakeComp.Lanes.Count, Find<TakeLanesControl>(view, "LanesControl").Lanes!.Cast<object>().Count());
        window.Render();
    });

    /// <summary>テイク 2 本のテイクフォルダを録音フォルダの下に作る。</summary>
    private string MakeTakeFolder()
    {
        string folder = Path.Combine(TakeFolderStore.RootOf(_env.RecordingFolder), "テイク_1");
        Directory.CreateDirectory(folder);
        var takes = new List<TakeInfo>();
        for (int take = 1; take <= 2; take++)
        {
            string name = TakeFolder.TakeFileName(take);
            TestAudio.WriteWav(Path.Combine(folder, name), TestAudio.Sine(220 * take, 48000, 9600, 1), 48000, 1);
            takes.Add(new TakeInfo { Index = take, FileName = name, Frames = 9600 });
        }

        new TakeFolderStore(_env.Files).Save(folder, new TakeFolder
        {
            SampleRate = 48000, Channels = 1, BitDepth = 16, LoopFrames = 9600, Bpm = 120, BeatsPerBar = 4, Bars = 1, Takes = takes,
        });
        return folder;
    }

    // ───── TakeLanesControl：計算 ─────

    [Fact]
    public void レーン_区間からテイクを求める()
    {
        Assert.Equal(1, TakeLanesControl.TakeAt(Array.Empty<CompSegment>(), 100));
        var segments = new[] { new CompSegment(0, 100, 2), new CompSegment(100, 200, 3) };
        Assert.Equal(2, TakeLanesControl.TakeAt(segments, 50));
        Assert.Equal(3, TakeLanesControl.TakeAt(segments, 150));
        Assert.Equal(3, TakeLanesControl.TakeAt(segments, 500)); // 終わりより後ろは最後のテイク
    }

    [Fact]
    public void レーン_区間の四角()
    {
        var row = new Rect(64, 10, 200, 40);
        Assert.Equal(default, TakeLanesControl.SegmentRect(new CompSegment(0, 10, 1), row, 0));
        Assert.Equal(default, TakeLanesControl.SegmentRect(new CompSegment(0, 10, 1), row, -1));
        Assert.Equal(new Rect(64, 10, 100, 40), TakeLanesControl.SegmentRect(new CompSegment(0, 50, 1), row, 100));
        Assert.Equal(1, TakeLanesControl.SegmentRect(new CompSegment(50, 50, 1), row, 100).Width); // 長さ0でも1px
    }

    [Fact]
    public void レーン_色と高さ()
    {
        Assert.Same(TakeLanesControl.BrushFor(1), TakeLanesControl.BrushFor(0)); // 0 以下は 1 と同じ
        Assert.Same(TakeLanesControl.BrushFor(1), TakeLanesControl.BrushFor(9)); // 8 色で一回り
        Assert.NotSame(TakeLanesControl.BrushFor(1), TakeLanesControl.BrushFor(2));
        Assert.Equal(0.25, TakeLanesControl.FillBrushFor(0).Opacity);
        Assert.Same(TakeLanesControl.FillBrushFor(1), TakeLanesControl.FillBrushFor(9));
        Assert.Equal(TakeLanesControl.CompRowHeight + TakeLanesControl.RowGap, TakeLanesControl.HeightFor(0));
        Assert.Equal(TakeLanesControl.CompRowHeight + 2 * (TakeLanesControl.RowHeight + TakeLanesControl.RowGap) + TakeLanesControl.RowGap, TakeLanesControl.HeightFor(2));
    }

    [Fact]
    public void レーン_位置からテイクと割合() => Ui.Run(() =>
    {
        var control = new TakeLanesControl { Lanes = Lanes(2) };
        using var window = new TestWindow(control, 464, 300);
        double firstRow = TakeLanesControl.CompRowHeight + TakeLanesControl.RowGap;
        Assert.Equal(-1, control.TakeAtY(10));                                         // 完成版の行
        Assert.Equal(1, control.TakeAtY(firstRow + 1));                                // 1本目
        Assert.Equal(2, control.TakeAtY(firstRow + TakeLanesControl.RowHeight + TakeLanesControl.RowGap + 1)); // 2本目
        Assert.Equal(-1, control.TakeAtY(firstRow + 3 * (TakeLanesControl.RowHeight + TakeLanesControl.RowGap))); // 行の外
        Assert.Equal(0, control.RatioAtX(0));       // 左端より左は 0
        Assert.Equal(0.5, control.RatioAtX(TakeLanesControl.HeaderWidth + 200), 6);
        Assert.Equal(1, control.RatioAtX(10000));   // 右端より右は 1
    });

    [Fact]
    public void レーン_大きさは行の数で決まり_幅は画面に合わせる() => Ui.Run(() =>
    {
        ObservableCollection<TakeLaneViewModel> lanes = Lanes(1);
        var control = new TakeLanesControl { Lanes = lanes };
        control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.Equal(new Size(TakeLanesControl.FallbackWidth, TakeLanesControl.HeightFor(1)), control.DesiredSize);
        control.Measure(new Size(300, 500));
        Assert.Equal(new Size(300, TakeLanesControl.HeightFor(1)), control.DesiredSize);

        // 行を足すと測り直す
        lanes.Add(new TakeLaneViewModel(2, 10, Array.Empty<float>()));
        Assert.False(control.IsMeasureValid);
        control.Measure(new Size(300, 500));
        Assert.Equal(TakeLanesControl.HeightFor(2), control.DesiredSize.Height);

        // 並びを差し替えたら、前の並びの変化はもう見ない
        var other = Lanes(3);
        control.Lanes = other;
        control.Measure(new Size(300, 500));
        lanes.Add(new TakeLaneViewModel(3, 10, Array.Empty<float>()));
        Assert.True(control.IsMeasureValid);
        control.Lanes = null;
        control.Measure(new Size(300, 500));
        Assert.Equal(TakeLanesControl.HeightFor(0), control.DesiredSize.Height);
    });

    // ───── TakeLanesControl：ドラッグ ─────

    [Theory]
    [InlineData(true, true, false)]   // 完成版の行・名前の欄 → 始めない
    [InlineData(true, false, false)]  // 完成版の行・波形の上 → 始めない
    [InlineData(false, true, false)]  // テイクの行・名前の欄 → 始めない
    [InlineData(false, false, true)]  // テイクの行・波形の上 → 始める
    public void ドラッグ_始める条件(bool onCompRow, bool onHeader, bool expected) => Ui.Run(() =>
    {
        var control = new TakeLanesControl { Lanes = Lanes(2) };
        using var window = new TestWindow(control, 464, 300);
        double y = onCompRow ? 10 : TakeLanesControl.CompRowHeight + TakeLanesControl.RowGap + 5;
        double x = onHeader ? 10 : 200;
        Assert.Equal(expected, control.BeginDrag(x, y));
        Assert.Equal(expected ? 1 : -1, control.DragTake);
    });

    [Fact]
    public void ドラッグ_区間を送る_送れないときは送らない() => Ui.Run(() =>
    {
        var command = new RecordingCommand();
        var control = new TakeLanesControl { Lanes = Lanes(2), AssignCommand = command };
        using var window = new TestWindow(control, 464, 300);
        double y2 = TakeLanesControl.CompRowHeight + TakeLanesControl.RowGap + TakeLanesControl.RowHeight + TakeLanesControl.RowGap + 5;

        // ドラッグしていないとき：動かしても終えても何もしない
        control.UpdateDrag(100);
        Assert.False(control.EndDrag(100));
        Assert.Empty(command.Executed);

        // 2本目を 0.25～0.75 → 送る
        Assert.True(control.BeginDrag(TakeLanesControl.HeaderWidth + 100, y2));
        control.UpdateDrag(TakeLanesControl.HeaderWidth + 300);
        window.Render(); // ドラッグ中の範囲を描く
        Assert.True(control.EndDrag(TakeLanesControl.HeaderWidth + 300));
        CompRangeRequest request = Assert.Single(command.Executed);
        Assert.Equal(2, request.Take);
        Assert.Equal(0.25, request.StartRatio, 6);
        Assert.Equal(0.75, request.EndRatio, 6);
        Assert.Equal(-1, control.DragTake);

        // 命令が受け付けない → 送らない
        command.Allow = false;
        Assert.True(control.BeginDrag(TakeLanesControl.HeaderWidth + 10, y2));
        Assert.True(control.EndDrag(TakeLanesControl.HeaderWidth + 20));
        Assert.Single(command.Executed);

        // 命令がない → 落ちない
        control.AssignCommand = null;
        Assert.True(control.BeginDrag(TakeLanesControl.HeaderWidth + 10, y2));
        Assert.True(control.EndDrag(TakeLanesControl.HeaderWidth + 20));

        // やめる：ドラッグ中ならやめる、していなければ何もしない
        Assert.True(control.BeginDrag(TakeLanesControl.HeaderWidth + 10, y2));
        control.CancelDrag();
        Assert.Equal(-1, control.DragTake);
        control.CancelDrag();
        Assert.Equal(-1, control.DragTake);
    });

    [Fact]
    public void ドラッグ_マウスで操作する() => Ui.Run(() =>
    {
        var command = new RecordingCommand();
        var control = new TakeLanesControl { Lanes = Lanes(1), AssignCommand = command };
        using var window = new TestWindow(control, 464, 300);
        double y = TakeLanesControl.CompRowHeight + TakeLanesControl.RowGap + 5;

        // 右ボタンでは始めない
        window.Down(200, y, MouseButton.Right);
        Assert.Equal(-1, control.DragTake);
        window.Up(200, y, MouseButton.Right);

        // 完成版の行を押しても始めない
        window.Down(200, 10);
        Assert.Equal(-1, control.DragTake);
        window.Up(200, 10);
        Assert.Empty(command.Executed);

        // テイクの行をドラッグ → 区間を送る
        window.Down(TakeLanesControl.HeaderWidth + 100, y);
        Assert.Equal(1, control.DragTake);
        window.Move(TakeLanesControl.HeaderWidth + 200, y);
        window.Up(TakeLanesControl.HeaderWidth + 200, y);
        CompRangeRequest request = Assert.Single(command.Executed);
        Assert.Equal(1, request.Take);
        Assert.Equal(0.5, request.EndRatio, 6);
    });

    // ───── TakeLanesControl：描画 ─────

    [Fact]
    public void 描画_いろいろな状態で描ける() => Ui.Run(() =>
    {
        ObservableCollection<TakeLaneViewModel> lanes = Lanes(2);
        lanes[0].IsUsed = true;
        var control = new TakeLanesControl
        {
            Lanes = lanes,
            // 幅の広い区間（T の文字を描く）と狭い区間（描かない）
            Segments = new[] { new CompSegment(0, 4000, 1), new CompSegment(4000, 4800, 2) },
            CompPeaks = new[] { 0.5f, 0.9f, 0.1f, 0.3f },
            LengthFrames = 4800,
            BeatFrames = 600,
            BeatsPerBar = 4,
            PreviewTake = 1,
            PlayheadRatio = 0.5,
        };
        using var window = new TestWindow(control, 464, 300);
        window.Render();

        // 試聴していない・区間なし・波形なし・長さ0・グリッドなし
        control.PreviewTake = -1;
        control.Segments = null;
        control.CompPeaks = null;
        control.LengthFrames = 0;
        control.BeatFrames = 0;
        control.BeatsPerBar = 0;
        window.Render();

        // 1拍の長さはあるが全体の長さがない
        control.BeatFrames = 600;
        window.Render();

        // 試聴の位置が範囲の外（端に寄せる）、幅がとても狭い
        control.PreviewTake = 0;
        control.PlayheadRatio = 2;
        control.LengthFrames = 4800;
        window.Window.Width = 30;
        window.Render();
    });

    /// <summary>受け取った区間を記録する命令。</summary>
    private sealed class RecordingCommand : ICommand
    {
        public bool Allow { get; set; } = true;

        public List<CompRangeRequest> Executed { get; } = new();

        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => Allow;

        public void Execute(object? parameter) => Executed.Add((CompRangeRequest)parameter!);
    }
}
