using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>ミキサーの音割れをステータスバーで知らせる（Issue #189）のテスト。docs/tests/シーケンサー_テスト仕様書.md 3.24。</summary>
public sealed class SequencerMixerClipTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly SequencerViewModel _vm;

    public SequencerMixerClipTests()
    {
        _vm = new SequencerViewModel(_env.CreateContext());
    }

    public void Dispose() => _vm.Dispose();

    [Fact]
    public void 印が新しく点いたらステータスバーで知らせる()
    {
        _vm.Mixer.UpdateMeters(new MixerMeters(new[] { 1f }, Array.Empty<float>(), 0.5f, 0.1));
        Assert.Equal(MixerViewModel.ClipWarningText, _env.Status.Messages[^1]);
        int count = _env.Status.Messages.Count;
        _vm.Mixer.UpdateMeters(new MixerMeters(new[] { 0.1f }, Array.Empty<float>(), 0.1f, 0.1));
        Assert.Equal(count, _env.Status.Messages.Count);
    }
}
