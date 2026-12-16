using Avalonia.Controls;
using Avalonia.LogicalTree;
using MusicSoftware.Sequencer.Avalonia;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>定番のコード進行の選択欄（入力補助パネルの「コード・キー」）の画面テスト。</summary>
public sealed class SequencerProgressionPresetViewTests
{
    [Fact]
    public void 定番の進行を一覧から選ぶと_コード進行の欄に今のキーで入る() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.IsAssistPanelOpen = true;
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1280, 720);
        w.Render();

        ComboBox box = view.FindControl<ComboBox>("ProgressionPresetBox")!;
        Assert.True(box.IsEffectivelyVisible);
        Assert.Contains(view.FindControl<Control>("ChordBar")!, box.GetLogicalAncestors());
        Assert.Equal(ProgressionPresets.All.Count, box.ItemCount);

        box.SelectedIndex = 1;
        w.Render();
        Assert.Same(ProgressionPresets.All[1], vm.SelectedProgressionPreset);
        Assert.Equal("Am | F | G | C", vm.ProgressionText);
    });
}
