using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Services;

namespace MusicSoftware.AudioEdit.Tests;

/// <summary>ほかのモードの「送る ▾」・ドラッグから音声ファイルを受け取って開く（Issue #114）。</summary>
public sealed class AudioSendTargetTests
{
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly FakePage _page = new();
    private readonly AudioClip _clip = TestClips.Constant(4800, 0.5f);

    public AudioSendTargetTests()
    {
        _decoder.Clips["a.wav"] = _clip;
        _decoder.Clips["b.wav"] = TestClips.Constant(4800, 0.2f);
    }

    /// <summary>計算を同期で動かす ViewModel を作る。</summary>
    private AudioEditViewModel CreateViewModel(Func<Func<AudioClip>, Task<AudioClip>>? runner = null) => new(
        new IAudioEditPage[] { _page },
        new ClipPlayer(),
        _decoder,
        _s.Dialogs,
        _s.Status,
        _s.Logger,
        runner ?? (work => Task.FromResult(work())));

    private AudioEditModeModule CreateModule() =>
        (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), _decoder, new IAudioEditPage[] { _page });

    /// <summary>後ろで続く読み込みが終わるのを待つ。</summary>
    private static async Task WaitIdleAsync(AudioEditViewModel vm)
    {
        for (int i = 0; i < 200 && (vm.IsBusy || vm.Clip is null); i++)
        {
            await Task.Delay(10);
        }
    }

    // ── ViewModel：BeginOpenFile（処理中 × 未保存の編集 × 確認の答え） ──

    [Fact]
    public void 編集がなければ確認せずに開く()
    {
        AudioEditViewModel vm = CreateViewModel();
        Assert.True(vm.BeginOpenFile("a.wav"));
        Assert.Same(_clip, vm.Clip);
        Assert.Equal("a.wav", vm.FilePath);
        Assert.Empty(_s.Dialogs.Confirms);
    }

    [Theory]
    [InlineData(true, true, "b.wav")]   // 捨ててよい → 開く
    [InlineData(false, false, "a.wav")] // 取りやめ → 開かない
    public async Task 保存していない編集があれば確認する(bool answer, bool opened, string expectedPath)
    {
        AudioEditViewModel vm = CreateViewModel();
        await vm.OpenFileAsync("a.wav");
        _page.HasPendingEdits = true;
        _s.Dialogs.ConfirmAnswers.Enqueue(answer);
        Assert.Equal(opened, vm.BeginOpenFile("b.wav"));
        Assert.Single(_s.Dialogs.Confirms);
        Assert.Equal(expectedPath, vm.FilePath);
    }

    [Fact]
    public async Task 処理中は確認もせずに開かない()
    {
        var gate = new TaskCompletionSource<AudioClip>();
        AudioEditViewModel vm = CreateViewModel(_ => gate.Task);
        Task opening = vm.OpenFileAsync("a.wav");
        Assert.True(vm.IsBusy);
        Assert.False(vm.BeginOpenFile("b.wav"));
        Assert.Empty(_s.Dialogs.Confirms);
        gate.SetResult(_clip);
        await opening;
        Assert.Equal("a.wav", vm.FilePath);
    }

    [Fact]
    public void 読めないファイルはメッセージを出す()
    {
        AudioEditViewModel vm = CreateViewModel();
        Assert.True(vm.BeginOpenFile("none.wav"));
        Assert.Null(vm.Clip);
        Assert.Single(_s.Dialogs.Errors);
    }

    [Fact]
    public void ViewModel_引数の確認()
    {
        AudioEditViewModel vm = CreateViewModel();
        Assert.Throws<ArgumentNullException>(() => vm.BeginOpenFile(null!));
        Assert.Throws<ArgumentException>(() => vm.BeginOpenFile(""));
    }

    // ── モード：送り先（IAssetLoadTarget）とドロップの受け取り（IAudioImportTarget） ──

    [Theory]
    [InlineData(AssetKind.Loop, AudioEditModeModule.AudioLoadLabel)]
    [InlineData(AssetKind.OneShot, AudioEditModeModule.AudioLoadLabel)]
    [InlineData(AssetKind.LongAudio, AudioEditModeModule.AudioLoadLabel)]
    [InlineData(AssetKind.SynthPreset, null)]
    [InlineData(AssetKind.SamplerKit, null)]
    [InlineData(AssetKind.EffectPreset, null)]
    public void 音声だけ受け取る(AssetKind kind, string? label)
    {
        using AudioEditModeModule m = CreateModule();
        IAssetLoadTarget target = m;
        Assert.Equal("audioedit", target.ModeId);
        Assert.Equal(label, target.GetLoadLabel(kind));
    }

    [Fact]
    public async Task 送られた音声を開く()
    {
        using AudioEditModeModule m = CreateModule();
        Assert.True(m.LoadAsset(new AssetReference(AssetKind.LongAudio, "a", "a.wav")));
        await WaitIdleAsync(m.AudioEditViewModel);
        Assert.Equal("a.wav", m.AudioEditViewModel.FilePath);
    }

    // 判定条件・条件網羅：音声か × 場所がある × 開き始められたか
    [Theory]
    [InlineData(AssetKind.SynthPreset, "a.wav", false)] // 音声でない
    [InlineData(AssetKind.LongAudio, null, false)]      // 場所なし
    [InlineData(AssetKind.LongAudio, "", false)]        // 場所が空
    public void 音声ファイルでなければ受け取らない(AssetKind kind, string? path, bool expected)
    {
        using AudioEditModeModule m = CreateModule();
        Assert.Equal(expected, m.LoadAsset(new AssetReference(kind, "x", path)));
        Assert.Null(m.AudioEditViewModel.FilePath);
    }

    [Fact]
    public async Task 確認で取りやめたら_false()
    {
        using AudioEditModeModule m = CreateModule();
        m.LoadAsset(new AssetReference(AssetKind.LongAudio, "a", "a.wav"));
        await WaitIdleAsync(m.AudioEditViewModel);
        _page.HasPendingEdits = true;
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(m.LoadAsset(new AssetReference(AssetKind.LongAudio, "b", "b.wav")));
        Assert.Equal("a.wav", m.AudioEditViewModel.FilePath);
    }

    [Fact]
    public async Task 落とされた音声は先頭だけ開く_空なら何もしない()
    {
        using AudioEditModeModule m = CreateModule();
        IAudioImportTarget target = m;
        target.ImportAudioFiles(Array.Empty<string>());
        Assert.Null(m.AudioEditViewModel.FilePath);
        target.ImportAudioFiles(new[] { "b.wav", "a.wav" });
        await WaitIdleAsync(m.AudioEditViewModel);
        Assert.Equal("b.wav", m.AudioEditViewModel.FilePath);
    }

    [Fact]
    public void モード_引数の確認()
    {
        using AudioEditModeModule m = CreateModule();
        Assert.Throws<ArgumentNullException>(() => m.LoadAsset(null!));
        Assert.Throws<ArgumentNullException>(() => m.ImportAudioFiles(null!));
    }
}
