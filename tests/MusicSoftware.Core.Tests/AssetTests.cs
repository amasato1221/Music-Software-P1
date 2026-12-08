using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Tests;

/// <summary>素材の種類（AssetKinds）。</summary>
public class AssetKindsTests
{
    [Theory]
    [InlineData(AssetKind.Loop, true, "ループ")]
    [InlineData(AssetKind.OneShot, true, "ワンショット")]
    [InlineData(AssetKind.LongAudio, true, "長い音声")]
    [InlineData(AssetKind.SynthPreset, false, "シンセ音色")]
    [InlineData(AssetKind.SamplerKit, false, "サンプラーキット")]
    [InlineData(AssetKind.EffectPreset, false, "エフェクト")]
    public void IsAudio_And_DisplayName(AssetKind kind, bool audio, string name)
    {
        Assert.Equal(audio, AssetKinds.IsAudio(kind));
        Assert.Equal(name, AssetKinds.DisplayName(kind));
    }

    [Fact]
    public void DisplayName_Unknown_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetKinds.DisplayName((AssetKind)99));
}

/// <summary>素材ブラウザの読み込み先のまとめ（AssetLoadRouter）。</summary>
public class AssetLoadRouterTests
{
    private sealed class Navigator : IModeNavigator
    {
        public List<string> Switched { get; } = new();

        public string CurrentModeId => "browser";

        public void SwitchTo(string modeId) => Switched.Add(modeId);
    }

    private sealed class Target(string id, string? label, bool result = true) : IAssetLoadTarget
    {
        public int Loads { get; private set; }

        public string ModeId => id;

        public string? GetLoadLabel(AssetKind kind) => label;

        public bool LoadAsset(AssetReference asset)
        {
            Loads++;
            return result;
        }
    }

    private sealed class Provider : IAssetProvider
    {
        public string AssetSourceName => "p";

        public IReadOnlyList<AssetReference> ListAssets() => Array.Empty<AssetReference>();
    }

    private sealed class Both : IAssetLoadTarget, IAssetProvider
    {
        public string ModeId => "both";

        public string AssetSourceName => "both";

        public string? GetLoadLabel(AssetKind kind) => "両方";

        public bool LoadAsset(AssetReference asset) => true;

        public IReadOnlyList<AssetReference> ListAssets() => Array.Empty<AssetReference>();
    }

    private readonly Navigator _navigator = new();

    [Fact]
    public void Register_IgnoresDuplicates()
    {
        var router = new AssetLoadRouter(_navigator);
        var target = new Target("a", "A");
        var provider = new Provider();
        router.Register(target);
        router.Register(target);
        router.RegisterProvider(provider);
        router.RegisterProvider(provider);

        Assert.Equal(1, router.TargetCount);
        Assert.Single(router.Providers);
        Assert.Throws<ArgumentNullException>(() => router.Register(null!));
        Assert.Throws<ArgumentNullException>(() => router.RegisterProvider(null!));
        Assert.Throws<ArgumentNullException>(() => new AssetLoadRouter(null!));
    }

    /// <summary>読み込み先か・知らせ元か（条件網羅：両方／片方ずつ／どちらでもない）。</summary>
    [Fact]
    public void RegisterModule_ChecksBothInterfaces()
    {
        var router = new AssetLoadRouter(_navigator);
        Assert.True(router.RegisterModule(new Both()));
        Assert.True(router.RegisterModule(new Target("t", "T")));
        Assert.True(router.RegisterModule(new Provider()));
        Assert.False(router.RegisterModule(new object()));
        Assert.Equal(2, router.TargetCount);
        Assert.Equal(2, router.Providers.Count);
        Assert.Throws<ArgumentNullException>(() => router.RegisterModule(null!));
    }

    [Fact]
    public void GetActions_SkipsTargetsWithoutLabel()
    {
        var router = new AssetLoadRouter(_navigator);
        router.Register(new Target("a", "A"));
        router.Register(new Target("b", null));
        router.Register(new Target("c", "  "));
        router.Register(new Target("d", "D"));

        Assert.Equal(new[] { "A", "D" }, router.GetActions(AssetKind.Loop).Select(a => a.Label).ToArray());
    }

    [Fact]
    public void Load_SwitchesModeOnlyOnSuccess()
    {
        var router = new AssetLoadRouter(_navigator);
        var ok = new Target("synth", "OK");
        var ng = new Target("sampler", "NG", result: false);
        var asset = new AssetReference(AssetKind.SynthPreset, "ベース", null, "ベース");

        Assert.True(router.Load(new AssetLoadAction(ok, "OK"), asset));
        Assert.False(router.Load(new AssetLoadAction(ng, "NG"), asset));

        Assert.Equal(new[] { "synth" }, _navigator.Switched);
        Assert.Equal(1, ng.Loads);
        Assert.Throws<ArgumentNullException>(() => router.Load(null!, asset));
        Assert.Throws<ArgumentNullException>(() => router.Load(new AssetLoadAction(ok, "OK"), null!));
    }
}
