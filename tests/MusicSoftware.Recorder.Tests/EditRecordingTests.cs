using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>録音一覧の「編集…」（オーディオ編集の「切り貼り」で開く、Issue #170）のテスト。</summary>
public class EditRecordingTests : ViewModelTestBase
{
    private sealed class EditTarget(bool result) : IAssetLoadTarget
    {
        public List<AssetReference> Loaded { get; } = new();

        public string ModeId => ModeIds.AudioEdit;

        public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? "オーディオ編集で開く" : null;

        public bool LoadAsset(AssetReference asset)
        {
            Loaded.Add(asset);
            return result;
        }
    }

    private EditTarget Connect(bool result = true)
    {
        var target = new EditTarget(result);
        var router = new AssetLoadRouter(Env.Navigator);
        router.Register(target);
        Env.Context.AudioSend.Router = router;
        return target;
    }

    /// <summary>押せる条件 `選択あり && 送り先あり` の複数条件網羅。</summary>
    [Theory]
    [InlineData(false, true, false)]   // 選択なし（送り先は見ない）
    [InlineData(true, false, false)]   // 送り先なし
    [InlineData(true, true, true)]
    public void 押せる条件(bool selected, bool hasTarget, bool expected)
    {
        MakeWav("a.wav");
        if (hasTarget)
        {
            Connect();
        }

        using RecorderViewModel vm = Create();
        vm.Activate();
        if (selected)
        {
            Select(vm, "a.wav");
        }

        Assert.Equal(expected, vm.EditRecordingCommand.CanExecute(null));
    }

    [Fact]
    public void 選んだ録音を切り貼りの印を付けて送り_オーディオ編集へ切り替える()
    {
        string path = MakeWav("a.wav");
        EditTarget target = Connect();
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        vm.PlayRecordingCommand.Execute(null);   // 試聴中でも止めてから送る
        vm.EditRecordingCommand.Execute(null);
        AssetReference sent = Assert.Single(target.Loaded);
        Assert.Equal(path, sent.FilePath);
        Assert.Equal(AudioSendService.AudioEditCutHint, sent.OpenHint);
        Assert.Equal(ModeIds.AudioEdit, Env.Navigator.CurrentModeId);
        Assert.False(vm.IsPreviewPlaying);
    }

    [Fact]
    public void 開けなかったら知らせる_選択なしなら何もしない()
    {
        MakeWav("a.wav");
        EditTarget target = Connect(result: false);
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.SelectedRecording = null;
        vm.EditRecordingCommand.Execute(null);
        Assert.Empty(target.Loaded);

        Select(vm, "a.wav");
        vm.EditRecordingCommand.Execute(null);
        Assert.Contains("オーディオ編集で開けませんでした: a.wav", Env.Status.Messages);
    }
}
