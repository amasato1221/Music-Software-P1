using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>PlayerMode（入口）と PlayerModeModule のテスト。</summary>
public class PlayerModeTests
{
    private readonly PlayerFixture _f = new();

    [Fact]
    public void 作成_IDと並び順と名前()
    {
        IModeModule module = PlayerMode.Create(_f.Context, _f.Deps);
        Assert.Equal(ModeIds.Player, module.Id);
        Assert.Equal(PlayerMode.Order, module.Order);
        Assert.Equal(PlayerMode.DisplayName, module.DisplayName);
        Assert.Equal(PlayerMode.Description, module.Description);
    }

    [Fact]
    public void 作成_使える状態でViewModelとIPlaylistSinkを持つ()
    {
        IModeModule module = PlayerMode.Create(_f.Context, _f.Deps);
        Assert.True(module.IsAvailable);
        Assert.IsType<PlayerViewModel>(module.ViewModel);
        Assert.IsAssignableFrom<IPlaylistSink>(module);
    }

    [Fact]
    public void 作成_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => PlayerMode.Create(null!, _f.Deps));
        Assert.Throws<ArgumentNullException>(() => PlayerMode.Create(_f.Context, null!));
    }

    [Fact]
    public async Task モジュールの各操作()
    {
        var module = (PlayerModeModule)PlayerMode.Create(_f.Context, _f.Deps);
        var vm = (PlayerViewModel)module.ViewModel;

        module.OnActivated();
        Assert.True(module.IsActive);
        module.OnDeactivated();
        Assert.False(module.IsActive);

        module.Enqueue([TestPaths.Song(0)], playNow: true);
        Assert.Single(vm.Tracks);
        Assert.Equal(PlaybackState.Playing, vm.State);

        Assert.True(module.HandleKey(new KeyInput("Space", true, false, false, false, false)));
        Assert.Equal(PlaybackState.Paused, vm.State);

        Assert.True(await module.CanCloseAsync());

        module.SaveState();
        Assert.True(_f.Settings.Sections.ContainsKey(ModeIds.Player));

        module.Dispose();
        Assert.True(_f.Engine.Disposed);
    }

    [Fact]
    public void 音を出すモード_再生中を知らせ_止めると一時停止になり位置を残す()
    {
        using var module = (PlayerModeModule)PlayerMode.Create(_f.Context, _f.Deps);
        var vm = (PlayerViewModel)module.ViewModel;
        ISoundSourceMode source = module;
        int changed = 0;
        source.SoundingChanged += (_, _) => changed++;

        Assert.False(source.IsSounding);
        source.StopSound();   // 鳴っていなければ何もしない
        Assert.Equal(PlaybackState.Stopped, vm.State);

        module.Enqueue([TestPaths.Song(0)], playNow: true);
        Assert.True(source.IsSounding);
        Assert.Equal(1, changed);

        module.OnDeactivated();   // 曲を流すモードなので、表示から外れても続ける（詳細設計書 2.20）
        Assert.True(source.IsSounding);

        source.StopSound();
        Assert.Equal(PlaybackState.Paused, vm.State);
        Assert.False(source.IsSounding);
        Assert.Equal(2, changed);

        vm.Volume = 0.5;   // 再生中か以外の変化では知らせない
        Assert.Equal(2, changed);
    }
}
