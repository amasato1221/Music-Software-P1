using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests;

/// <summary>サンプラーのパッドへの送り先（SamplerImportProxy）。</summary>
public sealed class SamplerImportProxyTests
{
    /// <summary>音声ファイルを受け取るモード</summary>
    private sealed class ImportMode(string id, bool available) : IModeModule, IAudioImportTarget
    {
        public List<IReadOnlyList<string>> Imported { get; } = new();
        public string Id => id;
        public string DisplayName => id;
        public string Description => id;
        public int Order => 0;
        public bool IsAvailable => available;
        public object ViewModel { get; } = new();
        public void OnActivated() { }
        public void OnDeactivated() { }
        public bool HandleKey(KeyInput key) => false;
        public Task<bool> CanCloseAsync() => Task.FromResult(true);
        public void SaveState() { }
        public void Dispose() { }
        public void ImportAudioFiles(IReadOnlyList<string> filePaths) => Imported.Add(filePaths);
    }

    [Theory]
    // ID がサンプラー, 使える, 音声を受け取れる → つながる
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    public void サンプラーで使えて受け取れるモードにだけつなぐ(bool isSampler, bool available, bool canImport, bool expected)
    {
        string id = isSampler ? SamplerImportProxy.SamplerModeId : "recorder";
        IModeModule module = canImport ? new ImportMode(id, available) : new FakeMode(id, 0);
        var proxy = new SamplerImportProxy();

        proxy.Connect([module]);

        Assert.Equal(expected, proxy.IsConnected);
        Assert.Equal(expected, ReferenceEquals(module, proxy.Target));
    }

    [Fact]
    public void つながっていれば送れる_空や未接続は送らない()
    {
        var sampler = new ImportMode(SamplerImportProxy.SamplerModeId, true);
        var proxy = new SamplerImportProxy();
        Assert.False(proxy.Import(["a.wav"]));

        proxy.Connect([new ImportMode("recorder", true), sampler]);
        Assert.False(proxy.Import([]));
        Assert.True(proxy.Import(["a.wav", "b.wav"]));
        Assert.Equal(["a.wav", "b.wav"], Assert.Single(sampler.Imported));

        // つなぎ直して見つからなければ外れる
        proxy.Connect([]);
        Assert.False(proxy.IsConnected);
    }

    [Fact]
    public void 引数を確かめる()
    {
        var proxy = new SamplerImportProxy();
        Assert.Throws<ArgumentNullException>(() => proxy.Connect(null!));
        Assert.Throws<ArgumentNullException>(() => proxy.Import(null!));
    }
}
