using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>TrackViewModel のテスト。</summary>
public class TrackViewModelTests
{
    [Fact]
    public void 作成_引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new TrackViewModel(null!, 1, new UndoHistory()));
        Assert.Throws<ArgumentNullException>(() => new TrackViewModel(new SequencerTrack(), 1, null!));
    }

    [Fact]
    public void 表示する値()
    {
        var m = new SequencerTrack { Name = "ベース", IsDrum = true };
        var vm = new TrackViewModel(m, 2, new UndoHistory());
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
        Assert.Equal(new[] { "Number", "ColorIndex", "ColorNumber", string.Empty }, names);
    }

    [Fact]
    public void 変更は履歴に積み_同じ値なら何もしない()
    {
        var m = new SequencerTrack();
        var history = new UndoHistory { MergeWindow = TimeSpan.Zero };
        int changed = 0;
        history.Changed += (_, _) => changed++;
        var vm = new TrackViewModel(m, 1, history);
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
        Assert.Equal(new[] { "パンの変更", "音量の変更", "ソロをオン", "ミュートをオン" }, history.UndoNames);
    }

    [Fact]
    public void 元に戻すとトラックの値が戻る()
    {
        var m = new SequencerTrack();
        var history = new UndoHistory();
        var vm = new TrackViewModel(m, 1, history);
        vm.Mute = true;
        vm.Mute = false;
        vm.Solo = true;
        vm.Solo = false;
        Assert.Equal(new[] { "ソロをオフ", "ソロをオン", "ミュートをオフ", "ミュートをオン" }, history.UndoNames);
        history.Undo(3);
        Assert.True(m.Mute);
        Assert.False(m.Solo);
        history.Undo();
        Assert.False(m.Mute);
        history.Redo();
        Assert.True(m.Mute);
    }

    [Fact]
    public void 続けて動かした音量とパンは1つの操作にまとまる()
    {
        var m = new SequencerTrack { Volume = 0.8f, Pan = 0.5f };
        var history = new UndoHistory();
        var vm = new TrackViewModel(m, 1, history);
        vm.Volume = 0.7;
        vm.Volume = 0.6;
        vm.Volume = 0.5;
        vm.Pan = 0.4;
        vm.Pan = 0.3;
        Assert.Equal(new[] { "パンの変更", "音量の変更" }, history.UndoNames);
        history.Undo(2);
        Assert.Equal(0.8f, m.Volume);
        Assert.Equal(0.5f, m.Pan);
        history.Redo(2);
        Assert.Equal(0.5f, m.Volume);
        Assert.Equal(0.3f, m.Pan);
    }
}
