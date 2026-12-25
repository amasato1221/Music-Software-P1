using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.AudioEdit.Tests.Cut;

/// <summary>録音一覧の「編集…」から「切り貼り」ページで開く（Issue #170）のテスト。</summary>
public sealed class CutOpenHintTests
{
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();

    public CutOpenHintTests()
    {
        _decoder.Clips["a.wav"] = TestClips.Constant(4800, 0.5f);
    }

    private AudioEditModeModule Create(IReadOnlyList<IAudioEditPage>? pages = null) =>
        (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), _decoder, pages ?? AudioEditMode.CreateDefaultPages(_s.Status));

    [Fact]
    public void 印があれば切り貼りのページを選ぶ()
    {
        using AudioEditModeModule m = Create();
        Assert.True(m.LoadAsset(AudioSendService.ToAsset("a.wav") with { OpenHint = AudioEditMode.CutPageHint }));
        Assert.Equal(AudioEditMode.CutTitle, m.AudioEditViewModel.SelectedPage.Title);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ほかの印")]
    public void 印がなければ今のページのまま(string? hint)
    {
        using AudioEditModeModule m = Create();
        Assert.True(m.LoadAsset(AudioSendService.ToAsset("a.wav") with { OpenHint = hint }));
        Assert.Equal(AudioEditMode.TimingTitle, m.AudioEditViewModel.SelectedPage.Title);
    }

    [Fact]
    public void 切り貼りのページがなければ今のページのまま()
    {
        var page = new FakePage();
        using AudioEditModeModule m = Create(new IAudioEditPage[] { page });
        Assert.True(m.LoadAsset(AudioSendService.ToAsset("a.wav") with { OpenHint = AudioEditMode.CutPageHint }));
        Assert.Same(page, m.AudioEditViewModel.SelectedPage);
    }

    [Fact]
    public void 開けないときは選ばない()
    {
        using AudioEditModeModule m = Create();
        Assert.False(m.LoadAsset(new AssetReference(AssetKind.SynthPreset, "p", null, OpenHint: AudioEditMode.CutPageHint)));
        Assert.False(m.LoadAsset(new AssetReference(AssetKind.LongAudio, "p", null, OpenHint: AudioEditMode.CutPageHint)));
        Assert.Equal(AudioEditMode.TimingTitle, m.AudioEditViewModel.SelectedPage.Title);
    }
}
