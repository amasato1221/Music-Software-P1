using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.AudioEdit.Tests.ViewModels;

/// <summary>オーディオ編集の「確定」「最初に戻す」を含む元に戻す（Issue #171）のテスト。</summary>
public sealed class AudioEditUndoTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly UndoablePage _undoable = new();
    private readonly FakePage _plain = new() { Title = "B" };
    private readonly ClipPlayer _player = new();
    private readonly AudioClip _clip = TestClips.Constant(48000, 0.5f);
    private readonly AudioClip _edited = TestClips.Constant(24000, 0.25f);

    public AudioEditUndoTests()
    {
        _decoder.Clips["a.wav"] = _clip;
        _decoder.Clips["b.wav"] = TestClips.Constant(1000, 0.1f);
        _undoable.Render = _ => _edited;
    }

    public void Dispose() => _dir.Dispose();

    private AudioEditViewModel Create(Func<Func<AudioClip>, Task<AudioClip>>? runner = null) => new(
        new IAudioEditPage[] { _undoable, _plain },
        _player,
        _decoder,
        _s.Dialogs,
        _s.Status,
        _s.Logger,
        runner ?? (work => Task.FromResult(work())));

    private async Task<AudioEditViewModel> CreateOpenedAsync()
    {
        AudioEditViewModel vm = Create();
        await vm.OpenFileAsync("a.wav");
        return vm;
    }

    [Fact]
    public void ページへ履歴を渡す()
    {
        AudioEditViewModel vm = Create();
        Assert.Same(vm.History, _undoable.History);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public async Task 確定を元に戻すと確定前の音とページの編集に戻る()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _undoable.Edits = 3;    // 確定前の未確定の編集
        await vm.ApplyAsync();
        Assert.Same(_edited, vm.Clip);
        Assert.Equal(0, _undoable.Edits);
        Assert.Equal("「U」の確定", vm.History.UndoName);

        vm.PlayOriginal();
        Assert.True(vm.History.Undo());
        Assert.Same(_clip, vm.Clip);
        Assert.False(vm.IsPlaying);
        Assert.Equal(3, _undoable.Edits);                // 写しに戻る（読み込み直さない）
        Assert.Equal(_clip, _plain.Loaded[^1]);          // 写しを持たないページは読み込み直す
        Assert.True(vm.IsDirty);                         // 未確定の編集が残っている
        Assert.Equal(1, _undoable.Restores);

        Assert.True(vm.History.Redo());
        Assert.Same(_edited, vm.Clip);
        Assert.Equal(0, _undoable.Edits);
    }

    [Fact]
    public async Task 確定するとそれより前の履歴は消える_確定前の音は1つだけ()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _undoable.Edits = 1;
        vm.History.Record(new DelegateEditCommand("ページの操作", () => { }, () => { }));
        await vm.ApplyAsync();
        _undoable.Edits = 2;
        vm.History.Record(new DelegateEditCommand("確定後の操作", () => { }, () => { }));
        _undoable.Render = _ => TestClips.Constant(100, 0.2f);
        await vm.ApplyAsync();
        Assert.Equal(new[] { "「U」の確定" }, vm.History.UndoNames);
        vm.History.Undo();
        Assert.Same(_edited, vm.Clip);
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public async Task 最初に戻すも元に戻せる()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _undoable.Edits = 1;
        await vm.ApplyAsync();
        _undoable.Edits = 5;
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.Revert();
        Assert.Same(_clip, vm.Clip);
        Assert.Equal("最初に戻す", vm.History.UndoName);

        vm.History.Undo();
        Assert.Same(_edited, vm.Clip);
        Assert.Equal(5, _undoable.Edits);
        vm.History.Redo();
        Assert.Same(_clip, vm.Clip);
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task 取りやめた最初に戻すは積まない()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _undoable.Edits = 1;
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.Revert();
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public async Task 開く_保存すると履歴を消す()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _undoable.Edits = 1;
        await vm.ApplyAsync();
        Assert.True(vm.History.CanUndo);

        _s.Dialogs.SaveResult = Path.Combine(_dir.Path, "out.wav");
        Assert.True(await vm.SaveAsAsync());
        Assert.False(vm.History.CanUndo);

        vm.History.Record(new DelegateEditCommand("操作", () => { }, () => { }));
        await vm.OpenFileAsync("b.wav");
        Assert.False(vm.History.CanUndo);
    }

    [Fact]
    public async Task 開けなかったときと確定に失敗したときは履歴を変えない()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        vm.History.Record(new DelegateEditCommand("操作", () => { }, () => { }));
        await vm.OpenFileAsync("ない.wav");
        Assert.True(vm.History.CanUndo);

        _undoable.Edits = 1;
        _undoable.Render = _ => throw new InvalidOperationException("失敗");
        await vm.ApplyAsync();
        Assert.Equal(new[] { "操作" }, vm.History.UndoNames);
    }

    [Fact]
    public async Task 計算の間は元に戻せない()
    {
        var pending = new TaskCompletionSource<AudioClip>();
        var busyVm = new AudioEditViewModel(
            new IAudioEditPage[] { new UndoablePage { Edits = 1, Render = _ => _edited } },
            _player, _decoder, _s.Dialogs, _s.Status, _s.Logger,
            work => pending.Task);

        // 読み込みの間（計算中）
        Task opening = busyVm.OpenFileAsync("a.wav");
        busyVm.History.Record(new DelegateEditCommand("前の操作", () => { }, () => { }));
        Assert.True(busyVm.IsBusy);
        Assert.False(busyVm.History.Undo());
        pending.SetResult(_clip);
        await opening;
        Assert.False(busyVm.IsBusy);
        Assert.False(busyVm.History.IsGrouping);
    }

    [Fact]
    public void モードの履歴は画面の履歴()
    {
        using var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), _decoder, new IAudioEditPage[] { _undoable });
        IUndoableMode undoable = m;
        Assert.Same(m.AudioEditViewModel.History, undoable.History);
    }

    [Fact]
    public void 標準のページは両方とも元に戻せる()
    {
        using var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext());
        Assert.All(m.AudioEditViewModel.Pages, p => Assert.Same(m.History, Assert.IsAssignableFrom<IUndoableEditPage>(p).History));
    }

    /// <summary>元に戻せる偽ページ（Edits の数を編集の代わりにする）。</summary>
    private sealed class UndoablePage : ObservableObject, IUndoableEditPage
    {
        private int _edits;

        public string Title => "U";

        public int Edits
        {
            get => _edits;
            set
            {
                _edits = value;
                OnPropertyChanged(nameof(HasPendingEdits));
            }
        }

        public bool HasPendingEdits => _edits > 0;

        public UndoHistory? History { get; set; }

        public Func<AudioClip, AudioClip>? Render { get; set; }

        public int Restores { get; private set; }

        public void Load(AudioClip? clip) => Edits = 0;

        public Func<AudioClip, AudioClip> CreateRenderer()
        {
            Func<AudioClip, AudioClip>? render = Render;
            return clip => render is null ? clip : render(clip);
        }

        public object CaptureSnapshot() => _edits;

        public void RestoreSnapshot(object snapshot)
        {
            Restores++;
            Edits = (int)snapshot;
        }
    }
}
