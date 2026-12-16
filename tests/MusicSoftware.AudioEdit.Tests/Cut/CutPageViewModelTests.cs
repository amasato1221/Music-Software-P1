using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Cut;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.Core.Editing;

namespace MusicSoftware.AudioEdit.Tests.Cut;

/// <summary>ページ「切り貼り」（CutPageViewModel、Issue #170）のテスト。</summary>
public sealed class CutPageViewModelTests
{
    private const int Rate = AudioClip.SampleRate;
    private readonly FakeStatus _status = new();
    private readonly UndoHistory _history = new() { MergeWindow = TimeSpan.Zero };

    /// <summary>無音 1 秒・0.5 の音 1 秒・無音 1 秒</summary>
    private static AudioClip SilenceToneSilence()
    {
        var data = new float[Rate * 3 * 2];
        Array.Fill(data, 0.5f, Rate * 2, Rate * 2);
        return AudioClip.FromStereo(data);
    }

    private CutPageViewModel CreateLoaded(AudioClip? clip = null)
    {
        var vm = new CutPageViewModel(_status) { History = _history };
        vm.Load(clip ?? TestClips.Constant(Rate * 2, 0.5f));
        return vm;
    }

    [Fact]
    public void 初期状態_引数()
    {
        Assert.Throws<ArgumentNullException>(() => new CutPageViewModel(null!));
        var vm = new CutPageViewModel(_status);
        Assert.Equal("切り貼り", vm.Title);
        Assert.False(vm.HasClip);
        Assert.Null(vm.Clip);
        Assert.Null(vm.Result);
        Assert.False(vm.HasPendingEdits);
        Assert.Empty(vm.Operations);
        Assert.Equal("－", vm.ResultDurationText);
        Assert.StartsWith("範囲なし", vm.SelectionText);
        Assert.False(vm.KeepCommand.CanExecute(null));
        Assert.False(vm.NormalizeCommand.CanExecute(null));
        Assert.False(vm.TrimSilenceCommand.CanExecute(null));
        Assert.False(vm.ResetAllCommand.CanExecute(null));
        Assert.False(vm.SelectAllCommand.CanExecute(null));
        Assert.False(vm.ShowAllCommand.CanExecute(null));

        // 音がないときの操作は何もしない
        vm.Select(0, 100);
        vm.Zoom(0, 0.5);
        vm.Pan(100);
        Assert.False(vm.HasSelection);
        Assert.Equal(0, vm.ViewEnd);
    }

