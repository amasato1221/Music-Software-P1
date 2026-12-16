using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests;

/// <summary>曲のテンポの読み先（SongTempoProxy、Issue #178）。</summary>
public sealed class SongTempoProxyTests
{
    /// <summary>テンポを教えるモード</summary>
    private sealed class TempoMode(bool available, SongTempo? tempo) : IModeModule, ISongTempoSource
    {
        public string Id => "sequencer";
        public string DisplayName => Id;
        public string Description => Id;
        public int Order => 0;
        public bool IsAvailable => available;
        public object ViewModel { get; } = new();
        public SongTempo? CurrentTempo => tempo;
        public void OnActivated() { }
        public void OnDeactivated() { }
        public bool HandleKey(KeyInput key) => false;
        public Task<bool> CanCloseAsync() => Task.FromResult(true);
        public void SaveState() { }
        public void Dispose() { }
    }

    [Theory]
    // 使える, テンポを教えられる → つながる（複数条件網羅）
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    public void 使えてテンポを教えられるモードにだけつなぐ(bool available, bool isSource, bool expected)
    {
        IModeModule module = isSource ? new TempoMode(available, new SongTempo(100, 3, 4)) : new FakeMode("sequencer", 0);
        var proxy = new SongTempoProxy();

        proxy.Connect([module]);

        Assert.Equal(expected, proxy.IsConnected);
        Assert.Equal(expected, ReferenceEquals(module, proxy.Target));
        Assert.Equal(expected ? new SongTempo(100, 3, 4) : null, proxy.CurrentTempo);
    }

    [Fact]
    public void 最初に見つかったものにつなぐ_見つからなければ外れる()
    {
        var first = new TempoMode(true, new SongTempo(90, 4, 4));
        var second = new TempoMode(true, new SongTempo(150, 4, 4));
        var proxy = new SongTempoProxy();
        Assert.Null(proxy.CurrentTempo);   // つながる前は読めない

        proxy.Connect([new FakeMode("player", 0), first, second]);
        Assert.Same(first, proxy.Target);
        Assert.Equal(90, proxy.CurrentTempo!.Bpm);

        proxy.Connect([]);
        Assert.False(proxy.IsConnected);
        Assert.Null(proxy.CurrentTempo);
    }

    [Fact]
    public void つながっていても曲のテンポが読めなければnull()
    {
        var proxy = new SongTempoProxy { Target = new TempoMode(true, null) };
        Assert.True(proxy.IsConnected);
        Assert.Null(proxy.CurrentTempo);
    }

    [Fact]
    public void つなぐ先の一覧がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SongTempoProxy().Connect(null!));
    }
}
