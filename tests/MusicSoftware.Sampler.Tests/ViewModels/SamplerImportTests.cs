using MusicSoftware.Core.Services;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sampler.Tests.ViewModels;

/// <summary>スマホなどから届いたファイルをパッドへ読み込むテスト。</summary>
public sealed class SamplerImportTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly SamplerEngine _engine = new();
    private readonly KitRepository _kits;

    public SamplerImportTests()
    {
        _kits = new KitRepository(_dir.Path, _s.Logger);
        _decoder.Buffers["/inbox/声.wav"] = TestSamples.Constant(4800, 0.5f);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private SamplerViewModel Create() =>
        new(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, null!);

    [Fact]
    public void 取り込み_選択中のパッドに入る_1回で元に戻せる()
    {
        SamplerViewModel vm = Create();
        vm.SelectedPadIndex = 3;
        vm.LoadFilesIntoPads(new[] { "/inbox/声.wav" });
        Assert.True(vm.SelectedHasSample);
        Assert.Equal("1 個の音を読み込みました", _s.Status.Messages[^1]);
        Assert.True(vm.History.CanUndo);
        vm.History.Undo();
        Assert.False(vm.SelectedHasSample);
    }

    [Fact]
    public void 取り込み_録音中は読み込まない()
    {
        SamplerViewModel vm = Create();
        _s.AudioInput.ActualFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsRecording);

        vm.LoadFilesIntoPads(new[] { "/inbox/声.wav" });

        Assert.Equal("録音中のため、サンプラーに読み込めませんでした", _s.Status.Messages[^1]);
        Assert.False(vm.History.CanUndo);
        vm.RecordCommand.Execute(null);
    }

    [Fact]
    public void 取り込み_null_例外() => Assert.Throws<ArgumentNullException>(() => Create().LoadFilesIntoPads(null!));

    [Fact]
    public void モードの窓口から取り込める()
    {
        using var module = (SamplerModeModule)SamplerMode.Create(_s.CreateContext(), _decoder, _dir.Path);
        ((IAudioImportTarget)module).ImportAudioFiles(new[] { "/inbox/声.wav" });
        Assert.True(module.SamplerViewModel.SelectedHasSample);
    }
}
