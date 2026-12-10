using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>チャンネルラック（ピアノロールの下の表示・強さ・スイング・重ねる範囲）の画面のテスト。</summary>
public class ChannelRackViewTests
{
    [Fact]
    public void ピアノロールの下にチャンネルラックを出し_隠すと仕切りごと畳む() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();

        Grid area = view.FindControl<Grid>("RollArea")!;
        StepSequencerView rack = view.FindControl<StepSequencerView>("RackBelow")!;
        GridSplitter splitter = view.FindControl<GridSplitter>("RackSplitter")!;
        Assert.True(area.IsVisible);
        Assert.True(rack.IsVisible);
        Assert.True(splitter.IsVisible);
        Assert.Equal(180, area.RowDefinitions[2].Height.Value);
        Assert.Equal(4, area.RowDefinitions[1].Height.Value);

        vm.ShowRackBelowRoll = false;
        w.Render();
        Assert.False(rack.IsVisible);
        Assert.False(splitter.IsVisible);
        Assert.Equal(0, area.RowDefinitions[2].Height.Value);
        Assert.Equal(0, area.RowDefinitions[1].Height.Value);

        // 高さを変えてから出し直すと、その高さで出す
        vm.RackHeight = 240;
        vm.ShowRackBelowRoll = true;
        w.Render();
        Assert.Equal(240, area.RowDefinitions[2].Height.Value);

        // 仕切りを動かし終えたら、今の高さ（余白を含む）を設定に残す
        view.SaveRackHeight();
        Assert.Equal(240, vm.RackHeight);
        splitter.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragCompletedEvent, Source = splitter });
        Assert.Equal(240, vm.RackHeight);

        // 再生位置の線はピアノロールの下のラックにも出す
        Assert.True(vm.AddDrumRow(DrumLibrary.DefaultKitPreset, DrumMap.Sounds[0]));
        vm.IsPianoRollView = true;
        vm.TogglePlay();
        view.OnTick();
        Assert.True(rack.FindControl<global::Avalonia.Controls.Shapes.Rectangle>("Playhead")!.IsVisible);
        vm.StopTransport();

        // ほかの通知では畳まない
        vm.Tempo = 100;
        Assert.True(rack.IsVisible);
    });

    [Fact]
    public void 他のトラックの表示を選べ_名前をチャンネルラックにする() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();

        ComboBox box = view.FindControl<ComboBox>("GhostTrackBox")!;
        Assert.Equal(GhostTrackMode.ExceptDrums, box.SelectedValue);
        box.SelectedIndex = 2;
        Assert.Equal(GhostTrackMode.None, vm.GhostTrackMode);

        Assert.Contains(view.GetVisualDescendants().OfType<RadioButton>(), r => Equals(r.Content, "チャンネルラック"));
        Assert.Contains(view.GetVisualDescendants().OfType<CheckBox>(), c => Equals(c.Content, "下にチャンネルラック"));
    });

    [Fact]
    public void 行の頭に選択の印と行き先を出し_ホイールで強さを変える() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.IsStepView = true;
        Assert.True(vm.AddDrumRow(DrumLibrary.DefaultKitPreset, DrumMap.Sounds[0]));
        var view = new StepSequencerView { DataContext = vm };
        using var w = new TestWindow(view, 1000, 300);
        w.Render();

        StepRowViewModel drum = vm.Steps.Rows.Single(r => r.IsStepRow);
        Border[] marks = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("selmark")).ToArray();
        Assert.Equal(2, marks.Length);
        Assert.Single(marks, m => m.Classes.Contains("selected"));
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "―");

        // オフのマス目ではホイールを使わない（ラックをスクロールさせる）
        Button cell = view.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("step") && b.DataContext == drum.Cells[0]);
        Assert.False(StepSequencerView.WheelStep(cell, 1));
        Assert.False(StepSequencerView.WheelStep(null, 1));
        Assert.False(StepSequencerView.WheelStep(new Button(), 1));

        cell.Command!.Execute(null);
        w.Render();
        Assert.True(drum.Cells[0].IsOn);
        Border lit = cell.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Lit");
        Assert.True(lit.IsVisible);
        Assert.Equal(drum.Cells[0].Level, lit.Opacity, 6);

        // オンのマス目：上で強く、下で弱く。上限でもホイールは使ったことにする
        Assert.True(StepSequencerView.WheelStep(cell, 1));
        Assert.Equal(100 + StepSequencerView.WheelVelocityStep, drum.Cells[0].Velocity);
        Assert.True(StepSequencerView.WheelStep(cell, -1));
        Assert.Equal(100, drum.Cells[0].Velocity);
        drum.Track.Model.Notes[0].Velocity = 127;
        Assert.True(StepSequencerView.WheelStep(cell, 1));

        // 実際のホイール操作でも変わる
        drum.Track.Model.Notes[0].Velocity = 100;
        vm.Steps.Refresh();
        Point center = cell.TranslatePoint(new Point(cell.Bounds.Width / 2, cell.Bounds.Height / 2), w.Window)!.Value;
        w.Wheel(center.X, center.Y, 0, -1);
        Assert.Equal(100 - StepSequencerView.WheelVelocityStep, drum.Cells[0].Velocity);

        // オフのマス目の上のホイールでは何もしない
        Button off = view.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("step") && b.DataContext == drum.Cells[1]);
        Point offCenter = off.TranslatePoint(new Point(off.Bounds.Width / 2, off.Bounds.Height / 2), w.Window)!.Value;
        w.Wheel(offCenter.X, offCenter.Y, 0, 1);
        Assert.False(drum.Cells[1].IsOn);
    });

    [Fact]
    public void スイングのつまみで変える() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new StepSequencerView { DataContext = vm };
        using var w = new TestWindow(view, 1000, 300);
        w.Render();
        Slider swing = view.FindControl<Slider>("SwingSlider")!;
        swing.Value = 40;
        Assert.Equal(40, vm.Swing);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "40%");
    });
}
