using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Tests;

/// <summary>
/// SynthMode（モードの入口）のテスト。本物のシンセサイザーモードを返すことを確認する。
/// </summary>
public class SynthModeTests
{
    [Fact]
    public void 作成_IDと並び順と名前()
    {
        using var module = (IDisposable)SynthMode.Create(new FakeServices().CreateContext());
        var mode = (IModeModule)module;
        Assert.Equal(ModeIds.Synth, mode.Id);
        Assert.Equal(SynthMode.Order, mode.Order);
        Assert.Equal(SynthMode.DisplayName, mode.DisplayName);
        Assert.Equal(SynthMode.Description, mode.Description);
    }

    [Fact]
    public void 作成_本物のシンセを返し_シーケンサー用の楽器も作れる()
    {
        IModeModule module = SynthMode.Create(new FakeServices().CreateContext());
        using (module)
        {
            Assert.True(module.IsAvailable);
            Assert.IsType<SynthViewModel>(module.ViewModel);
            Assert.IsAssignableFrom<ISynthesizerFactory>(module);
        }
    }

    [Fact]
    public void プリセットの置き場所()
    {
        Assert.EndsWith(Path.Combine("MusicSoftwareP1", "presets", "synth"), SynthMode.PresetDirectory);
    }

    [Fact]
    public void 作成_共通サービスがnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => SynthMode.Create(null!));
    }
}
