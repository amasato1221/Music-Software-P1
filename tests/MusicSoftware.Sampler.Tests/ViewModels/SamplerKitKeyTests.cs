using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sampler.Tests.ViewModels;

/// <summary>
/// SamplerViewModel のキット切り替えキー（PageUp=Prior／PageDown=Next、Issue #122）のテスト。
/// 命令・判定条件・条件・複数条件網羅（MCC 表は「キー割り当て_テスト仕様書.md」3.10）。
/// </summary>
public sealed class SamplerKitKeyTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly SamplerEngine _engine = new();
    private readonly KitRepository _kits;

    public SamplerKitKeyTests()
    {
        _kits = new KitRepository(_dir.Path, _s.Logger);
        _decoder.Buffers["a.wav"] = TestSamples.Constant(4800, 0.5f);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private SamplerViewModel Create() =>
        new(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, new SamplerSettings());

    private static KeyInput Key(string key, bool isDown = true, bool repeat = false, bool ctrl = false, bool shift = false, bool alt = false) =>
        new(key, isDown, repeat, ctrl, shift, alt);

    private void SaveKits(params string[] names)
    {
        foreach (string name in names)
        {
            SamplerViewModel vm = Create();
            vm.LoadFileToSelectedPad("a.wav");
            vm.KitName = name;
            vm.SaveKitCommand.Execute(null);
        }
    }

    [Fact]
    public void キー_nullは例外()
    {
        SamplerViewModel vm = Create();
        Assert.Throws<ArgumentNullException>(() => vm.HandleKey(null!));
    }

    [Fact]
    public void 新しいキットから_Nextは先頭_Priorは末尾を開く()
    {
        SaveKits("a", "b", "c");
        SamplerViewModel vm = Create();
        Assert.Null(vm.CurrentKitName);
        Assert.True(vm.HandleKey(Key("Next")));
        Assert.Equal(vm.KitNames[0], vm.CurrentKitName);
        Assert.Equal(vm.KitNames[0], vm.SelectedKitName);

        SamplerViewModel vm2 = Create();
        Assert.True(vm2.HandleKey(Key("Prior")));
        Assert.Equal(vm2.KitNames[^1], vm2.CurrentKitName);
    }

    [Fact]
    public void 開いているキットから前後へ_端では回る()
    {
        SaveKits("a", "b", "c");
        SamplerViewModel vm = Create();
        Assert.True(vm.OpenKit(vm.KitNames[2]));
        vm.HandleKey(Key("Next"));
        Assert.Equal(vm.KitNames[0], vm.CurrentKitName);
        vm.HandleKey(Key("Prior"));
        Assert.Equal(vm.KitNames[2], vm.CurrentKitName);
        vm.HandleKey(Key("Prior"));
        Assert.Equal(vm.KitNames[1], vm.CurrentKitName);
    }

    [Fact]
    public void キットが1つもなければ知らせる()
    {
        SamplerViewModel vm = Create();
        Assert.True(vm.HandleKey(Key("Next")));
        Assert.False(vm.StepKit(+1));
        Assert.Equal("保存したキットがありません", _s.Status.Messages[^1]);
    }

    [Fact]
    public void 変更を破棄しないときは開かない()
    {
        SaveKits("a", "b");
        SamplerViewModel vm = Create();
        vm.LoadFileToSelectedPad("a.wav");   // 保存していない変更
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(vm.StepKit(+1));
        Assert.Null(vm.CurrentKitName);
        Assert.Null(vm.SelectedKitName);
    }

    [Fact]
    public void 録音中は開かない()
    {
        SaveKits("a");
        SamplerViewModel vm = Create();
        _s.AudioInput.ActualFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsRecording);
        Assert.False(vm.StepKit(+1));
        Assert.Equal("録音中はキットを開けません", _s.Status.Messages[^1]);
    }

    // 条件 IsDown && !IsRepeat：(真,偽) だけ開く。(偽,偽)・(真,真) は処理済みとして返すが開かない
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void 離したときと繰り返しは開かない(bool isDown, bool repeat)
    {
        SaveKits("a");
        SamplerViewModel vm = Create();
        Assert.True(vm.HandleKey(Key("Next", isDown, repeat)));
        Assert.Null(vm.CurrentKitName);
    }

    // 条件 !Ctrl && !Alt && !Shift && (Prior か Next)：どれか1つでも偽ならパッド・鍵盤側へ回す
    [Theory]
    [InlineData("Next", true, false, false)]
    [InlineData("Next", false, true, false)]
    [InlineData("Next", false, false, true)]
    [InlineData("Home", false, false, false)]
    public void 対象外は開かない(string key, bool ctrl, bool shift, bool alt)
    {
        SaveKits("a");
        SamplerViewModel vm = Create();
        Assert.False(vm.HandleKey(Key(key, ctrl: ctrl, shift: shift, alt: alt)));
        Assert.Null(vm.CurrentKitName);
    }
}
