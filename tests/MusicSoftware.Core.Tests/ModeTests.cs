using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Tests;

public class PlaceholderModeModuleTests
{
    [Fact]
    public void 作成_各項目が設定される()
    {
        var m = new PlaceholderModeModule("synth", "シンセ", "説明", 20);
        Assert.Equal("synth", m.Id);
        Assert.Equal("シンセ", m.DisplayName);
        Assert.Equal("説明", m.Description);
        Assert.Equal(20, m.Order);
        Assert.False(m.IsAvailable);
        var vm = Assert.IsType<PlaceholderViewModel>(m.ViewModel);
        Assert.Equal("シンセ", vm.Title);
        Assert.Equal("説明", vm.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void 作成_IDが空_例外(string? id)
    {
        Assert.Throws<ArgumentException>(() => new PlaceholderModeModule(id!, "a", "b", 1));
    }

    [Fact]
    public async Task 各操作_想定どおりに動く()
    {
        var m = new PlaceholderModeModule("x", "a", "b", 1);
        m.OnActivated();
        Assert.True(m.IsActive);
        m.OnDeactivated();
        Assert.False(m.IsActive);
        Assert.False(m.HandleKey(new KeyInput("A", true, false, false, false, false)));
        Assert.True(await m.CanCloseAsync());
        m.SaveState();
        m.Dispose();
    }

    [Fact]
    public void モードID_定数の値()
    {
        Assert.Equal("player", ModeIds.Player);
        Assert.Equal("synth", ModeIds.Synth);
        Assert.Equal("sequencer", ModeIds.Sequencer);
        Assert.Equal("recorder", ModeIds.Recorder);
        Assert.Equal("app", ModeIds.App);
    }
}
