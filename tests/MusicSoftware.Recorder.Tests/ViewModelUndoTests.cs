using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>録音・エフェクトモードの元に戻す・やり直しのテスト（U-RC-xx）。</summary>
public class ViewModelUndoTests : ViewModelTestBase
{
    private static string[] Names(RecorderViewModel vm) => vm.Effects.Select(e => e.Effect.Name).ToArray();

    [Fact]
    public void U_RC_01_モジュールは履歴を公開する()
    {
        using IModeModule module = RecorderMode.Create(Env.Context, Env.Platform);
        var undoable = Assert.IsAssignableFrom<IUndoableMode>(module);
        Assert.Same(((RecorderViewModel)module.ViewModel).History, undoable.History);
    }

    [Fact]
    public void U_RC_02_初期の並びは履歴に積まない()
    {
        using RecorderViewModel vm = Create();
        Assert.Equal(3, vm.Effects.Count);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void U_RC_03_追加_削除_並べ替えを戻せる()
    {
        using RecorderViewModel vm = Create();
        string[] initial = Names(vm);
        vm.SelectedEffectType = vm.EffectTypes.Single(t => t.TypeId == DistortionEffect.Id);
        vm.AddEffectCommand.Execute(null);
        string added = vm.Effects[^1].Name;
        Assert.Equal($"エフェクトの追加：{added}", vm.History.UndoName);

        vm.MoveEffectUpCommand.Execute(vm.Effects[^1]);
        Assert.Equal("エフェクトの並べ替え", vm.History.UndoName);
        vm.RemoveEffectCommand.Execute(vm.Effects[0]);
        Assert.Equal($"エフェクトの削除：{initial[0]}", vm.History.UndoName);

        vm.History.Undo();
        Assert.Equal(initial[0], vm.Effects[0].Name);
        vm.History.Undo();
        Assert.Equal(added, vm.Effects[^1].Name);
        vm.History.Undo();
        Assert.Equal(initial, Names(vm));

        vm.History.Redo(3);
        Assert.Equal(4 - 1, vm.Effects.Count);
        Assert.DoesNotContain(initial[0], Names(vm));
    }

    [Fact]
    public void U_RC_04_端から外へは動かず_積まない()
    {
        using RecorderViewModel vm = Create();
        vm.MoveEffectUpCommand.Execute(vm.Effects[0]);
        vm.MoveEffectDownCommand.Execute(vm.Effects[^1]);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void U_RC_05_削除したエフェクトを戻すと_つまみの値も保たれる()
    {
        using RecorderViewModel vm = Create();
        vm.History.MergeWindow = TimeSpan.Zero;
        EffectViewModel reverb = vm.Effects[1];
        EffectParameterViewModel p = reverb.Parameters[0];
        double value = p.Min + ((p.Max - p.Min) / 3);
        p.Value = value;
        float stored = p.Parameter.Value;
        vm.RemoveEffectCommand.Execute(reverb);
        vm.History.Undo();
        Assert.Same(reverb.Effect, vm.Effects[1].Effect);
        Assert.Equal(stored, vm.Effects[1].Parameters[0].Parameter.Value);
    }

    [Fact]
    public void U_RC_06_ONOFFとつまみを戻すと表示も合わせ直す()
    {
        using RecorderViewModel vm = Create();
        EffectViewModel effect = vm.Effects[0];
        EffectParameterViewModel p = effect.Parameters[0];
        float original = p.Parameter.Value;
        effect.Enabled = !effect.Enabled;
        Assert.Equal($"{effect.Name}を{(effect.Enabled ? "オン" : "オフ")}", vm.History.UndoName);
        p.Value = p.Min;
        p.Value = p.Max; // 続けて動かしたので1つにまとまる
        Assert.Equal(2, vm.History.UndoNames.Count);
        Assert.Equal($"{effect.Name} {p.Name}の変更", vm.History.UndoName);

        var effectNames = new List<string?>();
        var paramNames = new List<string?>();
        vm.Effects[0].PropertyChanged += (_, e) => effectNames.Add(e.PropertyName);
        vm.Effects[0].Parameters[0].PropertyChanged += (_, e) => paramNames.Add(e.PropertyName);
        vm.History.Undo();
        Assert.Equal(original, vm.Effects[0].Parameters[0].Parameter.Value);
        Assert.Contains(nameof(EffectParameterViewModel.Value), paramNames);
        Assert.Contains(nameof(EffectParameterViewModel.ValueText), paramNames);
        vm.History.Undo();
        Assert.Contains(nameof(EffectViewModel.Enabled), effectNames);
        Assert.Equal(!effect.Enabled, !vm.Effects[0].Enabled);
    }

    [Fact]
    public void U_RC_06b_OFFのエフェクトをオンにした操作の名前()
    {
        using RecorderViewModel vm = Create();
        EffectViewModel delay = vm.Effects.Single(e => !e.Enabled);
        delay.Enabled = true;
        Assert.Equal($"{delay.Name}をオン", vm.History.UndoName);
        vm.History.Undo();
        Assert.False(vm.Effects.Single(e => e.Effect == delay.Effect).Enabled);
    }

    [Fact]
    public void U_RC_07_同じ値なら積まない()
    {
        using RecorderViewModel vm = Create();
        EffectViewModel effect = vm.Effects[0];
        effect.Enabled = effect.Enabled;
        effect.Parameters[0].Value = effect.Parameters[0].Value;
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void U_RC_08_プリセットの読み込みを戻すと前の並びに戻る()
    {
        using RecorderViewModel vm = Create();
        string[] initial = Names(vm);
        vm.RemoveEffectCommand.Execute(vm.Effects[0]);
        vm.PresetName = "A";
        vm.SavePresetCommand.Execute(null);
        vm.History.Clear();
        vm.SelectedPreset = "A";

        vm.MoveEffectDownCommand.Execute(vm.Effects[0]);
        vm.LoadPresetCommand.Execute(null);
        Assert.Equal("プリセットの読み込み：A", vm.History.UndoName);
        vm.History.Undo();
        Assert.Equal(new[] { initial[2], initial[1] }, Names(vm));
    }

    [Fact]
    public void U_RC_09_履歴なしで作った表示は積まない()
    {
        var effect = new DelayEffect();
        var vm = new EffectViewModel(effect);
        vm.Enabled = !vm.Enabled;
        vm.Parameters[0].Value = vm.Parameters[0].Min;
        Assert.Equal(vm.Parameters[0].Min, vm.Parameters[0].Value, 3);
        var p = new EffectParameterViewModel(effect.Parameters[0], new UndoHistory(), null!);
        p.Value = p.Max;
        vm.Refresh();
    }
}
