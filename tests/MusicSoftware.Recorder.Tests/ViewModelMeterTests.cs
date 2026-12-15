using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Recording;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>録音画面のメーター（ピーク保持・音割れの印・入力の判定・録音一覧の「割れ」、Issue #169）のテスト。docs/tests/録音_テスト仕様書.md 3.x。</summary>
public class ViewModelMeterTests : ViewModelTestBase
{
    /// <summary>ステレオで同じ値が続くサンプル（48000Hz、秒数分）。</summary>
    private static float[] Constant(float value, double seconds, float? right = null)
    {
        int frames = (int)(48000 * seconds);
        var s = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            s[f * 2] = value;
            s[f * 2 + 1] = right ?? value;
        }

        return s;
    }

    [Fact]
    public void はじめは線も印も判定もない()
    {
        using RecorderViewModel vm = Create();
        Assert.Equal(0, vm.LeftPeakLevel);
        Assert.Equal(0, vm.RightPeakLevel);
        Assert.False(vm.LeftClipped);
        Assert.False(vm.RightClipped);
        Assert.Equal("", vm.InputCheckText);
        Assert.Equal(InputLevelVerdict.Checking, vm.InputCheckVerdict);
    }

    [Fact]
    public void ピークを保持して表示に最大を出す()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(Constant(0.5f, 0.1));
        Env.Input.Raise(Constant(0.1f, 0.1));
        Assert.Equal(LevelMeterRatio(0.5f), vm.LeftPeakLevel, 3);
        Assert.True(vm.LeftLevel < vm.LeftPeakLevel);
        Assert.Equal("L -20 dB（最大 -6） / R -20 dB（最大 -6）", vm.LevelText);
    }

    private static double LevelMeterRatio(float amplitude) =>
        Audio.Dsp.LevelMeter.ToRatio(Audio.Dsp.LevelMeter.ToDb(amplitude));

    [Fact]
    public void 左だけ割れたら左だけ印が点き_ステータスに一度だけ知らせる()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Env.Input.Raise(Constant(1.0f, 0.1, right: 0.5f));
        Assert.True(vm.LeftClipped);
        Assert.False(vm.RightClipped);
        Assert.Contains(nameof(vm.LeftClipped), changed);
        Assert.DoesNotContain(nameof(vm.RightClipped), changed);
        Assert.Equal(RecorderViewModel.ClipWarningText, Env.Status.Messages[^1]);

        int count = Env.Status.Messages.Count;
        Env.Input.Raise(Constant(1.0f, 0.1, right: 0.5f));   // 点いたままなら知らせない
        Assert.Equal(count, Env.Status.Messages.Count);
    }

    [Fact]
    public void 右だけ割れたら右だけ印が点く()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(Constant(0.5f, 0.1, right: 1.0f));
        Assert.False(vm.LeftClipped);
        Assert.True(vm.RightClipped);
    }

    [Fact]
    public void 印はfalseを入れると消え_trueは入れても変わらない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.LeftClipped = true;     // 点いていないときに true を入れても点かない
        Assert.False(vm.LeftClipped);
        Env.Input.Raise(Constant(1.0f, 0.1));
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.LeftClipped = false;
        vm.RightClipped = false;
        Assert.False(vm.LeftClipped);
        Assert.False(vm.RightClipped);
        Assert.Equal(new[] { nameof(vm.LeftClipped), nameof(vm.RightClipped) }, changed);
        vm.LeftClipped = false;    // 消えているときは知らせない
        Assert.Equal(2, changed.Count);
    }

    [Fact]
    public void 入力を止めたらピークは消え_印は残る()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(Constant(1.0f, 0.1));
        vm.Deactivate();
        Assert.Equal(0, vm.LeftPeakLevel);
        Assert.Equal(0, vm.RightPeakLevel);
        Assert.True(vm.LeftClipped);
        Assert.Equal("", vm.InputCheckText);
    }

    // ── 入力の判定：停止中だけ（録音中・一時停止中は出さない） ──

    [Fact]
    public void 停止中は入力を3秒見て判定を出す()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(Constant(0.5f, 1.0));
        Assert.Contains("確認中", vm.InputCheckText);
        Env.Input.Raise(Constant(0.5f, 2.0));
        Assert.Equal(InputLevelVerdict.Good, vm.InputCheckVerdict);
        Assert.Contains("ちょうどよい", vm.InputCheckText);
    }

    [Fact]
    public void 録音中は判定を出さず_止めたら確認し直す()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(Constant(0.5f, 3.0));
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(Constant(0.5f, 0.1));
        Assert.Equal("", vm.InputCheckText);
        Assert.Equal(InputLevelVerdict.Checking, vm.InputCheckVerdict);
        vm.PauseCommand.Execute(null);
        Env.Input.Raise(Constant(0.5f, 0.1));
        Assert.Equal("", vm.InputCheckText);
    }

    [Fact]
    public void ループ録音中は判定を出さない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.IsTakeMode = true;
        vm.TakeComp.StartCommand.Execute(null);
        Assert.True(vm.TakeComp.IsLoopRecording);
        Env.Input.Raise(Constant(0.5f, 3.0));
        Assert.Equal("", vm.InputCheckText);
    }

    // ── 録音一覧の「割れあり」 ──

    [Fact]
    public async Task 録音中に割れたら一覧に印が付き_保存の文で知らせる_設定に残る()
    {
        using (RecorderViewModel vm = Create())
        {
            vm.Activate();
            vm.RecordCommand.Execute(null);
            Env.Input.Raise(Constant(1.0f, 0.2));
            Env.Input.Raise(Constant(0.1f, 0.2));
            await vm.StopRecordingAsync();
            Assert.True(vm.SelectedRecording!.HasClip);
            Assert.Equal("割れあり", vm.SelectedRecording.ClipText);
            Assert.Contains("音が割れたところがあります", Env.Status.Messages[^1]);
        }

        // 作り直しても（次の起動でも）印が残る
        using RecorderViewModel again = Create();
        again.RefreshRecordings();
        Assert.True(Assert.Single(again.Recordings).HasClip);
        Assert.Single(Env.Settings.Load<RecorderSettings>(ModeIds.Recorder).ClippedRecordings!);
    }

    [Fact]
    public async Task 録音前に割れて印が点いたままでも_録音中に割れなければ一覧に印は付かない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(Constant(1.0f, 0.1));
        Assert.True(vm.LeftClipped);
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(Constant(0.5f, 0.2));
        await vm.StopRecordingAsync();
        Assert.False(vm.SelectedRecording!.HasClip);
        Assert.Equal("", vm.SelectedRecording.ClipText);
        Assert.DoesNotContain("音が割れた", Env.Status.Messages[^1]);
    }

    [Fact]
    public async Task 印が点いたままで録音中にまた割れたら一覧に印が付く()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(Constant(1.0f, 0.1));   // 録音前に印が点く（新しく点かない場合の確認）
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(Constant(1.0f, 0.2));
        await vm.StopRecordingAsync();
        Assert.True(vm.SelectedRecording!.HasClip);
    }

    [Fact]
    public async Task 一時停止中の割れは数えない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(Constant(0.5f, 0.2));
        vm.PauseCommand.Execute(null);
        Env.Input.Raise(Constant(1.0f, 0.2));
        await vm.StopRecordingAsync();
        Assert.False(vm.SelectedRecording!.HasClip);
    }

    [Fact]
    public async Task 名前を変えたら印も付け替え_削除したら外す()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(Constant(1.0f, 0.2));
        await vm.StopRecordingAsync();

        vm.RenameText = "ギター";
        vm.RenameRecordingCommand.Execute(null);
        Assert.Equal("ギター.wav", vm.SelectedRecording!.FileName);
        Assert.True(vm.SelectedRecording.HasClip);

        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeleteRecordingCommand.Execute(null);
        Assert.Empty(Env.Settings.Load<RecorderSettings>(ModeIds.Recorder).ClippedRecordings!);
    }

    [Fact]
    public void 印のない録音の名前変更と削除では設定を保存しない()
    {
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.RefreshRecordings();
        Select(vm, "a.wav");
        vm.RenameText = "b";
        vm.RenameRecordingCommand.Execute(null);   // 印の記録が null
        Assert.False(Env.Settings.Sections.ContainsKey(ModeIds.Recorder));

        Env.Settings.Save(ModeIds.Recorder, new RecorderSettings { ClippedRecordings = new List<string> { "別の録音.wav" } });
        using RecorderViewModel vm2 = Create();
        vm2.RefreshRecordings();
        Select(vm2, "b.wav");
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm2.DeleteRecordingCommand.Execute(null);  // 記録はあるが、この録音は入っていない
        Assert.Equal(new[] { "別の録音.wav" }, Env.Settings.Load<RecorderSettings>(ModeIds.Recorder).ClippedRecordings!);
    }

    [Fact]
    public async Task 印の記録は上限を超えたら古いものから忘れる_同じパスは重ねない()
    {
        var old = Enumerable.Range(0, RecorderViewModel.MaxClipMarks).Select(i => $"古い{i}.wav").ToList();
        Env.Settings.Save(ModeIds.Recorder, new RecorderSettings { ClippedRecordings = old });
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(Constant(1.0f, 0.2));
        await vm.StopRecordingAsync();
        List<string> list = Env.Settings.Load<RecorderSettings>(ModeIds.Recorder).ClippedRecordings!;
        Assert.Equal(RecorderViewModel.MaxClipMarks, list.Count);
        Assert.Equal("古い1.wav", list[0]);
        Assert.EndsWith(".wav", list[^1]);
        Assert.DoesNotContain("古い0.wav", list);
    }
}
