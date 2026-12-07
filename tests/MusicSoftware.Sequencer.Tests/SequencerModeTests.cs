using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// SequencerMode（モードの入口）のテスト。共通基盤が用意した初期状態（準備中）を確認する。
/// 担当者が本物を実装したら、このテストも実装に合わせて書き換える。
/// </summary>
public class SequencerModeTests
{
    private static ModeContext EmptyContext() => new()
    {
        Dispatcher = null!,
        Dialogs = null!,
        Settings = null!,
        Logger = null!,
        Status = null!,
        Navigator = null!,
        AudioOutput = null!,
        AudioInput = null!,
        MidiInput = null!,
        SynthesizerFactory = null!,
        PlaylistSink = null!,
    };

    [Fact]
    public void 作成_IDと並び順と名前()
    {
        IModeModule module = SequencerMode.Create(EmptyContext());
        Assert.Equal(ModeIds.Sequencer, module.Id);
        Assert.Equal(SequencerMode.Order, module.Order);
        Assert.Equal(SequencerMode.DisplayName, module.DisplayName);
        Assert.Equal(SequencerMode.Description, module.Description);
    }

    [Fact]
    public void 作成_初期状態は準備中()
    {
        IModeModule module = SequencerMode.Create(EmptyContext());
        Assert.False(module.IsAvailable);
        Assert.IsType<PlaceholderViewModel>(module.ViewModel);
    }

    [Fact]
    public void 作成_共通サービスがnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => SequencerMode.Create(null!));
    }
}
