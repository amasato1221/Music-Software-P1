using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>素材ブラウザとの連携（ListPresetNames / LoadPresetByName / IAssetProvider / IAssetLoadTarget）のテスト。</summary>
public class RecorderAssetTests : ViewModelTestBase
{
    private void SavePreset(string name)
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = name;
        vm.SavePresetCommand.Execute(null);
    }

    [Fact]
    public void 一覧_保存したプリセットの名前_読めなければ空()
    {
        SavePreset("ボーカル");
        using RecorderViewModel vm = Create();
        Assert.Equal(new[] { "ボーカル" }, vm.ListPresetNames());

        Env.Files.EnumerateError = new IOException("x");
        Assert.Empty(vm.ListPresetNames());
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN プリセットの一覧", StringComparison.Ordinal));
    }

    [Fact]
    public void 名前で読み込み_成功と失敗()
    {
        SavePreset("ボーカル");
        using RecorderViewModel vm = Create();
        vm.RemoveEffectCommand.Execute(vm.Effects[0]);

        Assert.True(vm.LoadPresetByName("ボーカル"));
        Assert.Equal(3, vm.Effects.Count);
        Assert.False(vm.LoadPresetByName("ない"));
        Assert.Throws<ArgumentNullException>(() => vm.LoadPresetByName(null!));
    }

    [Fact]
    public void モジュール_素材の一覧と読み込み()
    {
        SavePreset("ボーカル");
        var module = (RecorderModule)RecorderMode.Create(Env.Context, Env.Platform);
        try
        {
            Assert.Equal(RecorderMode.DisplayName, module.AssetSourceName);
            Assert.Equal(ModeIds.Recorder, ((IAssetLoadTarget)module).ModeId);
            Assert.Equal(new AssetReference(AssetKind.EffectPreset, "ボーカル", null), Assert.Single(module.ListAssets()));
            Assert.Equal("録音・エフェクトで使う", module.GetLoadLabel(AssetKind.EffectPreset));
            Assert.Null(module.GetLoadLabel(AssetKind.Loop));

            // 条件 Kind == EffectPreset && 読み込み成功（条件網羅）
            Assert.True(module.LoadAsset(new AssetReference(AssetKind.EffectPreset, "ボーカル", null)));
            Assert.False(module.LoadAsset(new AssetReference(AssetKind.EffectPreset, "ない", null)));
            Assert.False(module.LoadAsset(new AssetReference(AssetKind.SynthPreset, "ボーカル", null)));
            Assert.Throws<ArgumentNullException>(() => module.LoadAsset(null!));
        }
        finally
        {
            module.Dispose();
        }
    }
}
