using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>TrackViewModel のテスト。</summary>
public class TrackViewModelTests
{
    [Fact]
    public void 作成_引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new TrackViewModel(null!, 1, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new TrackViewModel(new SequencerTrack(), 1, null!));
    }

    [Fact]
    public void 表示する値()
    {
        var m = new SequencerTrack { Name = "ベース", IsDrum = true };
        var vm = new TrackViewModel(m, 2, _ => { });
        Assert.Same(m, vm.Model);
        Assert.Equal(2, vm.Number);
        Assert.Equal("ベース", vm.Name);
        Assert.Equal("（既定）", vm.InstrumentPreset);
        Assert.True(vm.IsDrum);
        m.InstrumentPreset = "ピアノ";
        Assert.Equal("ピアノ", vm.InstrumentPreset);
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        vm.Number = 3;
        vm.Refresh();
        Assert.Equal(new[] { "Number", string.Empty }, names);
    }

    [Fact]
    public void 変更は通知し_同じ値なら何もしない()
    {
        var m = new SequencerTrack();
        int changed = 0;
        var vm = new TrackViewModel(m, 1, _ => changed++);
        vm.Mute = true;
        vm.Solo = true;
        vm.Volume = 2;
        vm.Pan = 0.25;
        Assert.True(m.Mute);
        Assert.True(m.Solo);
        Assert.True(vm.Mute);
        Assert.True(vm.Solo);
        Assert.Equal(1f, m.Volume);
        Assert.Equal(0.25f, m.Pan);
        Assert.Equal(1.0, vm.Volume);
        Assert.Equal(0.25, vm.Pan);
        Assert.Equal(4, changed);

        vm.Mute = true;
        vm.Solo = true;
        vm.Volume = 1;
        vm.Pan = 0.25;
        Assert.Equal(4, changed);
    }
}
