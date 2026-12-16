using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using MusicSoftware.Sequencer.Avalonia;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>
/// 音声トラックへの直接録音（Issue #115）の画面テスト。
/// 入力の設定は右の入力補助パネルの「音声の録音（入力）」に置き、音声トラックの行に録音待ち（⏺）を出す。
/// </summary>
public sealed class SequencerAudioRecordingViewTests
{
    [Fact]
    public void 入力の設定は入力補助パネルにあり_画面とつながる() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1280, 720);
        vm.IsAssistPanelOpen = true;
        w.Render();
        Border panel = view.FindControl<Border>("AssistPanel")!;
        Expander section = view.FindControl<Expander>("AudioRecordingSection")!;
        Assert.True(section.IsEffectivelyVisible);
        Assert.Contains(panel, section.GetLogicalAncestors());

        WrapPanel bar = view.FindControl<WrapPanel>("AudioRecordingBar")!;
        ComboBox devices = bar.Children.OfType<ComboBox>().Single();
        Assert.Same(vm.AudioRecording.Devices, devices.ItemsSource);
        Assert.Same(vm.AudioRecording.SelectedDevice, devices.SelectedItem);
        CheckBox stereo = bar.Children.OfType<CheckBox>().Single();
        stereo.IsChecked = true;
        Assert.True(vm.AudioRecording.Stereo);
        TextBox latency = bar.Children.OfType<TextBox>().Single();
        Assert.Equal("0", latency.Text);
        ProgressBar level = bar.Children.OfType<ProgressBar>().Single();
        Assert.Equal(0, level.Value);
    });

    [Fact]
    public void 音声トラックの行にだけ録音待ちのボタンを出し_押すと録音待ちになる() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var audio = new SequencerTrack { Name = "歌", Kind = TrackKind.Audio };
        vm.Document.History.Execute(new MusicSoftware.Sequencer.Editing.AddTrackCommand(vm.Document.Project, audio, 1));
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1280, 720);
        w.Render();
        ToggleButton[] arms = view.GetLogicalDescendants().OfType<ToggleButton>()
            .Where(b => Equals(b.Content, "⏺")).ToArray();
        Assert.Equal(2, arms.Length);
        Assert.Single(arms, b => b.IsVisible);
        ToggleButton arm = arms.Single(b => b.IsVisible);
        arm.IsChecked = true;
        w.Render();
        Assert.Same(audio, vm.AudioRecording.ArmedTrack);
        Assert.True(arm.IsChecked);
    });
}
