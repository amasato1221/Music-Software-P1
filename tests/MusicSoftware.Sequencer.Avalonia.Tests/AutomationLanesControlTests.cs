using Avalonia.Input;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.ViewModels;
using static MusicSoftware.Sequencer.Avalonia.Controls.PianoRollLayout;
using Point = Avalonia.Point;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>
/// オートメーションのレーンの描画とマウス操作のテスト。部品は 600×400 で置く。
/// 0.1 ピクセル/tick なので、x=104 は tick 480。レーン 0 は y=0～56、レーン 1 は y=56～112。
/// </summary>
public class AutomationLanesControlTests
{
    private const double X480 = KeyWidth + 48;

    /// <summary>音量・パンのレーンを出した ViewModel を作る。</summary>
    private static SequencerViewModel CreateVm()
    {
        SequencerViewModel vm = TestVm.Create();
        vm.Automation.IsPanelVisible = true;
        vm.Automation.SelectedAddParameter = AutomationParameters.VolumeInfo;
        Assert.True(vm.Automation.AddLane());
        vm.Automation.SelectedAddParameter = vm.Automation.AddableParameters[0];
        Assert.True(vm.Automation.AddLane());
        return vm;
    }

    private static AutomationLaneItem Lane(SequencerViewModel vm, string id) => vm.Automation.Lanes.Single(l => l.Lane.ParameterId == id);

    [Fact]
    public void 値と高さの変換()
    {
        Assert.Equal(1, AutomationLanesControl.ToValue(4));
        Assert.Equal(0, AutomationLanesControl.ToValue(52));
        Assert.Equal(1, AutomationLanesControl.ToValue(-10)); // 上にはみ出しても 1
        Assert.Equal(0, AutomationLanesControl.ToValue(100)); // 下にはみ出しても 0
        Assert.Equal(0.5, AutomationLanesControl.ToValue(28));
        Assert.Equal(4, AutomationLanesControl.ToY(1));
        Assert.Equal(52, AutomationLanesControl.ToY(0));
        Assert.Equal((60.0, 0.125), AutomationLanesControl.Tolerances(0.1));
    }

    [Fact]
    public void 位置にあるレーン()
    {
        // 鍵盤の幅より左（X が真）／上より外（X が偽・Y が真）／両方偽
        Assert.Null(AutomationLanesControl.LaneIndexAt(new Point(KeyWidth - 1, 10), 2));
        Assert.Null(AutomationLanesControl.LaneIndexAt(new Point(KeyWidth, -1), 2));
        Assert.Equal(0, AutomationLanesControl.LaneIndexAt(new Point(KeyWidth, 0), 2));
        Assert.Equal(1, AutomationLanesControl.LaneIndexAt(new Point(300, 60), 2));

        // レーンより下
        Assert.Null(AutomationLanesControl.LaneIndexAt(new Point(300, 60), 1));
    }

    [Fact]
    public void 点がないときの値はつまみか初期値()
    {
        SequencerViewModel vm = CreateVm();
        var track = vm.Document.SelectedTrack!;
        track.Volume = 0.3f;
        track.Pan = 0.7f;
        AutomationLaneItem volume = Lane(vm, AutomationParameters.Volume);
        AutomationLaneItem pan = Lane(vm, AutomationParameters.Pan);
        var other = new AutomationLaneItem(vm.Automation, new AutomationLane("insert.0.mix"),
            new AutomationParameterInfo("insert.0.mix", "ミックス", 0.25, v => v.ToString()));

        Assert.Equal(0.3f, AutomationLanesControl.KnobValue(track, volume), 6);
        Assert.Equal(0.7f, AutomationLanesControl.KnobValue(track, pan), 6);
        Assert.Equal(0.25, AutomationLanesControl.KnobValue(track, other));

        // トラックがないときは初期値
        Assert.Equal(AutomationParameters.VolumeInfo.DefaultValue, AutomationLanesControl.KnobValue(null, volume));
        Assert.Equal(AutomationParameters.PanInfo.DefaultValue, AutomationLanesControl.KnobValue(null, pan));
    }

