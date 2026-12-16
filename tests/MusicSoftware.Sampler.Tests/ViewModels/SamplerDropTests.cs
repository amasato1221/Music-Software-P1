using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;

namespace MusicSoftware.Sampler.Tests.ViewModels;

/// <summary>サンプラーへのファイルのドラッグ＆ドロップ（DropFiles）のテスト。</summary>
public sealed class SamplerDropTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly SamplerEngine _engine = new();
    private readonly KitRepository _kits;

    public SamplerDropTests()
    {
        _kits = new KitRepository(_dir.Path, _s.Logger);
        _decoder.Buffers["a.wav"] = TestSamples.Constant(4800, 0.5f);
        _decoder.Buffers["b.mp3"] = TestSamples.Constant(4800, 0.2f);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private SamplerViewModel Create() =>
        new(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, null!);

    [Fact]
    public void 音声ファイルだけを選択中のパッドから順に読み込む()
    {
        SamplerViewModel vm = Create();
        vm.SelectedPadIndex = 2;
        Assert.True(vm.DropFiles(["a.wav", "メモ.txt", "b.mp3"]));
        Assert.Equal("2 個の音を読み込みました", _s.Status.Messages[^1]);
        vm.SelectedPadIndex = 3;
        Assert.True(vm.SelectedHasSample);
        vm.SelectedPadIndex = 4;
        Assert.False(vm.SelectedHasSample);
    }

    [Fact]
    public void 音声ファイルがなければ知らせる()
    {
        SamplerViewModel vm = Create();
        Assert.False(vm.DropFiles(["曲.msproj"]));
        Assert.Equal("ここにはドロップできない種類のファイルです：曲.msproj", _s.Status.Messages[^1]);
        Assert.False(vm.History.CanUndo);
        Assert.Throws<ArgumentNullException>(() => vm.DropFiles(null!));
    }
}
