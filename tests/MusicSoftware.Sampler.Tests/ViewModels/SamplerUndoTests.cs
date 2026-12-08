using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;

namespace MusicSoftware.Sampler.Tests.ViewModels;

/// <summary>サンプラーの元に戻す・やり直しのテスト（U-SP-xx）。</summary>
public sealed class SamplerUndoTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly SamplerEngine _engine = new();
    private readonly KitRepository _kits;

    public SamplerUndoTests()
    {
        _kits = new KitRepository(_dir.Path, _s.Logger);
        _decoder.Buffers["a.wav"] = TestSamples.Constant(4800, 0.5f);
        _decoder.Buffers["b.wav"] = TestSamples.Constant(9600, 0.5f);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private SamplerViewModel Create() =>
        new(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, new SamplerSettings());

    private static void Load(SamplerViewModel vm, FakeServices s, params string[] files)
    {
        s.Dialogs.OpenResult.Clear();
        s.Dialogs.OpenResult.AddRange(files);
        vm.LoadFileCommand.Execute(null);
        s.Dialogs.OpenResult.Clear();
    }

    [Fact]
    public void U_SP_01_モジュールは履歴を公開する()
    {
        using var module = (SamplerModeModule)SamplerMode.Create(_s.CreateContext(), new FakeDecoder(), _dir.Path);
        IUndoableMode undoable = module;
        Assert.Same(module.SamplerViewModel.History, undoable.History);
    }

    [Fact]
    public void U_SP_02_複数ファイルの読み込みは1回で戻せる()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav", "b.wav");
        Assert.True(vm.Pads[0].HasSample);
        Assert.True(vm.Pads[1].HasSample);
        Assert.Equal(new[] { "音の読み込み" }, vm.History.UndoNames);

        vm.History.Undo();
        Assert.False(vm.Pads[0].HasSample);
        Assert.False(vm.Pads[1].HasSample);
        vm.History.Redo();
        Assert.True(vm.Pads[1].HasSample);
    }

    [Fact]
    public void U_SP_03_読み込むファイルがなければ積まない()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void U_SP_04_クリアを戻すと音と波形が戻る()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.ClearPadCommand.Execute(null);
        Assert.Equal("パッド 1：クリア", vm.History.UndoName);
        Assert.False(vm.SelectedHasSample);
        vm.History.Undo();
        Assert.True(vm.SelectedHasSample);
        Assert.NotEmpty(vm.Peaks);
    }

    [Fact]
    public void U_SP_05_スライダーの連続した変更はまとまり_別の値は別の操作()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.History.Clear();
        double volume = vm.Volume;
        vm.Volume = 0.5;
        vm.Volume = 0.4;
        vm.RegionStart = 0.1;
        vm.RegionStart = 0.2;
        Assert.Equal(new[] { "パッド 1：鳴らし始める位置の変更", "パッド 1：音量の変更" }, vm.History.UndoNames);
        vm.History.Undo();
        Assert.Equal(0, vm.RegionStart, 4);
        vm.History.Undo();
        Assert.Equal(volume, vm.Volume, 4);
    }

    [Fact]
    public void U_SP_06_各設定の名前_オンオフはまとめない()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.History.Clear();
        vm.RegionEnd = 0.9;
        vm.LoopStart = 0.2;
        vm.LoopEnd = 0.8;
        vm.LoopEnabled = true;
        vm.LoopEnabled = false;
        vm.RootNote = 50;
        vm.IsGate = !vm.IsGate;
        vm.IsGate = !vm.IsGate;
        vm.AttackMs = 30;
        vm.ReleaseMs = 300;
        vm.ResetRegionCommand.Execute(null);
        vm.Volume = vm.Volume; // 同じ値は積まない
        Assert.Equal(
            new[]
            {
                "切り出し範囲を全体に戻す", "余韻の変更", "立ち上がりの変更", "鳴らし方の変更", "鳴らし方の変更", "元の音の高さの変更",
                "ループをオフ", "ループをオン", "ループ終了位置の変更", "ループ開始位置の変更", "鳴らし終わる位置の変更",
            },
            vm.History.UndoNames.Select(n => n["パッド 1：".Length..]));
    }

    [Fact]
    public void U_SP_07_別のパッドの操作を戻すとそのパッドを選ぶ()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.SelectedPadIndex = 5;
        vm.History.Undo();
        Assert.Equal(0, vm.SelectedPadIndex);
        Assert.False(vm.Pads[0].HasSample);
    }

    [Fact]
    public void U_SP_08_キットを開く_新しいキットにすると履歴は消える()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.KitName = "k";
        vm.SaveKitCommand.Execute(null);
        Assert.True(vm.History.CanUndo);
        vm.NewKitCommand.Execute(null);
        Assert.False(vm.History.CanUndo);

        Load(vm, _s, "a.wav");
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.SelectedKitName = "k";
        vm.LoadKitCommand.Execute(null);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public void U_SP_09_戻すと変更ありになる()
    {
        SamplerViewModel vm = Create();
        Load(vm, _s, "a.wav");
        vm.KitName = "k";
        vm.SaveKitCommand.Execute(null);
        Assert.False(vm.IsDirty);
        vm.History.Undo();
        Assert.True(vm.IsDirty);
    }
}