    [Fact]
    public void 点の印は混み合うと描かない()
    {
        Assert.True(AutomationLanesControl.ShowsPointMarks(10, 40));
        Assert.False(AutomationLanesControl.ShowsPointMarks(11, 40));
    }

    [Fact]
    public void ViewModelがなくても狭くても描け操作しても何もしない() => Ui.Run(() =>
    {
        var lanes = new AutomationLanesControl();
        using (var w = new TestWindow(lanes))
        {
            w.Render();
            w.Down(X480, 10);
            w.Move(X480 + 10, 10);
            w.Up(X480 + 10, 10);
            Assert.False(lanes.IsDragging);
        }

        // 押したときの処理も ViewModel がなければ何もしない
        Assert.Equal(PressResult.None, lanes.Press(new Point(X480, 10), true, false));

        var narrow = new AutomationLanesControl { DataContext = CreateVm() };
        using var w2 = new TestWindow(narrow, KeyWidth, 200);
        w2.Render();
    });

    [Fact]
    public void 高さは表示するレーンの数で決まる() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var lanes = new AutomationLanesControl { DataContext = vm };
        lanes.Measure(new global::Avalonia.Size(600, 1000));
        Assert.Equal(2 * AutomationLanesControl.LaneHeight, lanes.DesiredSize.Height);

        // レーンを隠す・パネルを閉じると変わる（Invalidated で測り直す）
        Lane(vm, AutomationParameters.Pan).IsVisible = false;
        lanes.Measure(new global::Avalonia.Size(600, 1000));
        Assert.Equal(AutomationLanesControl.LaneHeight, lanes.DesiredSize.Height);
        vm.Automation.IsPanelVisible = false;
        lanes.Measure(new global::Avalonia.Size(600, 1000));
        Assert.Equal(0, lanes.DesiredSize.Height);

