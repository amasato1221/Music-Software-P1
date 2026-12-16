using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.AudioEdit.Tests;

/// <summary>
/// オーディオ編集のファイルメニュー対応（開く＝音声ファイル、保存・名前を付けて保存＝編集した音、最近使ったファイル）のテスト（U-EF-xx）。
/// 条件の組み合わせは docs/tests/ファイルメニュー_テスト仕様書.md の MCC 表。
/// </summary>
public sealed class AudioEditFileCommandTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly FakePage _page = new();
    private readonly List<string> _used = new();

    public AudioEditFileCommandTests()
    {
        _decoder.Clips["a.wav"] = TestClips.Constant(4800, 0.5f);
    }

    public void Dispose() => _dir.Dispose();

    /// <summary>計算を同期で動かす ViewModel</summary>
    private AudioEditViewModel CreateViewModel(Func<Func<AudioClip>, Task<AudioClip>>? runner = null)
    {
        var vm = new AudioEditViewModel(new IAudioEditPage[] { _page }, new ClipPlayer(), _decoder, _s.Dialogs, _s.Status, _s.Logger,
            runner ?? (work => Task.FromResult(work())));
        vm.FileUsed += (_, path) => _used.Add(path);
        return vm;
    }

    private AudioEditModeModule CreateModule()
    {
        var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), _decoder, new IAudioEditPage[] { _page });
        m.FileUsed += (_, path) => _used.Add(path);
        return m;
    }

    [Fact]
    public void U_EF_01_対応する操作は開く_保存_名前を付けて保存()
    {
        using AudioEditModeModule m = CreateModule();
        IFileCommandMode files = m;
        Assert.Null(files.FileCommandName(FileCommand.New));
        Assert.Equal("音声ファイル", files.FileCommandName(FileCommand.Open));
        Assert.Equal("編集した音", files.FileCommandName(FileCommand.Save));
        Assert.Equal("編集した音", files.FileCommandName(FileCommand.SaveAs));
        Assert.Null(files.FileCommandName(FileCommand.Export));
    }

    [Fact]
    public async Task U_EF_02_開くと保存はボタンと同じ_音がなければ保存は押せない()
    {
        using AudioEditModeModule m = CreateModule();
        Assert.True(m.CanExecuteFileCommand(FileCommand.Open));
        Assert.False(m.CanExecuteFileCommand(FileCommand.Save));
        Assert.False(m.CanExecuteFileCommand(FileCommand.SaveAs));

        m.ExecuteFileCommand(FileCommand.Open);                 // 選ばなかった
        Assert.False(m.AudioEditViewModel.HasClip);

        await m.AudioEditViewModel.OpenFileAsync("a.wav");
        Assert.True(m.CanExecuteFileCommand(FileCommand.Save));
        string path = Path.Combine(_dir.Path, "out.wav");
        _s.Dialogs.SaveResult = path;
        var saved = new TaskCompletionSource();
        m.FileUsed += (_, p) => { if (p == path) saved.TrySetResult(); };
        m.ExecuteFileCommand(FileCommand.Save);
        await saved.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(File.Exists(path));
        Assert.Equal(new[] { "a.wav", path }, _used);
    }

    [Fact]
    public async Task U_EF_03_最近使ったファイルをモードから開く()
    {
        using AudioEditModeModule m = CreateModule();
        var opened = new TaskCompletionSource();
        m.FileUsed += (_, _) => opened.TrySetResult();
        Assert.True(m.OpenRecentFile("a.wav"));
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("a.wav", m.AudioEditViewModel.FilePath);
        Assert.Equal(new[] { "a.wav" }, _used);
    }

    [Fact]
    public async Task U_EF_04_最近使ったファイル_処理中_変更を捨てないときは開かない_読めなければ記録しない()
    {
        var gate = new TaskCompletionSource<AudioClip>();
        bool block = true;
        AudioEditViewModel vm = CreateViewModel(work => block ? gate.Task : Task.FromResult(work()));
        Task first = vm.OpenFileAsync("a.wav");
        Assert.True(vm.IsBusy);
        Assert.False(vm.OpenRecentFile("a.wav"));               // 処理中（T, -）
        gate.SetResult(TestClips.Constant(4800, 0.5f));
        await first;
        block = false;

        _page.HasPendingEdits = true;                            // 処理中でない・確認でいいえ（F, T）
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(vm.OpenRecentFile("a.wav"));

        _s.Dialogs.ConfirmAnswers.Enqueue(true);                 // 処理中でない・確認ではい（F, F）
        Assert.True(vm.OpenRecentFile("bad.wav"));               // 読み込みは始めるが読めない
        Assert.Single(_s.Dialogs.Errors);
        Assert.Equal(new[] { "a.wav" }, _used);                  // 最初に開いた分だけ
        Assert.Throws<ArgumentException>(() => vm.OpenRecentFile(string.Empty));
    }

    [Fact]
    public async Task U_EF_05_保存できなかったときは記録しない()
    {
        AudioEditViewModel vm = CreateViewModel();
        await vm.OpenFileAsync("a.wav");
        _s.Dialogs.SaveResult = Path.Combine(_dir.Path, "no-such-dir", "x.wav");
        await vm.SaveAsAsync();
        Assert.Equal(new[] { "a.wav" }, _used);
    }
}