    [Fact]
    public void 読み込むと全体を表示し_範囲だけで押せるボタンは押せない()
    {
        CutPageViewModel vm = CreateLoaded();
        Assert.True(vm.HasClip);
        Assert.Same(vm.Clip, vm.Result);
        Assert.Equal(0, vm.ViewStart);
        Assert.Equal(Rate * 2, vm.ViewEnd);
        Assert.Equal("0:02.00", vm.ResultDurationText);
        Assert.False(vm.KeepCommand.CanExecute(null));
        Assert.False(vm.DeleteCommand.CanExecute(null));
        Assert.False(vm.SilenceCommand.CanExecute(null));
        Assert.False(vm.FadeInCommand.CanExecute(null));
        Assert.False(vm.FadeOutCommand.CanExecute(null));
        Assert.True(vm.NormalizeCommand.CanExecute(null));
        Assert.True(vm.TrimSilenceCommand.CanExecute(null));
        Assert.True(vm.SelectAllCommand.CanExecute(null));
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public void 範囲を選ぶ_逆向き_長さに収める_同じなら通知しない()
    {
        CutPageViewModel vm = CreateLoaded();
        vm.Select(Rate, Rate / 2);
        Assert.Equal(Rate / 2, vm.SelectionStart);
        Assert.Equal(Rate, vm.SelectionEnd);
        Assert.True(vm.HasSelection);
        Assert.Equal("0:00.50 ～ 0:01.00（0.50 秒）", vm.SelectionText);
        Assert.True(vm.KeepCommand.CanExecute(null));

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.Select(Rate / 2, Rate);
        Assert.Empty(changed);

        vm.Select(-100, Rate * 10);
        Assert.Equal(0, vm.SelectionStart);
        Assert.Equal(Rate * 2, vm.SelectionEnd);

        vm.SelectAllCommand.Execute(null);
        Assert.Equal(Rate * 2, vm.SelectionEnd);
    }

    /// <summary>選択を外す `選んでいる || 始まりが 0 でない` の組み合わせ。</summary>
    [Fact]
    public void 選択を外す()
    {
        CutPageViewModel vm = CreateLoaded();
        int notified = 0;
        vm.PropertyChanged += (_, e) => notified += e.PropertyName == nameof(CutPageViewModel.HasSelection) ? 1 : 0;

        vm.ClearSelection();                // (偽,偽) 何もしない
        Assert.Equal(0, notified);

        vm.Select(100, 200);
        notified = 0;
        vm.ClearSelection();                // (真,－) 外す
        Assert.Equal(1, notified);
        Assert.False(vm.HasSelection);

        vm.Select(300, 300);                // 幅 0 の選択（始まりだけ 300）
        notified = 0;
        vm.ClearSelection();                // (偽,真) 始まりを 0 に戻す
        Assert.Equal(1, notified);
        Assert.Equal(0, vm.SelectionStart);
    }

    [Theory]
    [InlineData(nameof(CutPageViewModel.KeepCommand), CutKind.KeepRange, "範囲だけ残す", false)]
    [InlineData(nameof(CutPageViewModel.DeleteCommand), CutKind.DeleteRange, "範囲を消して詰める", false)]
    [InlineData(nameof(CutPageViewModel.SilenceCommand), CutKind.SilenceRange, "範囲を無音にする", true)]
    [InlineData(nameof(CutPageViewModel.FadeInCommand), CutKind.FadeIn, "フェードイン", true)]
    [InlineData(nameof(CutPageViewModel.FadeOutCommand), CutKind.FadeOut, "フェードアウト", true)]
    public void 範囲の操作を足し_1手ずつ戻せる(string commandName, CutKind kind, string name, bool keepsSelection)
    {
        CutPageViewModel vm = CreateLoaded();
        AudioClip original = vm.Result!;
        vm.Select(Rate / 2, Rate);
        var command = (MusicSoftware.Core.ViewModels.RelayCommand)typeof(CutPageViewModel).GetProperty(commandName)!.GetValue(vm)!;
        command.Execute(null);

        CutOperation op = Assert.Single(vm.Operations);
        Assert.Equal(new CutOperation(kind, Rate / 2, Rate), op);
        Assert.NotSame(original, vm.Result);
        Assert.True(vm.HasPendingEdits);
        Assert.Equal(keepsSelection, vm.HasSelection);
        Assert.Equal(name, _history.UndoName);
        Assert.Contains(_status.Messages, m => m.StartsWith(name, StringComparison.Ordinal));

        _history.Undo();
        Assert.Empty(vm.Operations);
        Assert.Equal(original.FrameCount, vm.Result!.FrameCount);
        Assert.False(vm.HasPendingEdits);
        _history.Redo();
        Assert.Single(vm.Operations);
    }

    [Fact]
    public void 消すと長さが短くなり表示範囲も収める()
    {
        CutPageViewModel vm = CreateLoaded();
        vm.Select(0, Rate);
        vm.DeleteCommand.Execute(null);
        Assert.Equal(Rate, vm.Result!.FrameCount);
        Assert.Equal(Rate, vm.ViewEnd);
        Assert.Equal("0:01.00", vm.ResultDurationText);
    }

    [Fact]
    public void 拡大した表示範囲が残る長さに収まるならそのまま()
    {
        CutPageViewModel vm = CreateLoaded();
        vm.Zoom(0, 0.25);    // 0～0.5 秒を表示
        int end = vm.ViewEnd;
        vm.Select(Rate, Rate + 100);
        vm.DeleteCommand.Execute(null);
        Assert.Equal(end, vm.ViewEnd);
    }

    [Fact]
    public void 音量をそろえる_範囲ありと全体()
    {
        CutPageViewModel vm = CreateLoaded();
        vm.NormalizeCommand.Execute(null);
        Assert.Equal(new CutOperation(CutKind.Normalize, 0, Rate * 2), vm.Operations[^1]);
        Assert.Equal("音量をそろえる", _history.UndoName);

        vm.Select(10, 20);
        vm.NormalizeCommand.Execute(null);   // すでに -1 dB なので変わらない → 足さない
        Assert.Single(vm.Operations);
        Assert.Contains("「音量をそろえる」で変わる所がありませんでした", _status.Messages);
    }

    [Fact]
    public void 前後の無音を切る_三通り()
    {
        CutPageViewModel vm = CreateLoaded(SilenceToneSilence());
        vm.TrimSilenceCommand.Execute(null);
        Assert.Equal(CutKind.KeepRange, Assert.Single(vm.Operations).Kind);
        Assert.Equal("前後の無音を切る", _history.UndoName);
        Assert.Equal(Rate + Rate / 10, vm.Result!.FrameCount);

        vm.TrimSilenceCommand.Execute(null);   // もう切る所がない
        Assert.Single(vm.Operations);
        Assert.Contains("前後に切る無音はありませんでした", _status.Messages);

        CutPageViewModel silent = CreateLoaded(AudioClip.Silence(Rate));
        silent.TrimSilenceCommand.Execute(null);
        Assert.Empty(silent.Operations);
        Assert.Contains("全体が無音のため、切りませんでした", _status.Messages);
    }

    [Fact]
    public void すべて元に戻すも1手()
    {
        CutPageViewModel vm = CreateLoaded();
        vm.Select(0, 100);
        vm.KeepCommand.Execute(null);
        Assert.True(vm.ResetAllCommand.CanExecute(null));
        vm.ResetAllCommand.Execute(null);
        Assert.Empty(vm.Operations);
        Assert.Same(vm.Clip, vm.Result);
        Assert.Equal("切り貼りをすべて元に戻す", _history.UndoName);
        _history.Undo();
        Assert.Single(vm.Operations);
    }

    [Fact]
    public void 確定用の処理は操作の写しで作る()
    {
        CutPageViewModel vm = CreateLoaded();
        vm.Select(0, Rate);
        vm.DeleteCommand.Execute(null);
        Func<AudioClip, AudioClip> render = vm.CreateRenderer();
        vm.ResetAllCommand.Execute(null);   // 後から変えても写しは変わらない
        Assert.Equal(Rate, render(vm.Clip!).FrameCount);
    }

    [Fact]
    public void 写しに戻す_音を閉じた写し_ちがうもの()
    {
        CutPageViewModel vm = CreateLoaded();
        object empty = new CutPageViewModel(_status).CaptureSnapshot();
        vm.Select(0, Rate);
        vm.DeleteCommand.Execute(null);
        object snapshot = vm.CaptureSnapshot();
        vm.ResetAllCommand.Execute(null);

        vm.RestoreSnapshot(snapshot);
        Assert.Single(vm.Operations);
        Assert.Equal(Rate, vm.Result!.FrameCount);

        vm.RestoreSnapshot("ちがう");
        Assert.Single(vm.Operations);

        vm.RestoreSnapshot(empty);
        Assert.False(vm.HasClip);
        Assert.Null(vm.Result);
        Assert.Equal(0, vm.ViewEnd);
    }

    [Fact]
    public void 閉じると空()
    {
        CutPageViewModel vm = CreateLoaded();
        vm.Load(null);
        Assert.Null(vm.Result);
        Assert.Equal(0, vm.ViewEnd);
    }

    [Fact]
    public void 拡大縮小と移動()
    {
        CutPageViewModel vm = CreateLoaded();
        vm.Zoom(Rate, 0);                     // 倍率 0 は何もしない
        Assert.Equal(Rate * 2, vm.ViewEnd);
        vm.Zoom(Rate, 0.5);                   // 真ん中で半分に
        Assert.Equal(Rate / 2, vm.ViewStart);
        Assert.Equal(Rate * 3 / 2, vm.ViewEnd);
        vm.Pan(Rate * 10);                    // 端で止まる
        Assert.Equal(Rate * 2, vm.ViewEnd);
        vm.Zoom(0, 0.0001);                   // 最小の幅
        Assert.Equal(CutPageViewModel.MinViewFrames, vm.ViewEnd - vm.ViewStart);
        vm.Zoom(0, 100);                      // 全体より広くはしない
        Assert.Equal(Rate * 2, vm.ViewEnd - vm.ViewStart);
        vm.Zoom(Rate, 0.5);
        vm.ShowAllCommand.Execute(null);
        Assert.Equal(0, vm.ViewStart);
        Assert.Equal(Rate * 2, vm.ViewEnd);

        CutPageViewModel empty = CreateLoaded(AudioClip.Silence(0));
        empty.Zoom(0, 0.5);
        empty.Pan(10);
        Assert.Equal(0, empty.ViewEnd);
    }

    [Fact]
    public void 写しの比べ方()
    {
        AudioClip clip = TestClips.Constant(10, 0.1f);
        var a = new CutState(clip, new[] { new CutOperation(CutKind.KeepRange, 0, 5) });
        Assert.True(a.Equals(a with { Operations = new[] { new CutOperation(CutKind.KeepRange, 0, 5) } }));
        Assert.Equal(a.GetHashCode(), (a with { Operations = a.Operations.ToArray() }).GetHashCode());
        Assert.False(a.Equals(null));
        Assert.False(a.Equals(a with { Clip = null }));
        Assert.False(a.Equals(a with { Operations = new[] { new CutOperation(CutKind.KeepRange, 0, 6) } }));
    }
}
