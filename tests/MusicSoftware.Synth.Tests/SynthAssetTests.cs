using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;

namespace MusicSoftware.Synth.Tests;

/// <summary>素材ブラウザとの連携（IAssetProvider / IAssetLoadTarget）のテスト。</summary>
public sealed class SynthAssetTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();

    public void Dispose() => _dir.Dispose();

    private SynthModeModule Create() => new(_s.CreateContext(), new PresetRepository(_dir.Path));

    [Fact]
    public void 素材_プリセットの一覧を知らせる()
    {
        using SynthModeModule m = Create();
        IReadOnlyList<AssetReference> assets = m.ListAssets();

        Assert.Equal("シンセ", m.AssetSourceName);
        Assert.Equal(BuiltInPresets.Names.Count, assets.Count);
        Assert.All(assets, a => Assert.Equal(AssetKind.SynthPreset, a.Kind));
        Assert.All(assets, a => Assert.Equal(a.Name, a.PreviewPreset));
        Assert.All(assets, a => Assert.Null(a.FilePath));
    }

    [Theory]
    [InlineData(AssetKind.SynthPreset, "シンセで使う")]
    [InlineData(AssetKind.Loop, null)]
    [InlineData(AssetKind.SamplerKit, null)]
    public void 読み込み_ボタンの名前(AssetKind kind, string? expected)
    {
        using SynthModeModule m = Create();
        Assert.Equal(expected, m.GetLoadLabel(kind));
        Assert.Equal(ModeIds.Synth, ((IAssetLoadTarget)m).ModeId);
    }

    // 条件 Kind == SynthPreset && LoadPreset 成功（条件網羅）
    [Fact]
    public void 読み込み_シンセ音色だけ読み込める()
    {
        using SynthModeModule m = Create();
        string name = BuiltInPresets.Names[^1];

        Assert.True(m.LoadAsset(new AssetReference(AssetKind.SynthPreset, name, null)));
        Assert.Equal(name, m.SynthViewModel.SelectedPreset);
        Assert.False(m.LoadAsset(new AssetReference(AssetKind.SynthPreset, "ない音色", null)));
        Assert.False(m.LoadAsset(new AssetReference(AssetKind.Loop, name, "/a.wav")));
        Assert.Throws<ArgumentNullException>(() => m.LoadAsset(null!));
    }
}
