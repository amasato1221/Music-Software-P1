using Avalonia.Controls;
using Avalonia.VisualTree;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>トラック一覧の縮小表示（音量・パンの行を隠す）の画面のテスト（Issue #117）。</summary>
public class TrackListCompactViewTests
{
    [Fact]
    public void 縮小にすると音量とパンの行を隠し_戻すと出す_上限の本数でも並ぶ() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        while (vm.Tracks.Count < SequencerProject.MaxTracks)
        {
            Assert.True(vm.AddTrack());
        }

        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();

        ListBox list = view.FindControl<ListBox>("TrackList")!;
        Assert.Equal(SequencerProject.MaxTracks, list.ItemCount);
        CheckBox compact = view.GetVisualDescendants().OfType<CheckBox>().Single(c => Equals(c.Content, "縮小"));
        Assert.False(compact.IsChecked);

        // 通常表示：表示されている行の音量・パンのスライダーが見える
        List<Slider> sliders = list.GetVisualDescendants().OfType<Slider>().ToList();
        Assert.NotEmpty(sliders);
        Assert.All(sliders, s => Assert.True(s.IsEffectivelyVisible));
        double normalHeight = FirstItemHeight(list);

        // 縮小表示：スライダーの行が隠れて、1行の高さが小さくなる
        compact.IsChecked = true;
        w.Render();
        Assert.True(vm.CompactTrackList);
        Assert.All(list.GetVisualDescendants().OfType<Slider>(), s => Assert.False(s.IsEffectivelyVisible));
        Assert.True(FirstItemHeight(list) < normalHeight);

        // 画面以外（設定の読み込みなど）から戻しても表示が追従する
        vm.CompactTrackList = false;
        w.Render();
        Assert.False(compact.IsChecked);
        Assert.All(list.GetVisualDescendants().OfType<Slider>(), s => Assert.True(s.IsEffectivelyVisible));
    });

    private static double FirstItemHeight(ListBox list) =>
        list.GetVisualDescendants().OfType<ListBoxItem>().First().Bounds.Height;
}
