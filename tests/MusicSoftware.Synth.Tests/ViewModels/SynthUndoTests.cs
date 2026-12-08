using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Tests.ViewModels;

/// <summary>シンセの元に戻す・やり直しのテスト（U-SY-xx）。</summary>
public sealed class SynthUndoTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly SynthEngine _engine = new();
    private readonly PresetRepository _presets;

    public SynthUndoTests()
    {
        _presets = new PresetRepository(_dir.Path);
    }

    public void Dispose() => _dir.Dispose();

    private SynthViewModel Create() => new(_engine, _presets, _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null);

    [Fact]
    public void U_SY_01_モジュールは履歴を公開する()
    {
        using var module = new SynthModeModule(_s.CreateContext(), new PresetRepository(_dir.Path));
        IUndoableMode undoable = module;
        Assert.Same(module.SynthViewModel.History, undoable.History);
    }

    [Fact]
    public void U_SY_02_つまみの連続した変更は1つにまとまり_戻すと音源にも反映()
    {
        SynthViewModel vm = Create();
        double original = vm.FilterCutoff;
        vm.FilterCutoff = 1000;
        vm.FilterCutoff = 2000;
        vm.FilterCutoffKnob = 0.5; // 同じ値をつまみ側から変えてもまとまる
        Assert.Equal(new[] { "音色の変更" }, vm.History.UndoNames);
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        Assert.True(vm.History.Undo());
        Assert.Equal(original, vm.FilterCutoff);
        Assert.False(vm.IsModified);
        Assert.Equal(original, _engine.CurrentPatch.FilterCutoff);
        Assert.Contains(string.Empty, names);

        Assert.True(vm.History.Redo());
        Assert.True(vm.IsModified);
        Assert.NotEqual(original, vm.FilterCutoff);
    }

    [Fact]
    public void U_SY_03_別のつまみは別の操作_同じ値なら積まない()
    {
        SynthViewModel vm = Create();
        vm.FilterCutoff = 1000;
        vm.FilterResonance = 0.9;
        vm.FilterResonance = vm.FilterResonance;
        Assert.Equal(2, vm.History.UndoNames.Count);
        vm.History.Undo();
        Assert.Equal(1000, vm.FilterCutoff);
    }

    [Fact]
    public void U_SY_04_プリセットの読み込みを戻すと前の音色とプリセット名に戻る()
    {
        SynthViewModel vm = Create();
        vm.FilterCutoff = 1234;
        string other = BuiltInPresets.Names.First(n => n != BuiltInPresets.DefaultName);
        Assert.True(vm.LoadPreset(other));
        Assert.Equal($"プリセットの読み込み：{other}", vm.History.UndoName);
        Assert.Equal(other, _engine.PresetName);

        vm.History.Undo();
        Assert.Equal(BuiltInPresets.DefaultName, vm.SelectedPreset);
        Assert.Equal(1234, vm.FilterCutoff);
        Assert.True(vm.IsModified);
        Assert.Equal(BuiltInPresets.DefaultName, _engine.PresetName);
    }

    [Fact]
    public void U_SY_05_読めないプリセットは積まない()
    {
        SynthViewModel vm = Create();
        Assert.False(vm.LoadPreset("ないもの"));
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void U_SY_06_プリセットを削除したときの読み込みは積まない()
    {
        SynthViewModel vm = Create();
        vm.SavePreset("自作");
        int count = vm.History.UndoNames.Count;
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeletePresetCommand.Execute(null);
        Assert.Equal(BuiltInPresets.DefaultName, vm.SelectedPreset);
        Assert.Equal(count, vm.History.UndoNames.Count);
    }

    [Fact]
    public void U_SY_07_コード演奏の設定を戻せる()
    {
        SynthViewModel vm = Create();
        vm.History.MergeWindow = TimeSpan.Zero;
        bool enabled = vm.ChordEnabled;
        ChordType type = vm.ChordType;
        int inversion = vm.ChordInversion;
        vm.ChordEnabled = !enabled;
        vm.ChordType = ChordTypes.All.First(t => t != type);
        vm.ChordInversion = inversion + 1;
        vm.ChordInversion = 99; // 範囲外は丸められる（2）
        vm.ChordInversion = 99; // 同じ値は積まない
        vm.ChordType = null!; // null は無視
        Assert.Equal(new[] { "転回形の変更", "転回形の変更", "コードの種類の変更", enabled ? "コード演奏をオフ" : "コード演奏をオン" }, vm.History.UndoNames);

        vm.History.Undo(4);
        Assert.Equal(enabled, vm.ChordEnabled);
        Assert.Equal(type, vm.ChordType);
        Assert.Equal(inversion, vm.ChordInversion);

        vm.History.Redo(1);
        vm.ChordEnabled = enabled;
        Assert.Equal(enabled ? "コード演奏をオン" : "コード演奏をオフ", vm.History.UndoName);
    }

    [Fact]
    public void U_SY_08_オクターブは積まない()
    {
        SynthViewModel vm = Create();
        vm.OctaveUpCommand.Execute(null);
        Assert.False(vm.History.CanUndo);
    }
}
