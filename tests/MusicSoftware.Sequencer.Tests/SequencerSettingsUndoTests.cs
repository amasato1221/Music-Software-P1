using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>シーケンサーの設定（テンポ・拍子・ループ・キー・トラック設定）の元に戻す・やり直しのテスト（U-SQ-xx）。</summary>
public sealed class SequencerSettingsUndoTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    private UndoHistory History => Vm.Document.History;

    public void Dispose() => _vm?.Dispose();

    [Fact]
    public void U_SQ_01_モジュールは履歴を公開する()
    {
        using var module = new SequencerModule(_env.CreateContext());
        IUndoableMode undoable = module;
        Assert.Same(module.Sequencer.Document.History, undoable.History);
    }

    [Fact]
    public void U_SQ_02_テンポは元に戻せて_続けた変更は1つにまとまる()
    {
        double original = Vm.Tempo;
        Vm.Tempo = 130;
        Vm.Tempo = 140;
        Assert.Equal(new[] { "テンポの変更" }, History.UndoNames);
        var names = new List<string?>();
        Vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        Assert.True(History.Undo());
        Assert.Equal(original, Vm.Tempo);
        Assert.Equal(original, Vm.Clock.Tempo);
        Assert.False(Vm.Document.IsDirty);
        Assert.Contains(nameof(Vm.Tempo), names);

        Assert.True(History.Redo());
        Assert.Equal(140, Vm.Tempo);
        Assert.True(Vm.Document.IsDirty);
    }

    [Fact]
    public void U_SQ_03_同じテンポなら履歴に積まない()
    {
        Vm.Tempo = Vm.Tempo;
        Assert.False(History.CanUndo);
    }

    [Fact]
    public void U_SQ_04_拍子は分子と分母を別々に戻せる()
    {
        History.MergeWindow = TimeSpan.Zero;
        Vm.Numerator = 3;
        Vm.Denominator = 8;
        Vm.Denominator = 5; // 無効な分母は無視
        Assert.Equal(new[] { "拍子の変更", "拍子の変更" }, History.UndoNames);
        History.Undo();
        Assert.Equal(4, Vm.Denominator);
        Assert.Equal(3, Vm.Numerator);
        History.Undo();
        Assert.Equal(4, Vm.Numerator);
    }

    [Fact]
    public void U_SQ_05_ループのオンオフと範囲を戻せる()
    {
        LoopRange loop = Vm.Document.Project.Loop;
        var before = (loop.StartTick, loop.EndTick, loop.Enabled);
        Vm.SetLoopRange(960, 1920);
        Assert.Equal("ループ範囲の設定", History.UndoName);
        Vm.LoopEnabled = false;
        Assert.Equal("ループをオフ", History.UndoName);

        History.Undo();
        Assert.True(Vm.LoopEnabled);
        History.Undo();
        Assert.Equal(before, (loop.StartTick, loop.EndTick, loop.Enabled));
        Assert.Equal(before.Enabled, Vm.LoopEnabled);

        History.Redo();
        Assert.Equal((960L, 1920L, true), (loop.StartTick, loop.EndTick, loop.Enabled));
        Vm.LoopEnabled = false;
        Vm.LoopEnabled = true;
        Assert.Equal("ループをオン", History.UndoName);
    }

    [Fact]
    public void U_SQ_06_キー_スケール_置ける音の制限を戻せる()
    {
        History.MergeWindow = TimeSpan.Zero;
        Vm.KeyRoot = 5;
        Vm.SelectedScale = Scales.All[1];
        Vm.PlacementLimit = PlacementLimit.Scale;
        Vm.SelectedScale = null!; // null は無視
        Assert.Equal(new[] { "置ける音の制限の変更", "スケールの変更", "キーの変更" }, History.UndoNames);

        History.Undo(3);
        Assert.Equal(0, Vm.KeyRoot);
        Assert.Equal(Scales.Major, Vm.SelectedScale);
        Assert.Equal(PlacementLimit.None, Vm.PlacementLimit);
        Assert.False(Vm.Document.IsDirty);

        History.Redo(3);
        Assert.Equal(5, Vm.KeyRoot);
        Assert.Equal(Scales.All[1], Vm.SelectedScale);
        Assert.Equal(PlacementLimit.Scale, Vm.PlacementLimit);
    }

    [Fact]
    public void U_SQ_07_トラック設定を戻すと名前_音色_ドラムが戻り楽器も読み直す()
    {
        TrackViewModel track = Vm.Tracks[0];
        string name = track.Model.Name;
        string? preset = track.Model.InstrumentPreset;
        Vm.ApplyTrackSettings(track, "ベース", "ピアノ", true);
        Assert.Equal("トラック設定の変更", History.UndoName);
        var synth = (FakeSynth)Vm.Player.Snapshot.Tracks[0].Synth;
        Assert.Equal("ピアノ", synth.PresetName);

        History.Undo();
        Assert.Equal(name, Vm.Tracks[0].Name);
        Assert.Equal(preset, Vm.Tracks[0].Model.InstrumentPreset);
        Assert.False(Vm.Tracks[0].IsDrum);

        History.Redo();
        Assert.Equal("ベース", Vm.Tracks[0].Name);
        Assert.True(Vm.Tracks[0].IsDrum);
        Assert.Equal("ピアノ", synth.PresetName);
    }

    [Fact]
    public void U_SQ_08_何も変えないトラック設定は履歴に積まない()
    {
        TrackViewModel track = Vm.Tracks[0];
        Vm.ApplyTrackSettings(track, "  ", track.Model.InstrumentPreset, track.Model.IsDrum);
        Assert.False(History.CanUndo);
    }

    [Fact]
    public void U_SQ_09_ミュートを戻すと再生データと行の表示も戻る()
    {
        var names = new List<string?>();
        Vm.Tracks[0].PropertyChanged += (_, e) => names.Add(e.PropertyName);
        Vm.Tracks[0].Mute = true;
        Assert.False(Vm.Player.Snapshot.Tracks[0].Audible);
        names.Clear();

        History.Undo();
        Assert.False(Vm.Tracks[0].Mute);
        Assert.True(Vm.Player.Snapshot.Tracks[0].Audible);
        Assert.Contains(string.Empty, names);
    }
}