        // ViewModel を外すと 0、付け替えると前の ViewModel の知らせは受けない
        lanes.DataContext = null;
        lanes.Measure(new global::Avalonia.Size(600, 1000));
        Assert.Equal(0, lanes.DesiredSize.Height);
        lanes.DataContext = vm;
        lanes.DataContext = CreateVm();
        vm.Automation.Invalidate();
        vm.PianoRoll.ScrollTick = 10;
    });

    [Fact]
    public void 点のありなし再生位置の内外で描ける() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var lanes = new AutomationLanesControl { DataContext = vm };
        using var w = new TestWindow(lanes);

        // 点なし（点線とヒント）
        w.Render();

        // 点あり：見える範囲の前・中・後ろに点。再生位置は見える範囲
        AutomationLane volume = Lane(vm, AutomationParameters.Volume).Lane;
        volume.Points.Add(new AutomationPoint(0, 0.2));
        volume.Points.Add(new AutomationPoint(2400, 0.9));
        volume.Points.Add(new AutomationPoint(48000, 0.4));
        vm.PianoRoll.ScrollTick = 960;
        vm.Seek(1920);
        lanes.InvalidateVisual();
        w.Render();

        // 再生位置が見える範囲の左（px < 0）
        vm.Seek(0);
        lanes.InvalidateVisual();
        w.Render();

        // 再生位置が見える範囲の右（px > w）：拡大して見える範囲を 544 tick にする
        vm.PianoRoll.PixelsPerTick = 1;
        vm.PianoRoll.ScrollTick = 0;
        vm.Seek(1920);
        lanes.InvalidateVisual();
        w.Render();

        // 点が混み合う（印を描かない）
        vm.PianoRoll.PixelsPerTick = 0.1;
        for (int i = 0; i < 400; i++)
        {
            volume.Points.Add(new AutomationPoint(30 + (i * 10), 0.5));
        }

        volume.Points.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        lanes.InvalidateVisual();
        w.Render();
    });

    [Fact]
    public void クリックで点を置きドラッグで線を描き右クリックで消す() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var lanes = new AutomationLanesControl { DataContext = vm };
        using var w = new TestWindow(lanes);
        AutomationLane volume = Lane(vm, AutomationParameters.Volume).Lane;

        // 鍵盤の欄・レーンより下・中ボタンは何もしない
        w.Down(10, 10);
        w.Up(10, 10);
        w.Down(X480, 300);
        w.Up(X480, 300);
        w.Down(X480, 28, MouseButton.Middle);
        w.Up(X480, 28, MouseButton.Middle);
        Assert.Empty(volume.Points);
        Assert.False(lanes.IsDragging);

        // 動かすだけ（ドラッグ中でない）は何もしない
        w.Move(X480, 28);
        Assert.Empty(volume.Points);

        // 左クリックで点を置く（x=104 → tick 480、y=28 → 0.5）
        w.Down(X480, 28);
        Assert.True(lanes.IsDragging);
        w.Up(X480, 28);
        Assert.False(lanes.IsDragging);
        AutomationPoint p = Assert.Single(volume.Points);
        Assert.Equal(480, p.Tick);
        Assert.Equal(0.5, p.Value, 3);

        // 2 本目のレーン（パン）にドラッグで線を描く
        AutomationLane pan = Lane(vm, AutomationParameters.Pan).Lane;
        w.Down(X480, 56 + 10);
        w.Move(X480 + 24, 56 + 40);
        w.Move(X480 + 48, 56 + 50);
        w.Up(X480 + 48, 56 + 50);
        Assert.True(pan.Points.Count >= 2);

        // 右クリックで点を消す
        w.Down(X480, 28, MouseButton.Right);
        w.Up(X480, 28, MouseButton.Right);
        Assert.Empty(volume.Points);

        // 右クリックで点のないところ（消すものなし）
        w.Down(X480 + 200, 28, MouseButton.Right);
        w.Up(X480 + 200, 28, MouseButton.Right);
    });

    [Fact]
    public void ドラッグ中の右クリックと右ボタンを離しても編集は終わらない() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var lanes = new AutomationLanesControl { DataContext = vm };
        using var w = new TestWindow(lanes);
        AutomationLane volume = Lane(vm, AutomationParameters.Volume).Lane;

        w.Down(X480, 28);
        w.Down(X480, 28, MouseButton.Right, RawInputModifiers.LeftMouseButton);
        Assert.True(lanes.IsDragging);
        Assert.Single(volume.Points);
        w.Up(X480, 28, MouseButton.Right, RawInputModifiers.LeftMouseButton);
        Assert.True(lanes.IsDragging);
        w.Up(X480, 28);
        Assert.False(lanes.IsDragging);
        Assert.Single(volume.Points);
    });

    [Fact]
    public void ドラッグ中に右ボタンを押しても点は消さない() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var lanes = new AutomationLanesControl { DataContext = vm };
        using var w = new TestWindow(lanes);
        AutomationLane volume = Lane(vm, AutomationParameters.Volume).Lane;

        // マウスでは 2 つ目のボタンは「押した」として届かないので、押したときの処理を直接呼ぶ
        Assert.Equal(PressResult.StartedDrag, lanes.Press(new Point(X480, 28), true, false));
        Assert.Equal(PressResult.None, lanes.Press(new Point(X480, 28), true, true));
        Assert.Single(volume.Points);
        Assert.Equal(PressResult.None, lanes.Press(new Point(10, 28), true, false));
        vm.Automation.MouseUp();
    });

    [Fact]
    public void 部品が外れると編集を終え_ViewModelが外れていても終える() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm();
        var lanes = new AutomationLanesControl { DataContext = vm };
        using (var w = new TestWindow(lanes))
        {
            w.Down(X480, 28);
            Assert.True(lanes.IsDragging);
            Assert.True(vm.Automation.IsEditing);

            // 画面から外す → つかみが外れて編集を終える
            w.Window.Content = null;
            TestWindow.Flush();
            Assert.False(lanes.IsDragging);
            Assert.False(vm.Automation.IsEditing);
        }

        // ドラッグ中に ViewModel が外れた：動かしても何もせず、離すとドラッグだけ終える
        var lanes2 = new AutomationLanesControl { DataContext = vm };
        using var w2 = new TestWindow(lanes2);
        w2.Down(X480, 28);
        lanes2.DataContext = null;
        w2.Move(X480 + 20, 10);
        w2.Up(X480 + 20, 10);
        Assert.False(lanes2.IsDragging);
        vm.Automation.CancelEdit();
    });
}
