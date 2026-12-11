using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Recording;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>
/// RecorderViewModel のキー操作（Issue #122）のテスト。命令・判定条件・条件・複数条件網羅
/// （MCC 表は「キー割り当て_テスト仕様書.md」3.10）。
/// </summary>
public class ViewModelKeyTests : ViewModelTestBase
{
    private static KeyInput Down(string key, bool ctrl = false, bool alt = false, bool shift = false) => new(key, true, false, ctrl, shift, alt);

    private static KeyInput Repeat(string key) => new(key, true, true, false, false, false);

    private static KeyInput Up(string key) => new(key, false, false, false, false, false);

    /// <summary>短いループ（カウントインなし）にして、テイク録音を表示する。</summary>
    private RecorderViewModel CreateTakeMode()
    {
        RecorderViewModel vm = Create();
        vm.IsTakeMode = true;
        vm.TakeComp.Bpm = 240;
        vm.TakeComp.BeatsPerBar = 2;
        vm.TakeComp.Bars = 1;
        vm.TakeComp.CountInBars = 0;
        return vm;
    }

    // ── 入口の判定（null／修飾キー／対象外のキー／押した・離した・繰り返し） ──

    [Fact]
    public void キー_nullは例外()
    {
        using RecorderViewModel vm = Create();
        Assert.Throws<ArgumentNullException>(() => vm.HandleKey(null!));
    }

    // 条件 Ctrl || Alt：(真,偽)(偽,真)(真,真) はシェルへ残す、(偽,偽) は処理する
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void キー_CtrlかAlt付きは処理しない(bool ctrl, bool alt)
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Assert.False(vm.HandleKey(Down("R", ctrl, alt)));
        Assert.Equal(RecordingState.Stopped, vm.State);
    }

    [Fact]
    public void キー_Shift付きは処理する()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Assert.True(vm.HandleKey(Down("R", shift: true)));
        Assert.Equal(RecordingState.Recording, vm.State);
    }

    [Theory]
    [InlineData("Q")]
    [InlineData("A")]
    [InlineData("Return")]
    public void キー_対象外のキーは処理しない(string key)
    {
        using RecorderViewModel vm = Create();
        Assert.False(vm.HandleKey(Down(key)));
        Assert.False(vm.HandleKey(Up(key)));
    }

    // 条件 IsDown && !IsRepeat：(真,偽) だけ動かす。(真,真)・(偽,偽) は処理済みとして返すが動かさない
    [Theory]
    [InlineData("R")]
    [InlineData("Space")]
    [InlineData("T")]
    public void キー_離したときと繰り返しは動かさずに処理済み(string key)
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        bool tuner = vm.TunerEnabled;
        Assert.True(vm.HandleKey(Up(key)));
        Assert.True(vm.HandleKey(Repeat(key)));
        Assert.Equal(RecordingState.Stopped, vm.State);
        Assert.Equal(tuner, vm.TunerEnabled);
        Assert.Empty(Env.Status.Messages);
    }

    // ── R：録音開始／停止 ──

    [Fact]
    public async Task R_停止中は録音を始め_もう一度で停止して保存()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Assert.True(vm.HandleKey(Down("R")));
        Assert.Equal(RecordingState.Recording, vm.State);
        Assert.True(vm.HandleKey(Down("R")));
        await WaitUntil(() => vm.State == RecordingState.Stopped && vm.Recordings.Count == 1);
    }

    [Fact]
    public async Task R_一時停止中も停止して保存()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        vm.PauseCommand.Execute(null);
        Assert.True(vm.HandleKey(Down("R")));
        await WaitUntil(() => vm.State == RecordingState.Stopped && vm.Recordings.Count == 1);
    }

    [Fact]
    public async Task R_テイク録音の画面ではループ録音を始め_もう一度で止める()
    {
        using RecorderViewModel vm = CreateTakeMode();
        Assert.True(vm.HandleKey(Down("R")));
        Assert.True(vm.TakeComp.IsLoopRecording);
        Assert.Equal(RecordingState.Stopped, vm.State);   // 普通の録音は始めない
        Assert.True(vm.HandleKey(Down("R")));
        await WaitUntil(() => !vm.TakeComp.IsLoopRecording);
    }

    [Fact]
    public async Task R_ループ録音中は表示を切り替えていてもループ録音を止める()
    {
        using RecorderViewModel vm = CreateTakeMode();
        vm.TakeComp.StartCommand.Execute(null);
        vm.IsTakeMode = false;
        Assert.True(vm.HandleKey(Down("R")));
        await WaitUntil(() => !vm.TakeComp.IsLoopRecording);
        Assert.Equal(RecordingState.Stopped, vm.State);
    }

    [Fact]
    public async Task R_テイク録音の画面で始められないときは知らせる()
    {
        string wav = MakeWav("a.wav");
        using RecorderViewModel vm = CreateTakeMode();
        Env.Dialogs.OpenResult = new[] { wav };
        Env.Dialogs.SaveResult = Env.Temp.File("out.wav");
        Env.Dispatcher.Hold = true;
        Task running = vm.ApplyEffectsToFileAsync();
        Assert.True(vm.IsProcessing);
        Assert.True(vm.HandleKey(Down("R")));
        Assert.False(vm.TakeComp.IsLoopRecording);
        Assert.Equal("今はループ録音を始められません。", Env.Status.Messages[^1]);
        await running;
    }

    // ── Space：一時停止／再開 ──

    [Fact]
    public async Task Space_録音中は一時停止_一時停止中は再開()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        Assert.True(vm.HandleKey(Down("Space")));
        Assert.Equal(RecordingState.Paused, vm.State);
        Assert.True(vm.HandleKey(Down("Space")));
        Assert.Equal(RecordingState.Recording, vm.State);
        Assert.Contains("再開", Env.Status.Messages[^1]);
        await vm.StopRecordingAsync();
    }

    [Fact]
    public void Space_停止中は何もしないが処理済み()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Assert.True(vm.HandleKey(Down("Space")));
        Assert.Equal(RecordingState.Stopped, vm.State);
        Assert.Empty(Env.Status.Messages);
    }

    // ── T：チューナー ──

    [Fact]
    public void T_チューナーのオンとオフを切り替えて知らせる()
    {
        using RecorderViewModel vm = Create();
        Assert.True(vm.TunerEnabled);
        Assert.True(vm.HandleKey(Down("T")));
        Assert.False(vm.TunerEnabled);
        Assert.Equal("チューナーをオフにしました。", Env.Status.Messages[^1]);
        Assert.True(vm.HandleKey(Down("T")));
        Assert.True(vm.TunerEnabled);
        Assert.Equal("チューナーをオンにしました。", Env.Status.Messages[^1]);
    }
}
