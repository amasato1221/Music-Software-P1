using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>プレイリストの「送る」メニュー（ほかのモードへ渡す、Issue #114）。</summary>
public class PlayerSendMenuTests
{
    private sealed class Navigator : IModeNavigator
    {
        public string CurrentModeId { get; private set; } = ModeIds.Player;

        public void SwitchTo(string modeId) => CurrentModeId = modeId;
    }

    private sealed class Target(string id, string label) : IAssetLoadTarget
    {
        public List<string?> Loaded { get; } = new();

        public string ModeId => id;

        public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? label : null;

        public bool LoadAsset(AssetReference asset)
        {
            Loaded.Add(asset.FilePath);
            return true;
        }
    }

    private readonly PlayerFixture _f = new();
    private readonly Navigator _navigator = new();
    private readonly Target _sequencer = new(ModeIds.Sequencer, "シーケンサーの音声トラックへ");

    public PlayerSendMenuTests()
    {
        var router = new AssetLoadRouter(_navigator);
        router.Register(new Target(ModeIds.Player, "プレイヤーで再生"));
        router.Register(_sequencer);
        _f.AudioSend.Router = router;
    }

    [Fact]
    public void 自分以外の送り先が並び_選んだ曲を送って切り替える()
    {
        PlayerViewModel vm = _f.CreateWithTracks(2);
        vm.SelectedTrack = vm.Tracks[1];
        IReadOnlyList<AudioSendMenuItem> menu = vm.CreateSendMenu();
        AudioSendMenuItem item = Assert.Single(menu);
        Assert.Equal("シーケンサーの音声トラックへ", item.Label);
        item.Command.Execute(null);
        Assert.Equal(new[] { vm.Tracks[1].Path }, _sequencer.Loaded);
        Assert.Equal(ModeIds.Sequencer, _navigator.CurrentModeId);
    }

    [Fact]
    public void 曲を選んでいなければ選べない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        vm.SelectedTrack = null;
        Assert.False(Assert.Single(vm.CreateSendMenu()).Command.CanExecute(null));
    }
}
