using MusicSoftware.Core.DataStorage;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>録音・テイク録音の空き容量の確認と見張り（Issue #183、データと容量テスト仕様書 3.12）。</summary>
public class ViewModelFreeSpaceTests : ViewModelTestBase
{
    private const long MB = FreeSpaceCheck.MB;

    /// <summary>1周のフレーム数（48kHz、240BPM、2拍子1小節）</summary>
    private const int Loop = 24000;

    private static float[] Silence(double seconds, int channels = 2) => new float[(int)(48000 * seconds) * channels];

    // ── 通常の録音 ──

    [Fact]
    public void 録音_足りないおそれがあり_いいえなら始めない()
    {
        Env.FreeSpace.Free = 100 * MB;   // 10 分（48kHz・16bit・ステレオで約 110 MB）＋残す 200 MB より少ない
        using RecorderViewModel vm = Create();

        vm.RecordCommand.Execute(null);

        Assert.False(vm.IsRecording);
        string message = Assert.Single(Env.Dialogs.Confirms);
        Assert.Contains("録音（10 分）に使う量（目安）：109.9 MB", message);
        Assert.Contains("空き容量：100.0 MB", message);
        Assert.Equal(Env.RecordingFolder, Env.FreeSpace.Paths[0]);
        Assert.False(vm.IsInputRunning);   // 画面を出していないので、開いた入力は閉じる
        Assert.Empty(Directory.Exists(Env.RecordingFolder) ? Directory.GetFiles(Env.RecordingFolder) : Array.Empty<string>());
    }

    [Fact]
    public async Task 録音_足りないおそれがあっても_はいなら始める()
    {
        Env.FreeSpace.Free = 100 * MB;
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        using RecorderViewModel vm = Create();

        vm.RecordCommand.Execute(null);

        Assert.True(vm.IsRecording);
        await vm.StopRecordingAsync();
    }

    [Fact]
    public async Task 録音_足りるときは尋ねない()
    {
        Env.FreeSpace.Free = 10_000 * MB;
        using RecorderViewModel vm = Create();

        vm.RecordCommand.Execute(null);

        Assert.True(vm.IsRecording);
        Assert.Empty(Env.Dialogs.Confirms);
        await vm.StopRecordingAsync();
    }

    [Fact]
    public async Task 録音中_少なくなったら1回知らせ_ほとんど無くなったら止めて保存する()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);   // 空きが分からないので尋ねない
        Assert.Empty(Env.Dialogs.Confirms);

        Env.FreeSpace.Free = 150 * MB;    // 止める 100 MB ＋ 5 分（約 55 MB）以下
        Env.Input.Raise(Silence(2));
        Assert.Contains(Env.Status.Messages, m => m.Contains("空き容量が少なくなりました（録音はあと約 4 分で止まります）"));

        int count = Env.Status.Messages.Count;
        Env.Input.Raise(Silence(2));       // 前に調べてから 5 秒たっていない
        Assert.True(vm.IsRecording);

        Env.FreeSpace.Free = 50 * MB;
        Env.Input.Raise(Silence(4));       // 前から 6 秒 → 調べて止める
        await WaitUntil(() => Env.Dialogs.Errors.Count > 0);
        Assert.False(vm.IsRecording);
        (string title, string message) = Assert.Single(Env.Dialogs.Errors);
        Assert.Equal("録音", title);
        Assert.Contains("録音を止めて、そこまでを保存しました", message);
        Assert.Single(vm.Recordings);
        Assert.DoesNotContain(Env.Status.Messages.Skip(count), m => m.Contains("空き容量が少なく"));
    }

    [Fact]
    public async Task 録音中_空きが分からなければ何もしない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);

        Env.Input.Raise(Silence(6));
        Env.Input.Raise(Silence(6));

        Assert.True(vm.IsRecording);
        Assert.DoesNotContain(Env.Status.Messages, m => m.Contains("空き容量"));
        await vm.StopRecordingAsync();
        Assert.Empty(Env.Dialogs.Errors);
    }

    [Fact]
    public async Task 録音を止めたあとは見張らない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        await vm.StopRecordingAsync();
        int asked = Env.FreeSpace.Paths.Count;

        Env.FreeSpace.Free = 1;
        Env.Input.Raise(Silence(6));

        Assert.Equal(asked, Env.FreeSpace.Paths.Count);
        Assert.Empty(Env.Dialogs.Errors);
    }

    // ── テイク録音（ループ録音） ──

    private RecorderViewModel CreateTake()
    {
        RecorderViewModel vm = Create();
        vm.IsTakeMode = true;
        TakeCompViewModel t = vm.TakeComp;
        t.Bpm = 240;
        t.BeatsPerBar = 2;
        t.Bars = 1;
        t.CountInBars = 0;
        t.AutoLatency = false;
        return vm;
    }

    [Fact]
    public void テイク録音_足りないおそれがあり_いいえなら始めない()
    {
        Env.FreeSpace.Free = 1 * MB;
        using RecorderViewModel vm = CreateTake();

        vm.TakeComp.StartCommand.Execute(null);

        Assert.False(vm.TakeComp.IsLoopRecording);
        string message = Assert.Single(Env.Dialogs.Confirms);
        Assert.Contains("ループ録音（テイク 12 本）に使う量（目安）：1.1 MB", message);   // 0.5 秒 × 12 本 × 192000 バイト
        Assert.EndsWith("テイク", Env.FreeSpace.Paths[0]);
        Assert.False(vm.IsInputRunning);
    }

    [Fact]
    public async Task テイク録音_足りるときは尋ねない()
    {
        Env.FreeSpace.Free = 10_000 * MB;
        using RecorderViewModel vm = CreateTake();

        vm.TakeComp.StartCommand.Execute(null);

        Assert.True(vm.TakeComp.IsLoopRecording);
        Assert.Empty(Env.Dialogs.Confirms);
        await vm.TakeComp.StopLoopRecordingAsync();
    }

    [Fact]
    public async Task テイク録音中_少なくなったら知らせ_ほとんど無くなったら止めて保存する()
    {
        using RecorderViewModel vm = CreateTake();
        TakeCompViewModel t = vm.TakeComp;
        t.StartCommand.Execute(null);

        Env.FreeSpace.Free = 150 * MB;
        t.OnInput(new float[Loop * 2]);
        t.Tick();
        Assert.Contains(Env.Status.Messages, m => m.Contains("ループ録音はあと約"));
        Assert.True(t.IsLoopRecording);

        Env.FreeSpace.Free = 50 * MB;
        t.OnInput(new float[Loop * 2 * 10]);   // 5 秒ぶん → 調べて止める
        t.Tick();
        await WaitUntil(() => Env.Dialogs.Errors.Count > 0);
        Assert.False(t.IsLoopRecording);
        (string title, string message) = Assert.Single(Env.Dialogs.Errors);
        Assert.Equal("テイク録音", title);
        Assert.Contains("ループ録音を止めて", message);
    }

    [Fact]
    public async Task テイク録音中_十分あれば録音を続ける()
    {
        Env.FreeSpace.Free = 10_000 * MB;
        using RecorderViewModel vm = CreateTake();
        TakeCompViewModel t = vm.TakeComp;
        t.StartCommand.Execute(null);

        t.OnInput(new float[Loop * 2]);
        t.Tick();

        Assert.True(t.IsLoopRecording);
        Assert.Contains("録音中", t.StatusText);
        await t.StopLoopRecordingAsync();
    }
}
