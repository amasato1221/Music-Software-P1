using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>RecorderMode（モードの入口）と RecorderModule のテスト。</summary>
public class RecorderModeTests : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public void 作成_IDと並び順と名前_実装済み()
    {
        using IModeModule module = RecorderMode.Create(_env.Context, _env.Platform);
        Assert.Equal(ModeIds.Recorder, module.Id);
        Assert.Equal(RecorderMode.Order, module.Order);
        Assert.Equal(RecorderMode.DisplayName, module.DisplayName);
        Assert.Equal(RecorderMode.Description, module.Description);
        Assert.True(module.IsAvailable);
        Assert.IsType<RecorderViewModel>(module.ViewModel);
    }

    [Fact]
    public void 作成_既定の構成でも作れる()
    {
        using IModeModule module = RecorderMode.Create(_env.Context);
        Assert.False(((RecorderViewModel)module.ViewModel).IsMp3Available);
    }

    [Fact]
    public void 作成_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => RecorderMode.Create(null!));
        Assert.Throws<ArgumentNullException>(() => RecorderMode.Create(_env.Context, null!));
    }

    [Fact]
    public async Task モジュール_ViewModelへ任せる()
    {
        IModeModule module = RecorderMode.Create(_env.Context, _env.Platform);
        module.OnActivated();
        Assert.True(_env.Input.IsRunning);
        module.OnDeactivated();
        Assert.False(_env.Input.IsRunning);
        Assert.False(module.HandleKey(new KeyInput("Q", true, false, false, false, false)));
        Assert.True(module.HandleKey(new KeyInput("T", true, false, false, false, false)));   // チューナー（キー操作は ViewModelKeyTests）
        Assert.True(await module.CanCloseAsync());
        module.SaveState();
        Assert.True(_env.Settings.Sections.ContainsKey(ModeIds.Recorder));
        module.Dispose();
    }
}
