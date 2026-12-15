using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Tests;

/// <summary>決まったモードへ音声を送る（AudioSendService.SendTo／CanSendTo、録音一覧の「編集…」、Issue #170）。</summary>
public class AudioSendToTests
{
    private sealed class Navigator : IModeNavigator
    {
        public List<string> Switched { get; } = new();

        public string CurrentModeId => ModeIds.Recorder;

        public void SwitchTo(string modeId) => Switched.Add(modeId);
    }

    private sealed class Target(string id, bool result = true) : IAssetLoadTarget
    {
        public List<AssetReference> Loaded { get; } = new();

        public string ModeId => id;

        public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? id : null;

        public bool LoadAsset(AssetReference asset)
        {
            Loaded.Add(asset);
            return result;
        }
    }

    private readonly Navigator _navigator = new();

    private AudioSendService Connected(params IAssetLoadTarget[] targets)
    {
        var router = new AssetLoadRouter(_navigator);
        foreach (IAssetLoadTarget target in targets)
        {
            router.Register(target);
        }

        return new AudioSendService { Router = router };
    }

    [Fact]
    public void 送り先があれば頼みを付けて送り_そのモードへ切り替える()
    {
        var edit = new Target(ModeIds.AudioEdit);
        AudioSendService service = Connected(new Target(ModeIds.Player), edit);
        Assert.True(service.CanSendTo(ModeIds.AudioEdit));
        Assert.True(service.SendTo(ModeIds.AudioEdit, "/r/take.wav", AudioSendService.AudioEditCutHint));
        AssetReference sent = Assert.Single(edit.Loaded);
        Assert.Equal("/r/take.wav", sent.FilePath);
        Assert.Equal("take", sent.Name);
        Assert.Equal(AssetKind.LongAudio, sent.Kind);
        Assert.Equal(AudioSendService.AudioEditCutHint, sent.OpenHint);
        Assert.Equal(new[] { ModeIds.AudioEdit }, _navigator.Switched);
    }

    [Fact]
    public void 頼みなしでも送れる()
    {
        var edit = new Target(ModeIds.AudioEdit);
        Assert.True(Connected(edit).SendTo(ModeIds.AudioEdit, "/r/a.wav"));
        Assert.Null(Assert.Single(edit.Loaded).OpenHint);
    }

    [Fact]
    public void 送り先がない_つながっていない_読み込めないときはfalse()
    {
        AudioSendService service = Connected(new Target(ModeIds.Player));
        Assert.False(service.CanSendTo(ModeIds.AudioEdit));
        Assert.False(service.SendTo(ModeIds.AudioEdit, "/r/a.wav"));

        var notConnected = new AudioSendService();
        Assert.False(notConnected.CanSendTo(ModeIds.AudioEdit));
        Assert.False(notConnected.SendTo(ModeIds.AudioEdit, "/r/a.wav"));

        Assert.False(Connected(new Target(ModeIds.AudioEdit, result: false)).SendTo(ModeIds.AudioEdit, "/r/a.wav"));
        Assert.Empty(_navigator.Switched);
    }

    [Fact]
    public void 引数の確認()
    {
        AudioSendService service = Connected();
        Assert.Throws<ArgumentNullException>(() => service.SendTo(null!, "/a.wav"));
        Assert.Throws<ArgumentException>(() => service.SendTo("", "/a.wav"));
        Assert.Throws<ArgumentNullException>(() => service.SendTo(ModeIds.AudioEdit, null!));
        Assert.Throws<ArgumentException>(() => service.SendTo(ModeIds.AudioEdit, ""));
    }
}
