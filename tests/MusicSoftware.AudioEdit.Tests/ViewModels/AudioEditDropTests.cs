using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.ViewModels;

namespace MusicSoftware.AudioEdit.Tests.ViewModels;

/// <summary>オーディオ編集へのファイルのドラッグ＆ドロップ（DropFilesAsync）のテスト。</summary>
public sealed class AudioEditDropTests
{
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly FakePage _page = new() { Title = "A" };
    private readonly AudioClip _clip = TestClips.Constant(48000, 0.5f);

    public AudioEditDropTests()
    {
        _decoder.Clips["a.wav"] = _clip;
        _decoder.Clips["b.mp3"] = TestClips.Constant(4800, 0.1f);
    }

    private AudioEditViewModel Create(Func<Func<AudioClip>, Task<AudioClip>>? runner = null) => new(
        new IAudioEditPage[] { _page },
        new ClipPlayer(),
        _decoder,
        _s.Dialogs,
        _s.Status,
        _s.Logger,
        runner ?? (work => Task.FromResult(work())));

    [Fact]
    public async Task 最初の音声ファイルを開く()
    {
        AudioEditViewModel vm = Create();
        await vm.DropFilesAsync(["メモ.txt", "a.wav", "b.mp3"]);
        Assert.Same(_clip, vm.Clip);
        Assert.Equal("a.wav", vm.FilePath);
        await Assert.ThrowsAsync<ArgumentNullException>(() => vm.DropFilesAsync(null!));
    }

    [Fact]
    public async Task 音声ファイルがなければ知らせて開かない()
    {
        AudioEditViewModel vm = Create();
        await vm.DropFilesAsync(["曲.msproj"]);
        Assert.False(vm.HasClip);
        Assert.Equal("ここにはドロップできない種類のファイルです：曲.msproj", _s.Status.Messages[^1]);
    }

    // 複数条件網羅：処理中か × 破棄の確認（未保存の編集がなければ確認しない）
    [Fact]
    public async Task 未保存の編集があれば確認し_いいえなら開かない()
    {
        AudioEditViewModel vm = Create();
        await vm.DropFilesAsync(["a.wav"]);
        _page.HasPendingEdits = true;

        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        await vm.DropFilesAsync(["b.mp3"]);
        Assert.Equal("a.wav", vm.FilePath);

        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        await vm.DropFilesAsync(["b.mp3"]);
        Assert.Equal("b.mp3", vm.FilePath);
    }

    [Fact]
    public async Task 処理中は何もしない()
    {
        var gate = new TaskCompletionSource<AudioClip>();
        AudioEditViewModel vm = Create(work => gate.Task);
        Task opening = vm.OpenFileAsync("a.wav");
        Assert.True(vm.IsBusy);

        await vm.DropFilesAsync(["b.mp3"]);
        Assert.Empty(_s.Dialogs.Confirms);
        gate.SetResult(_clip);
        await opening;
        Assert.Equal("a.wav", vm.FilePath);
    }
}
