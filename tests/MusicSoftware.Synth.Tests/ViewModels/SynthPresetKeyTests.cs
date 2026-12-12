using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Tests.ViewModels;

/// <summary>
/// SynthViewModel のプリセット切り替えキー（PageUp=Prior／PageDown=Next、Issue #122）のテスト。
/// 命令・判定条件・条件・複数条件網羅（MCC 表は「キー割り当て_テスト仕様書.md」3.11）。
/// </summary>
public sealed class SynthPresetKeyTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly SynthEngine _engine = new();
    private readonly PresetRepository _presets;

    public SynthPresetKeyTests()
    {
        _presets = new PresetRepository(_dir.Path);
    }

    public void Dispose() => _dir.Dispose();

    private SynthViewModel Create() =>
        new(_engine, _presets, _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null);

    private static KeyInput Key(string key, bool isDown = true, bool repeat = false, bool ctrl = false, bool shift = false, bool alt = false) =>
        new(key, isDown, repeat, ctrl, shift, alt);

    [Fact]
    public void キー_nullは例外()
    {
        SynthViewModel vm = Create();
        Assert.Throws<ArgumentNullException>(() => vm.HandleKey(null!));
    }

    [Fact]
    public void Next_次のプリセット_Prior_前のプリセット()
    {
        SynthViewModel vm = Create();
        vm.SelectPresetByIndex(1);
        Assert.True(vm.HandleKey(Key("Next")));
        Assert.Equal(vm.PresetNames[2], vm.SelectedPreset);
        Assert.Equal(vm.PresetNames[2], _engine.PresetName);
        Assert.True(vm.HandleKey(Key("Prior")));
        Assert.Equal(vm.PresetNames[1], vm.SelectedPreset);
    }

    [Fact]
    public void 端では反対の端へ回る()
    {
        SynthViewModel vm = Create();
        int last = vm.PresetNames.Count - 1;
        vm.SelectPresetByIndex(last);
        vm.HandleKey(Key("Next"));
        Assert.Equal(vm.PresetNames[0], vm.SelectedPreset);
        vm.HandleKey(Key("Prior"));
        Assert.Equal(vm.PresetNames[last], vm.SelectedPreset);
    }

    // 条件 IsDown && !IsRepeat：(真,偽) だけ切り替える。(偽,偽)・(真,真) は処理済みとして返すが切り替えない
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void 離したときと繰り返しは切り替えない(bool isDown, bool repeat)
    {
        SynthViewModel vm = Create();
        string? before = vm.SelectedPreset;
        Assert.True(vm.HandleKey(Key("Next", isDown, repeat)));
        Assert.Equal(before, vm.SelectedPreset);
    }

    // 条件 Ctrl || Alt || Shift：どれか1つでも真ならシェル・鍵盤側へ回す（Next は鍵盤のキーではないので false）
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void 修飾キー付きは切り替えない(bool ctrl, bool shift, bool alt)
    {
        SynthViewModel vm = Create();
        string? before = vm.SelectedPreset;
        Assert.False(vm.HandleKey(Key("Next", ctrl: ctrl, shift: shift, alt: alt)));
        Assert.Equal(before, vm.SelectedPreset);
    }

    [Fact]
    public void 今のプリセットが一覧になければ_次は先頭_前は末尾()
    {
        SynthViewModel vm = Create();
        vm.PresetNames.Remove(vm.SelectedPreset!);
        vm.StepPreset(+1);
        Assert.Equal(vm.PresetNames[0], vm.SelectedPreset);

        SynthViewModel vm2 = Create();
        vm2.PresetNames.Remove(vm2.SelectedPreset!);
        vm2.StepPreset(-1);
        Assert.Equal(vm2.PresetNames[^1], vm2.SelectedPreset);
    }

    [Fact]
    public void 一覧が空なら何もしない()
    {
        SynthViewModel vm = Create();
        string? before = vm.SelectedPreset;
        vm.PresetNames.Clear();
        vm.StepPreset(+1);
        Assert.Equal(before, vm.SelectedPreset);
    }

    [Fact]
    public void 鍵盤のキーは今までどおり()
    {
        SynthViewModel vm = Create();
        Assert.True(vm.HandleKey(Key("A")));
        Assert.True(vm.HandleKey(Key("A", isDown: false)));
        Assert.False(vm.HandleKey(Key("Q")));
    }
}
