using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.AudioEdit.Tests.ViewModels;

/// <summary>AudioEditViewModel（オーディオ編集画面の共通部分）のテスト。</summary>
public sealed class AudioEditViewModelTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly FakePage _page1 = new() { Title = "A" };
    private readonly FakePage _page2 = new() { Title = "B" };
    private readonly ClipPlayer _player = new();
    private readonly AudioClip _clip = TestClips.Constant(48000, 0.5f);

    public AudioEditViewModelTests()
    {
        _decoder.Clips["a.wav"] = _clip;
    }

    public void Dispose() => _dir.Dispose();

    /// <summary>計算を同期で動かす ViewModel を作る。</summary>
    private AudioEditViewModel Create(Func<Func<AudioClip>, Task<AudioClip>>? runner = null) => new(
        new IAudioEditPage[] { _page1, _page2 },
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
    public void 引数の確認()
    {
        var pages = new IAudioEditPage[] { _page1 };
        Assert.Throws<ArgumentNullException>(() => new AudioEditViewModel(null!, _player, _decoder, _s.Dialogs, _s.Status, _s.Logger));
        Assert.Throws<ArgumentException>(() => new AudioEditViewModel(Array.Empty<IAudioEditPage>(), _player, _decoder, _s.Dialogs, _s.Status, _s.Logger));
        Assert.Throws<ArgumentNullException>(() => new AudioEditViewModel(pages, null!, _decoder, _s.Dialogs, _s.Status, _s.Logger));
        Assert.Throws<ArgumentNullException>(() => new AudioEditViewModel(pages, _player, null!, _s.Dialogs, _s.Status, _s.Logger));
        Assert.Throws<ArgumentNullException>(() => new AudioEditViewModel(pages, _player, _decoder, null!, _s.Status, _s.Logger));
        Assert.Throws<ArgumentNullException>(() => new AudioEditViewModel(pages, _player, _decoder, _s.Dialogs, null!, _s.Logger));
        Assert.Throws<ArgumentNullException>(() => new AudioEditViewModel(pages, _player, _decoder, _s.Dialogs, _s.Status, null!));
    }

    [Fact]
    public void 初期状態_開くだけ押せる()
    {
        AudioEditViewModel vm = Create();
        Assert.Same(_page1, vm.SelectedPage);
        Assert.False(vm.HasClip);
        Assert.Null(vm.Clip);
        Assert.Null(vm.FilePath);
        Assert.Contains("開いて", vm.FileName);
        Assert.Equal("0:00.0", vm.DurationText);
        Assert.Equal("0:00.0", vm.PositionText);
        Assert.Empty(vm.Peaks);
        Assert.False(vm.IsDirty);
        Assert.False(vm.IsBusy);
        Assert.Equal(string.Empty, vm.BusyMessage);
        Assert.True(vm.OpenCommand.CanExecute(null));
        Assert.False(vm.SaveAsCommand.CanExecute(null));
        Assert.False(vm.PlayCommand.CanExecute(null));
        Assert.False(vm.PlayOriginalCommand.CanExecute(null));
        Assert.False(vm.StopCommand.CanExecute(null));
        Assert.False(vm.ApplyCommand.CanExecute(null));
        Assert.False(vm.RevertCommand.CanExecute(null));
        Assert.False(vm.SeekCommand.CanExecute(0.5));
        Assert.Null(vm.UnsavedName);
    }

    [Fact]
    public async Task 音がないときの操作は何もしない()
    {
        AudioEditViewModel vm = Create();
        vm.PlayOriginal();
        vm.Seek(0.5);
        vm.Revert();
        vm.RefreshPosition();
        Assert.True(vm.ApplyAsync().IsCompleted);
        Assert.True(vm.PlayEditedAsync().IsCompleted);
        Task<bool> saving = vm.SaveAsAsync();
        Assert.True(saving.IsCompleted);
        Assert.False(await saving);
        Assert.False(vm.IsPlaying);
        Assert.Null(_player.Clip);
        Assert.Empty(_s.Dialogs.Confirms);
    }

    [Fact]
    public void ページの切替_一覧にないものやnullは無視()
    {
        AudioEditViewModel vm = Create();
        vm.SelectedPage = _page2;
        Assert.Same(_page2, vm.SelectedPage);
        vm.SelectedPage = new FakePage();
        Assert.Same(_page2, vm.SelectedPage);
        vm.SelectedPage = null!;
        Assert.Same(_page2, vm.SelectedPage);
        vm.SelectedPage = _page2; // 同じなら何もしない
        Assert.Same(_page2, vm.SelectedPage);
    }

    [Fact]
    public async Task ファイルを開くと波形と長さが出て_全ページに渡る()
    {
        AudioEditViewModel vm = Create();
        _s.Dialogs.OpenResult.Add("a.wav");
        await vm.OpenAsync();

        Assert.Same(_clip, vm.Clip);
        Assert.True(vm.HasClip);
        Assert.Equal("a.wav", vm.FilePath);
        Assert.Equal("a.wav", vm.FileName);
        Assert.Equal("0:01.0", vm.DurationText);
        Assert.Equal(AudioEditViewModel.PeakCount, vm.Peaks.Length);
        Assert.Equal(new AudioClip?[] { _clip }, _page1.Loaded);
        Assert.Equal(new AudioClip?[] { _clip }, _page2.Loaded);
        Assert.False(vm.IsDirty);
        Assert.Contains("開きました：a.wav", _s.Status.Messages);
        Assert.True(vm.SaveAsCommand.CanExecute(null));
        Assert.True(vm.PlayCommand.CanExecute(null));
        Assert.True(vm.SeekCommand.CanExecute(0.5));
    }

    [Fact]
    public async Task 上限で切ったときはその旨を出す()
    {
        _decoder.Clips["long.wav"] = AudioClip.FromStereo(new float[(AudioClip.MaxFrames + 1) * 2]);
        AudioEditViewModel vm = Create();
        await vm.OpenFileAsync("long.wav");
        Assert.Contains(_s.Status.Messages, m => m.StartsWith("10 分を超えた部分は切りました", StringComparison.Ordinal));
        await Assert.ThrowsAsync<ArgumentException>(() => vm.OpenFileAsync(""));
    }

    [Fact]
    public async Task 開くのをやめた_読めない()
    {
        AudioEditViewModel vm = Create();
        await vm.OpenAsync(); // 選ばなかった
        Assert.False(vm.HasClip);

        await vm.OpenFileAsync("bad.wav");
        Assert.False(vm.HasClip);
        Assert.Single(_s.Dialogs.Errors);
        Assert.Contains(_s.Logger.Messages, m => m.StartsWith("E:", StringComparison.Ordinal));
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task 未保存の編集があれば開く前に確認_いいえなら開かない()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _page1.HasPendingEdits = true;
        Assert.True(vm.IsDirty);
        _s.Dialogs.OpenResult.Add("a.wav");

        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        await vm.OpenAsync();
        Assert.Single(_page1.Loaded);

        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        await vm.OpenAsync();
        Assert.Equal(2, _page1.Loaded.Count);
    }

    /// <summary>試聴の前に出力先を確かめる。鳴らせなければ計算もせず、再生もしない。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 試聴_出力先を確かめる(bool ready)
    {
        int checks = 0;
        var vm = new AudioEditViewModel(
            new IAudioEditPage[] { _page1, _page2 }, _player, _decoder, _s.Dialogs, _s.Status, _s.Logger,
            work => Task.FromResult(work()),
            () =>
            {
                checks++;
                return ready;
            });
        await vm.OpenFileAsync("a.wav");
        int rendered = 0;
        _page1.HasPendingEdits = true;
        _page1.Render = c =>
        {
            rendered++;
            return c;
        };

        await vm.PlayEditedAsync();
        Assert.Equal(ready, vm.IsPlaying);
        Assert.Equal(ready ? 1 : 0, rendered);
        vm.Stop();

        vm.PlayOriginal();
        Assert.Equal(ready, vm.IsPlaying);
        Assert.Equal(2, checks);
    }

    [Fact]
    public async Task 試聴_編集前と編集後_編集がなければ計算しない()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        AudioClip edited = TestClips.Constant(24000, 0.1f);
        _page1.Render = _ => edited;

        // 未確定の編集なし → 今の音をそのまま
        await vm.PlayEditedAsync();
        Assert.Same(_clip, _player.Clip);
        Assert.True(vm.IsPlaying);
        Assert.True(vm.IsPlayingEdited);
        Assert.True(vm.StopCommand.CanExecute(null));

        // 未確定の編集あり → 計算した音
        _page1.HasPendingEdits = true;
        await vm.PlayEditedAsync();
        Assert.Same(edited, _player.Clip);

        vm.PlayOriginal();
        Assert.Same(_clip, _player.Clip);
        Assert.False(vm.IsPlayingEdited);

        vm.Stop();
        Assert.False(vm.IsPlaying);
        Assert.False(_player.IsPlaying);
    }

    [Fact]
    public async Task 試聴の位置は長さが違っても割合で引き継ぐ_末尾なら先頭から()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        AudioClip half = TestClips.Constant(24000, 0.1f);
        _page1.Render = _ => half;
        _page1.HasPendingEdits = true;

        vm.Seek(0.5);
        Assert.Equal(0.5, vm.Progress, 3);
        vm.PlayOriginal();
        Assert.Equal(24000, _player.PositionFrame);

        await vm.PlayEditedAsync();
        Assert.Equal(12000, _player.PositionFrame);
        Assert.Equal(0.5, vm.Progress, 3);

        // 同じ音で鳴らし直すときは位置をそのまま使う
        await vm.PlayEditedAsync();
        Assert.Equal(12000, _player.PositionFrame);

        // 末尾まで進めてから鳴らすと先頭から
        vm.Seek(1.0);
        Assert.False(_player.IsPlaying);
        vm.PlayOriginal();
        Assert.Equal(0, _player.PositionFrame);
    }

    [Fact]
    public async Task 試聴前に長さ0の音を鳴らしていた場合は位置をそのまま()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _player.Play(AudioClip.Silence(0), 0);
        vm.Seek(0.25);
        vm.PlayOriginal();
        Assert.Equal(12000, _player.PositionFrame);
    }

    [Fact]
    public async Task 長さ0の音でも開ける()
    {
        _decoder.Clips["empty.wav"] = AudioClip.Silence(0);
        AudioEditViewModel vm = Create();
        await vm.OpenFileAsync("empty.wav");
        Assert.Equal(0.0, vm.Progress);
        vm.PlayOriginal();
        Assert.False(vm.IsPlaying);
    }

    [Fact]
    public async Task 再生中のシークは鳴らし直し_範囲外は収める()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        vm.PlayOriginal();
        vm.Seek(0.75);
        Assert.Equal(36000, _player.PositionFrame);
        Assert.True(_player.IsPlaying);
        Assert.Equal("0:00.7", vm.PositionText);

        vm.Seek(-1);
        Assert.Equal(0, _player.PositionFrame);
        vm.SeekCommand.Execute(2.0);
        Assert.Equal(1.0, vm.Progress);
        vm.SeekCommand.Execute("x"); // double でなければ 0
        Assert.Equal(0.0, vm.Progress);
    }

    [Fact]
    public async Task 位置の更新_鳴り終わると止まる()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        vm.RefreshPosition(); // 止まっているときは何もしない
        vm.PlayOriginal();
        _player.Read(new float[24000 * 2]);
        vm.RefreshPosition();
        Assert.Equal(0.5, vm.Progress, 3);
        Assert.True(vm.IsPlaying);

        _player.Read(new float[24000 * 2]);
        vm.RefreshPosition();
        Assert.False(vm.IsPlaying);
        Assert.Equal(1.0, vm.Progress, 3);

        // 鳴り終わった後は先頭から
        vm.PlayOriginal();
        Assert.Equal(0, _player.PositionFrame);
    }

    [Fact]
    public async Task 位置の更新_再生器が止まっていたら止める()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        vm.PlayOriginal();
        _player.Stop();
        vm.RefreshPosition();
        Assert.False(vm.IsPlaying);
    }

    [Fact]
    public async Task 確定すると今の音になり_ページへ渡り_最初に戻せる()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        AudioClip edited = TestClips.Constant(100, 0.2f);
        _page1.Render = _ => edited;
        Assert.False(vm.ApplyCommand.CanExecute(null));
        await vm.ApplyAsync(); // 編集なしなら何もしない
        Assert.Same(_clip, vm.Clip);

        _page1.HasPendingEdits = true;
        Assert.True(vm.ApplyCommand.CanExecute(null));
        vm.PlayOriginal();
        await vm.ApplyAsync();
        Assert.Same(edited, vm.Clip);
        Assert.False(vm.IsPlaying);
        Assert.Equal(edited, _page2.Loaded[^1]);
        Assert.True(vm.IsDirty); // 開いた音と違う
        Assert.Contains("「A」の編集を確定しました", _s.Status.Messages);

        // 最初に戻す：いいえ → そのまま、はい → 戻る
        Assert.True(vm.RevertCommand.CanExecute(null));
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.Revert();
        Assert.Same(edited, vm.Clip);
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.Revert();
        Assert.Same(_clip, vm.Clip);
        Assert.False(vm.IsDirty);

        // 編集がなければ戻さない（確認も出さない）
        int confirms = _s.Dialogs.Confirms.Count;
        vm.Revert();
        Assert.Equal(confirms, _s.Dialogs.Confirms.Count);
    }

    [Fact]
    public async Task 計算に失敗したら確定しない()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _page1.Render = _ => throw new InvalidOperationException("失敗");
        _page1.HasPendingEdits = true;
        await vm.ApplyAsync();
        Assert.Same(_clip, vm.Clip);
        await vm.PlayEditedAsync();
        Assert.False(vm.IsPlaying);
        Assert.Equal(2, _s.Dialogs.Errors.Count);
    }

    [Fact]
    public async Task 保存_キャンセル_成功で新しい基準になる()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        AudioClip edited = TestClips.Constant(100, 0.2f);
        _page1.Render = _ => edited;
        _page1.HasPendingEdits = true;

        Assert.False(await vm.SaveAsAsync()); // キャンセル
        Assert.Equal("a_編集.wav", _s.Dialogs.LastSaveDefaultName);
        Assert.Same(_clip, vm.Clip);

        string path = Path.Combine(_dir.Path, "out.wav");
        _s.Dialogs.SaveResult = path;
        Assert.True(await vm.SaveAsAsync());
        Assert.True(File.Exists(path));
        Assert.Same(edited, vm.Clip);
        Assert.Equal(path, vm.FilePath);
        Assert.Equal("out.wav", vm.FileName);
        Assert.False(vm.IsDirty);
        Assert.Contains("保存しました：out.wav", _s.Status.Messages);
        Assert.Equal(100, new WavAudioClipDecoder().Decode(path).FrameCount);
    }

    [Fact]
    public async Task 保存に失敗したら変えない()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _s.Dialogs.SaveResult = Path.Combine(_dir.Path, "no-such-dir", "x.wav");
        Assert.False(await vm.SaveAsAsync());
        Assert.Same(_clip, vm.Clip);
        Assert.Equal("a.wav", vm.FilePath);
        Assert.Single(_s.Dialogs.Errors);
    }

    [Fact]
    public async Task 計算中は他の操作をしない()
    {
        var gate = new TaskCompletionSource<AudioClip>();
        AudioEditViewModel vm = Create(work => gate.Task);
        _s.Dialogs.OpenResult.Add("a.wav");
        Task opening = vm.OpenAsync();
        Assert.True(vm.IsBusy);
        Assert.Equal("読み込み中…", vm.BusyMessage);
        Assert.False(vm.OpenCommand.CanExecute(null));

        // 計算中の呼び出しはすべて素通り
        await vm.OpenAsync();
        Assert.True(vm.OpenFileAsync("a.wav").IsCompleted);
        gate.SetResult(_clip);
        await opening;
        Assert.False(vm.IsBusy);
        Assert.Same(_clip, vm.Clip);
    }

    [Fact]
    public async Task 計算中は試聴_確定_保存_戻すをしない()
    {
        var gate = new TaskCompletionSource<AudioClip>();
        bool block = false;
        AudioEditViewModel vm = Create(work => block ? gate.Task : Task.FromResult(work()));
        await vm.OpenFileAsync("a.wav");
        _page1.HasPendingEdits = true;
        _page1.Render = _ => TestClips.Constant(10, 0.1f);

        block = true;
        Task applying = vm.ApplyAsync();
        Assert.True(vm.IsBusy);
        Assert.False(vm.PlayOriginalCommand.CanExecute(null));
        Assert.False(vm.RevertCommand.CanExecute(null));
        Assert.False(vm.SaveAsCommand.CanExecute(null));
        Assert.False(vm.PlayCommand.CanExecute(null));
        Assert.False(vm.ApplyCommand.CanExecute(null));
        Assert.True(vm.PlayEditedAsync().IsCompleted);
        vm.PlayOriginal();
        Assert.False(vm.IsPlaying);
        Assert.True(vm.ApplyAsync().IsCompleted);
        Task<bool> saving = vm.SaveAsAsync();
        Assert.True(saving.IsCompleted);
        Assert.False(await saving);
        vm.Revert();
        Assert.Null(_s.Dialogs.LastSaveDefaultName);
        Assert.Empty(_s.Dialogs.Confirms);

        gate.SetResult(TestClips.Constant(10, 0.1f));
        await applying;
        Assert.Equal(10, vm.Clip!.FrameCount);
    }

    [Fact]
    public async Task コマンドから呼べる()
    {
        AudioEditViewModel vm = Create();
        _s.Dialogs.OpenResult.Add("a.wav");
        vm.OpenCommand.Execute(null);
        Assert.True(vm.HasClip);

        vm.PlayCommand.Execute(null);
        Assert.True(vm.IsPlaying);
        vm.StopCommand.Execute(null);
        vm.PlayOriginalCommand.Execute(null);
        Assert.True(vm.IsPlaying);
        vm.StopCommand.Execute(null);

        _page1.HasPendingEdits = true;
        _page1.Render = _ => TestClips.Constant(10, 0.1f);
        vm.ApplyCommand.Execute(null);
        Assert.Equal(10, vm.Clip!.FrameCount);

        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.RevertCommand.Execute(null);
        Assert.Same(_clip, vm.Clip);

        _s.Dialogs.SaveResult = Path.Combine(_dir.Path, "c.wav");
        vm.SaveAsCommand.Execute(null);
        Assert.True(File.Exists(_s.Dialogs.SaveResult));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task スペースキーで試聴と停止()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        Assert.True(vm.HandleKey(new KeyInput("Space", true, false, false, false, false)));
        Assert.True(vm.IsPlaying);
        Assert.True(vm.HandleKey(new KeyInput("Space", true, false, false, false, false)));
        Assert.False(vm.IsPlaying);
        Assert.Throws<ArgumentNullException>(() => vm.HandleKey(null!));
    }

    [Theory]
    [InlineData("A", true, false, false, false, false)]
    [InlineData("Space", false, false, false, false, false)]
    [InlineData("Space", true, true, false, false, false)]
    [InlineData("Space", true, false, true, false, false)]
    [InlineData("Space", true, false, false, true, false)]
    [InlineData("Space", true, false, false, false, true)]
    public async Task スペース以外_離した_繰り返し_修飾キーつきは処理しない(string key, bool down, bool repeat, bool ctrl, bool shift, bool alt)
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        Assert.False(vm.HandleKey(new KeyInput(key, down, repeat, ctrl, shift, alt)));
        Assert.False(vm.IsPlaying);
    }

    [Fact]
    public async Task 終了時の確認_編集がなければ聞かない()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        Assert.Null(vm.UnsavedName);
        Assert.True(await vm.ConfirmSaveChangesAsync());
        Assert.Empty(_s.Dialogs.SaveQuestions);
        Assert.Empty(_s.Dialogs.Confirms);
    }

    /// <summary>
    /// 保存していない編集があるときの3択（docs/tests/保存確認_テスト仕様書.md の表 A）。
    /// 「保存する」は保存先を選んだか・書けたかで結果が変わる。
    /// </summary>
    [Theory]
    [InlineData(SaveChoice.Cancel, null, false, false)]
    [InlineData(SaveChoice.DontSave, null, true, false)]
    [InlineData(SaveChoice.Save, null, false, false)]           // 保存先を選ばなかった
    [InlineData(SaveChoice.Save, "no-such-dir/x.wav", false, false)] // 書けなかった
    [InlineData(SaveChoice.Save, "out.wav", true, true)]
    public async Task 終了時の確認_3択(SaveChoice choice, string? saveTo, bool expected, bool saved)
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _page2.HasPendingEdits = true;
        Assert.Equal("a.wav", vm.UnsavedName);
        _s.Dialogs.SaveAnswers.Enqueue(choice);
        _s.Dialogs.SaveResult = saveTo is null ? null : Path.Combine(_dir.Path, saveTo);

        Assert.Equal(expected, await vm.ConfirmSaveChangesAsync());
        Assert.Equal("「a.wav」への変更を保存しますか？\n保存しないと変更は失われます。", Assert.Single(_s.Dialogs.SaveQuestions));
        Assert.Equal(saved, File.Exists(Path.Combine(_dir.Path, "out.wav")));
        Assert.Equal(!saved, vm.IsDirty);
    }

    [Fact]
    public async Task 開く前の確認_保存してから開く_キャンセルなら開かない()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        _page1.HasPendingEdits = true;
        _s.Dialogs.OpenResult.Add("a.wav");

        _s.Dialogs.SaveAnswers.Enqueue(SaveChoice.Cancel);
        await vm.OpenAsync();
        Assert.Single(_page1.Loaded);

        _s.Dialogs.SaveAnswers.Enqueue(SaveChoice.Save);
        _s.Dialogs.SaveResult = Path.Combine(_dir.Path, "b.wav");
        await vm.OpenAsync();
        Assert.True(File.Exists(_s.Dialogs.SaveResult));
        Assert.Equal(3, _page1.Loaded.Count); // 保存で1回、開いて1回
    }

    [Fact]
    public async Task ページの他のプロパティ変更は無視()
    {
        AudioEditViewModel vm = await CreateOpenedAsync();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _page1.RaiseOther();
        Assert.Empty(changed);
        _page1.HasPendingEdits = true;
        Assert.Contains(nameof(AudioEditViewModel.IsDirty), changed);
    }

    [Fact]
    public async Task 既定の実行方法はTaskRun()
    {
        var vm = new AudioEditViewModel(new IAudioEditPage[] { _page1 }, _player, _decoder, _s.Dialogs, _s.Status, _s.Logger);
        await vm.OpenFileAsync("a.wav");
        Assert.Same(_clip, vm.Clip);
    }
}
