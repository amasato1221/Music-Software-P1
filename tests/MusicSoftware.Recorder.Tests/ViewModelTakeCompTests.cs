using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Comping;
using MusicSoftware.Recorder.Recording;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>TakeCompViewModel（テイク録音・コンピング）と、録音画面との連携のテスト。</summary>
public class ViewModelTakeCompTests : ViewModelTestBase
{
    /// <summary>1周のフレーム数（48kHz、240BPM、2拍子1小節）</summary>
    private const int Loop = 24000;

    /// <summary>1拍のフレーム数</summary>
    private const int Beat = 12000;

    private static float[] Constant(int frames, float value, int channels = 2) => Enumerable.Repeat(value, frames * channels).ToArray();

    /// <summary>短いループ（カウントインなし）にして、テイク録音を表示する。</summary>
    private RecorderViewModel CreateFast(int countIn = 0)
    {
        RecorderViewModel vm = Create();
        vm.IsTakeMode = true;
        TakeCompViewModel t = vm.TakeComp;
        t.Bpm = 240;
        t.BeatsPerBar = 2;
        t.Bars = 1;
        t.CountInBars = countIn;

        // フレーム数ちょうどで分ける確認のため、自動の遅れ補正（偽の出力は 10ms）は切る
        t.AutoLatency = false;
        return vm;
    }

    /// <summary>値 0.1, 0.2, … のテイクを takes 本録音して止める。</summary>
    private static async Task RecordTakes(RecorderViewModel vm, int takes)
    {
        vm.TakeComp.StartCommand.Execute(null);
        for (int i = 1; i <= takes; i++)
        {
            vm.TakeComp.OnInput(Constant(Loop, i / 10f));
        }

        await vm.TakeComp.StopLoopRecordingAsync();
    }

    // ── 作成と設定 ──

    [Fact]
    public void 作成_引数がnull_例外()
    {
        using RecorderViewModel vm = Create();
        var host = new FakeHost();
        Assert.Throws<ArgumentNullException>(() => new TakeCompViewModel(null!, Env.Platform, host));
        Assert.Throws<ArgumentNullException>(() => new TakeCompViewModel(Env.Context, null!, host));
        Assert.Throws<ArgumentNullException>(() => new TakeCompViewModel(Env.Context, Env.Platform, null!));
    }

    [Fact]
    public void 作成_初期状態()
    {
        using RecorderViewModel vm = Create();
        TakeCompViewModel t = vm.TakeComp;
        Assert.False(vm.IsTakeMode);
        Assert.Equal(120, t.Bpm);
        Assert.Equal(4, t.BeatsPerBar);
        Assert.Equal(4, t.Bars);
        Assert.Equal(1, t.CountInBars);
        Assert.Equal(0, t.LatencyMs);
        Assert.True(t.ClickEnabled);
        Assert.True(t.SnapToBeat);
        Assert.Equal("4拍子 4小節 = 8.0秒", t.LoopInfoText);
        Assert.Equal("なし", t.BackingName);
        Assert.Equal("停止中", t.StatusText);
        Assert.True(t.CanEditSettings);
        Assert.False(t.IsLoopRecording);
        Assert.False(t.HasFolder);
        Assert.Equal("", t.CurrentFolderName);
        Assert.Null(t.CurrentFolderPath);
        Assert.Equal(0, t.LengthFrames);
        Assert.Equal(0, t.BeatFrames);
        Assert.Equal(4, t.FolderBeatsPerBar);
        Assert.Equal(10, t.CrossfadeMs);
        t.CrossfadeMs = 30;                           // フォルダがないときは変わらない
        Assert.Equal(10, t.CrossfadeMs);
        Assert.Equal(-1, t.PreviewTake);
        Assert.False(t.IsPreviewing);
        Assert.Equal("", t.PreviewText);
        Assert.Equal(new[] { 2, 3, 4, 5, 6, 7 }, t.BeatsPerBarOptions);
        Assert.Equal(16, t.BarOptions.Count);
        Assert.Equal(new[] { 0, 1, 2 }, t.CountInOptions);
        Assert.Empty(t.Lanes);
        Assert.Empty(t.Segments);
        Assert.Empty(t.CompPeaks);
        Assert.True(t.StartCommand.CanExecute(null));
        Assert.False(t.StopCommand.CanExecute(null));
        Assert.True(t.ChooseBackingCommand.CanExecute(null));
        Assert.False(t.ClearBackingCommand.CanExecute(null));
        Assert.False(t.PlayCompCommand.CanExecute(null));
        Assert.False(t.ExportCommand.CanExecute(null));
        Assert.False(t.OpenFolderCommand.CanExecute(null));
        Assert.False(t.AssignCommand.CanExecute(new CompRangeRequest(1, 0, 1)));
        var lane = new TakeLaneViewModel(1, 10, new float[] { 0.5f });
        Assert.Equal("テイク 1", lane.Name);
        Assert.Equal(10, lane.Frames);
        Assert.Equal(new[] { 0.5f }, lane.Peaks);
        Assert.False(lane.IsUsed);
        Assert.False(t.UseWholeTakeCommand.CanExecute(lane));   // フォルダを開いていない
        Assert.True(t.PlayTakeCommand.CanExecute(lane));
        Assert.True(t.RefreshFoldersCommand.CanExecute(null));
    }

    [Fact]
    public void 設定_範囲に収める_変わったときだけ通知_長すぎる表示()
    {
        using RecorderViewModel vm = Create();
        TakeCompViewModel t = vm.TakeComp;
        var changed = new List<string?>();
        t.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        t.Bpm = 10;
        Assert.Equal(40, t.Bpm);
        Assert.Contains(nameof(t.LoopInfoText), changed);
        changed.Clear();
        t.Bpm = 40;
        Assert.Empty(changed);
        t.BeatsPerBar = 99;
        t.Bars = 99;
        t.CountInBars = 9;
        t.LatencyMs = -3;
        Assert.Equal(7, t.BeatsPerBar);
        Assert.Equal(16, t.Bars);
        Assert.Equal(2, t.CountInBars);
        Assert.Equal(0, t.LatencyMs);
        Assert.Equal("168.0秒：1周は120秒までにしてください", t.LoopInfoText);
        changed.Clear();
        t.ClickEnabled = true;
        t.SnapToBeat = true;
        Assert.Empty(changed);
        t.ClickEnabled = false;
        t.SnapToBeat = false;
        Assert.Equal(new[] { nameof(t.ClickEnabled), nameof(t.SnapToBeat) }, changed);
    }

    [Fact]
    public void 設定_保存して次回読み込む()
    {
        using (RecorderViewModel vm = Create())
        {
            vm.TakeComp.Bpm = 90;
            vm.TakeComp.LatencyMs = 25;
            vm.TakeComp.ClickEnabled = false;
            vm.SaveState();
        }

        Assert.True(Env.Settings.Sections.ContainsKey(TakeCompViewModel.SettingsSection));
        using RecorderViewModel again = Create();
        Assert.Equal(90, again.TakeComp.Bpm);
        Assert.Equal(25, again.TakeComp.LatencyMs);
        Assert.False(again.TakeComp.ClickEnabled);
    }

    [Fact]
    public void 伴奏_選ぶ_取り消し_なしにする()
    {
        using RecorderViewModel vm = Create();
        TakeCompViewModel t = vm.TakeComp;
        t.ChooseBackingCommand.Execute(null);          // 取り消し
        Assert.Equal("なし", t.BackingName);
        Env.Dialogs.OpenResult = new[] { Path.Combine("x", "伴奏.wav") };
        t.ChooseBackingCommand.Execute(null);
        Assert.Equal("伴奏.wav", t.BackingName);
        Assert.True(t.ClearBackingCommand.CanExecute(null));
        t.ClearBackingCommand.Execute(null);
        Assert.Equal("なし", t.BackingName);
        Assert.False(t.ClearBackingCommand.CanExecute(null));
    }

    // ── 遅れの自動補正（Issue #118） ──

    [Fact]
    public void 自動補正_初期はオン_同じ値では通知しない_変えると通知して保存する()
    {
        using (RecorderViewModel vm = Create())
        {
            TakeCompViewModel t = vm.TakeComp;
            Assert.True(t.AutoLatency);
            var changed = new List<string?>();
            t.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            t.AutoLatency = true;
            Assert.Empty(changed);
            t.AutoLatency = false;
            Assert.Equal(new[] { nameof(t.AutoLatency) }, changed);
            Assert.False(t.AutoLatency);
            vm.SaveState();
        }

        using RecorderViewModel again = Create();
        Assert.False(again.TakeComp.AutoLatency);
    }

    [Fact]
    public void 自動補正_出力の遅れと入力の遅れを足す()
    {
        using RecorderViewModel vm = Create();
        Assert.Equal(10, vm.TakeComp.AutoLatencyMs, 3);        // 偽の出力は 10ms、入力は 0
        Env.Input.Latency = TimeSpan.FromMilliseconds(15);
        Assert.Equal(25, vm.TakeComp.AutoLatencyMs, 3);
    }

    [Fact]
    public async Task 自動補正_オンなら出力と入力の遅れと手動調整の分を頭から捨てる()
    {
        using RecorderViewModel vm = CreateFast();
        TakeCompViewModel t = vm.TakeComp;
        t.AutoLatency = true;
        t.LatencyMs = 5;
        Env.Input.Latency = TimeSpan.FromMilliseconds(5);    // 出力 10ms ＋ 入力 5ms ＋ 手動 5ms ＝ 20ms ＝ 960 フレーム
        t.StartCommand.Execute(null);
        Assert.Contains("遅れ補正 20ms", Env.Status.Messages[^1]);
        t.OnInput(Constant(960, 0.9f));                       // 捨てる分
        t.OnInput(Constant(Loop, 0.1f));
        await t.StopLoopRecordingAsync();
        Assert.Single(t.Lanes);
        Assert.Equal(Loop, t.Lanes[0].Frames);
    }

    // ── ループ録音 ──

    [Fact]
    public async Task ループ録音_開始から停止まで_テイクフォルダを開く()
    {
        using RecorderViewModel vm = CreateFast(countIn: 1);
        TakeCompViewModel t = vm.TakeComp;
        t.StartCommand.Execute(null);
        Assert.True(t.IsLoopRecording);
        Assert.False(t.CanEditSettings);
        Assert.Equal("カウントイン 1-1", t.StatusText);
        Assert.True(Env.Output.Sources.ContainsKey("テイク録音のクリック"));
        Assert.False(vm.CanChangeFormat);
        Assert.False(vm.RecordCommand.CanExecute(null));
        Assert.False(vm.ChangeFolderCommand.CanExecute(null));
        Assert.False(t.StartCommand.CanExecute(null));
        Assert.True(t.StopCommand.CanExecute(null));
        Assert.False(t.ChooseBackingCommand.CanExecute(null));

        // 入力は録音画面から渡る
        Env.Input.Raise(Constant(Loop, 0f));             // カウントイン
        t.Tick();
        Assert.Equal("テイク 1 録音中（1小節 1拍）", t.StatusText);
        Env.Input.Raise(Constant(Loop, 0.1f));
        Env.Input.Raise(Constant(Loop + Beat, 0.2f));    // テイク2 と テイク3（1拍）
        t.Tick();
        Assert.Equal("テイク 3 録音中（1小節 2拍）", t.StatusText);

        // 止めている途中にもう一度止めても、2回目は何もしない
        Task first = t.StopLoopRecordingAsync();
        Task second = t.StopLoopRecordingAsync();
        await Task.WhenAll(first, second);
        Assert.False(t.IsLoopRecording);
        Assert.Equal("停止中", t.StatusText);
        Assert.False(Env.Output.Sources.ContainsKey("テイク録音のクリック"));
        Assert.True(vm.CanChangeFormat);
        Assert.True(vm.RecordCommand.CanExecute(null));
        Assert.False(Env.Input.IsRunning);               // 画面が表示されていないので入力を止める
        Assert.True(t.HasFolder);
        Assert.StartsWith("テイク_20261207_101500", t.CurrentFolderName);
        Assert.Equal(new[] { 1, 2, 3 }, t.Lanes.Select(l => l.Take));
        Assert.Equal("テイク 3", t.Lanes[2].Name);
        Assert.Equal(Beat, t.Lanes[2].Frames);
        Assert.Equal(Loop, t.LengthFrames);
        Assert.Equal(Beat, t.BeatFrames);
        Assert.Equal(2, t.FolderBeatsPerBar);
        Assert.Equal(new[] { new CompSegment(0, Loop, 3) }, t.Segments);   // 最初は最後のテイク
        Assert.True(t.Lanes[2].IsUsed);
        Assert.False(t.Lanes[0].IsUsed);
        Assert.Equal(TakeCompViewModel.PeakBins, t.CompPeaks.Length);
        Assert.Single(t.Folders);
        Assert.Same(t.Folders[0], t.SelectedFolder);
        Assert.Equal(3, t.Folders[0].TakeCount);
        Assert.Contains("テイクを3本保存しました", Env.Status.Messages[^1]);
        Assert.True(File.Exists(Path.Combine(t.CurrentFolderPath!, TakeFolder.InfoFileName)));

        await t.StopLoopRecordingAsync();                // 止まっていれば何もしない
        Assert.True(t.HasFolder);
    }

    [Fact]
    public async Task ループ録音_クリックOFF_カウントインなしならクリックを鳴らさない_ありならカウントインだけ()
    {
        using RecorderViewModel vm = CreateFast();
        TakeCompViewModel t = vm.TakeComp;
        t.ClickEnabled = false;
        t.StartCommand.Execute(null);
        Assert.Equal("テイク 1 録音中（1小節 1拍）", t.StatusText);
        Assert.False(Env.Output.Sources.ContainsKey("テイク録音のクリック"));
        await t.StopLoopRecordingAsync();

        t.CountInBars = 1;
        t.StartCommand.Execute(null);
        Assert.True(Env.Output.Sources.ContainsKey("テイク録音のクリック"));
        await t.StopLoopRecordingAsync();
    }

    [Fact]
    public async Task ループ録音_短すぎてテイクがない()
    {
        using RecorderViewModel vm = CreateFast();
        vm.TakeComp.StartCommand.Execute(null);
        vm.TakeComp.OnInput(Constant(100, 0.1f));
        await vm.TakeComp.StopLoopRecordingAsync();
        Assert.False(vm.TakeComp.HasFolder);
        Assert.Equal("テイクがありませんでした（録音が短すぎます）。", Env.Status.Messages[^1]);
    }

    [Fact]
    public void ループ録音_1周が長すぎると始めない()
    {
        using RecorderViewModel vm = Create();
        vm.TakeComp.Bpm = 40;
        vm.TakeComp.BeatsPerBar = 7;
        vm.TakeComp.Bars = 16;
        vm.TakeComp.StartCommand.Execute(null);
        Assert.False(vm.TakeComp.IsLoopRecording);
        Assert.Contains("長すぎます", Env.Dialogs.Errors.Single().Message);
    }

    [Fact]
    public void ループ録音_入力デバイスを開けないと始めない()
    {
        using RecorderViewModel vm = CreateFast();
        Env.Input.StartError = new InvalidOperationException("なし");
        vm.TakeComp.StartCommand.Execute(null);
        Assert.False(vm.TakeComp.IsLoopRecording);
        Assert.Contains("録音デバイスを開けませんでした", Env.Status.Messages[^1]);
    }

    [Fact]
    public void ループ録音_フォルダを作れないとエラー()
    {
        string file = Env.Temp.File("ファイル");
        File.WriteAllText(file, "x");
        Env.Settings.Save(ModeIds.Recorder, new RecorderSettings { RecordingFolder = file });
        using RecorderViewModel vm = CreateFast();
        vm.TakeComp.StartCommand.Execute(null);
        Assert.False(vm.TakeComp.IsLoopRecording);
        Assert.Contains("ループ録音を開始できませんでした", Env.Dialogs.Errors.Single().Message);
        Assert.False(Env.Input.IsRunning);
    }

    [Fact]
    public async Task ループ録音_通常の録音中は始められない_ループ録音中は通常の録音ができない()
    {
        using RecorderViewModel vm = CreateFast();
        vm.RecordCommand.Execute(null);
        Assert.False(vm.TakeComp.StartCommand.CanExecute(null));
        await vm.StopRecordingAsync();
        Assert.True(vm.TakeComp.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task ループ録音_ファイルの処理中は始められない()
    {
        string wav = MakeWav("a.wav");
        using RecorderViewModel vm = CreateFast();
        Env.Dialogs.OpenResult = new[] { wav };
        Env.Dialogs.SaveResult = Env.Temp.File("out.wav");
        Env.Dispatcher.Hold = true;
        Task running = vm.ApplyEffectsToFileAsync();
        Assert.True(vm.IsProcessing);
        Assert.False(vm.TakeComp.StartCommand.CanExecute(null));
        await running;
    }

    [Fact]
    public async Task ループ録音_音を出せなくても録音は続ける()
    {
        using RecorderViewModel vm = CreateFast(countIn: 1);
        Env.Output.AddError = new ArgumentException("形式");
        vm.TakeComp.StartCommand.Execute(null);
        Assert.True(vm.TakeComp.IsLoopRecording);
        Assert.Contains(Env.Logger.Messages, m => m.Contains("クリックを鳴らせませんでした"));
        await vm.TakeComp.StopLoopRecordingAsync();
    }

    [Fact]
    public async Task ループ録音_伴奏を流す()
    {
        string backing = MakeWav("伴奏.wav", 48000);
        using RecorderViewModel vm = CreateFast(countIn: 1);
        Env.Dialogs.OpenResult = new[] { backing };
        vm.TakeComp.ChooseBackingCommand.Execute(null);
        vm.TakeComp.StartCommand.Execute(null);
        Assert.True(vm.TakeComp.IsLoopRecording);
        Assert.True(Env.Output.Sources.ContainsKey("テイク録音の伴奏"));
        Assert.False(vm.TakeComp.ClearBackingCommand.CanExecute(null));   // 録音中は変えられない
        vm.TakeComp.OnInput(Constant(Beat, 0f));
        vm.TakeComp.Tick();
        Assert.Equal("カウントイン 1-2", vm.TakeComp.StatusText);
        await vm.TakeComp.StopLoopRecordingAsync();
        Assert.False(Env.Output.Sources.ContainsKey("テイク録音の伴奏"));
    }

    [Fact]
    public void ループ録音_伴奏を読めないと始めない()
    {
        using RecorderViewModel vm = CreateFast();
        Env.Dialogs.OpenResult = new[] { Env.Temp.File("ない.wav") };
        vm.TakeComp.ChooseBackingCommand.Execute(null);
        vm.TakeComp.StartCommand.Execute(null);
        Assert.False(vm.TakeComp.IsLoopRecording);
        Assert.Contains("伴奏ファイルを読み込めませんでした", Env.Dialogs.Errors.Single().Message);
    }

    [Fact]
    public async Task ループ録音_書き込みエラーは知らせて保存できたテイクを残す()
    {
        using RecorderViewModel vm = CreateFast();
        int created = 0;
        Env.Files.WrapStream = s => ++created >= 2 ? new LimitedStream(s, 100, new IOException("容量不足")) : s;
        await RecordTakes(vm, 3);
        Assert.Contains("テイクの保存中にエラーが起きました", Env.Dialogs.Errors.Single().Message);
        Assert.Single(vm.TakeComp.Lanes);
    }

    [Fact]
    public async Task ループ録音_選択情報を保存できないとエラー()
    {
        using RecorderViewModel vm = CreateFast();
        Env.Files.WriteError = new IOException("書けない");
        await RecordTakes(vm, 1);
        Assert.Contains("テイクフォルダを保存できませんでした", Env.Dialogs.Errors.Single().Message);
        Assert.False(vm.TakeComp.HasFolder);
        Assert.False(vm.TakeComp.IsLoopRecording);
    }

    [Fact]
    public async Task ループ録音_上限に達したら自動で止める()
    {
        using RecorderViewModel vm = CreateFast();
        TakeCompViewModel t = vm.TakeComp;
        t.StartCommand.Execute(null);
        t.OnInput(Constant(Loop * TakeRecorder.MaxTakes, 0.1f));
        await WaitUntil(() =>
        {
            t.Tick();
            return !t.IsLoopRecording;
        });
        // 停止の続きは別のスレッドで動くことがあるので、最後の知らせまで待ってから確かめる
        await WaitUntil(() => Env.Status.Messages[^1].Contains("上限"));
        Assert.Equal(TakeRecorder.MaxTakes, t.Lanes.Count);
    }

    [Fact]
    public async Task ループ録音_止めるときの想定外のエラーはメッセージで知らせる()
    {
        using RecorderViewModel vm = CreateFast();
        TakeCompViewModel t = vm.TakeComp;
        Env.Files.WriteError = new InvalidOperationException("想定外");
        t.StartCommand.Execute(null);
        t.OnInput(Constant(Loop * TakeRecorder.MaxTakes, 0.1f));
        await WaitUntil(() =>
        {
            t.Tick();
            return Env.Dialogs.Errors.Count > 0;
        });
        Assert.Contains("想定外のエラー", Env.Dialogs.Errors[0].Message);
        Assert.Contains(Env.Logger.Messages, m => m.Contains("テイク録音で想定外のエラー"));
        t.StopCommand.Execute(null);   // 止まっていれば何もしない
    }

    [Fact]
    public async Task ループ録音_デバイスが外れたら止めて保存する()
    {
        using RecorderViewModel vm = CreateFast();
        vm.TakeComp.StartCommand.Execute(null);
        vm.TakeComp.OnInput(Constant(Loop, 0.1f));
        await vm.HandleDeviceLostAsync(new IOException("外れた"));
        Assert.False(vm.TakeComp.IsLoopRecording);
        Assert.True(vm.TakeComp.HasFolder);
        Assert.Contains("ループ録音を止めて", Env.Dialogs.Errors.Single().Message);
    }

    [Fact]
    public async Task 終了_ループ録音中は確認する()
    {
        using RecorderViewModel vm = CreateFast();
        vm.TakeComp.StartCommand.Execute(null);
        vm.TakeComp.OnInput(Constant(Loop, 0.1f));
        Env.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await vm.CanCloseAsync());
        Assert.True(vm.TakeComp.IsLoopRecording);
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await vm.CanCloseAsync());
        Assert.False(vm.TakeComp.IsLoopRecording);
        Assert.True(vm.TakeComp.HasFolder);
    }

    [Fact]
    public void 終了_ループ録音中に破棄しても例外にならない()
    {
        RecorderViewModel vm = CreateFast();
        vm.TakeComp.StartCommand.Execute(null);
        vm.TakeComp.OnInput(Constant(Loop, 0.1f));
        vm.Dispose();
        vm.TakeComp.Dispose();   // 2回目は何もしない
        Assert.Empty(Env.Output.Sources);
    }

    // ── コンピング ──

    [Fact]
    public async Task コンピング_ドラッグした区間を拍にそろえて選ぶ_保存される()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 3);
        TakeCompViewModel t = vm.TakeComp;
        Assert.True(t.AssignCommand.CanExecute(new CompRangeRequest(1, 0, 0.5)));
        Assert.False(t.AssignCommand.CanExecute("違う"));
        t.AssignCommand.Execute(new CompRangeRequest(1, 0.45, 0.02));   // 逆向き → 0～0.5（拍の境目）
        Assert.Equal(new[] { new CompSegment(0, Beat, 1), new CompSegment(Beat, Loop, 3) }, t.Segments);
        Assert.True(t.Lanes[0].IsUsed);
        TakeFolder saved = new TakeFolderStore(Env.Files).Load(t.CurrentFolderPath!);
        Assert.Equal(t.Segments, saved.Comp);
    }

    [Fact]
    public async Task コンピング_クリックだけなら1拍_最後の拍でも収まる()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        TakeCompViewModel t = vm.TakeComp;
        t.Assign(new CompRangeRequest(1, 0.9, 0.9));
        Assert.Equal(new[] { new CompSegment(0, Beat, 2), new CompSegment(Beat, Loop, 1) }, t.Segments);
        t.Assign(new CompRangeRequest(1, 1.0, 1.0));   // 右端：最後の拍
        Assert.Equal(new[] { new CompSegment(0, Beat, 2), new CompSegment(Beat, Loop, 1) }, t.Segments);
        t.Assign(new CompRangeRequest(1, 0.1, 0.1));
        Assert.Equal(new[] { new CompSegment(0, Loop, 1) }, t.Segments);
    }

    [Fact]
    public async Task コンピング_拍にそろえないときはそのまま_長さ0は何もしない()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        TakeCompViewModel t = vm.TakeComp;
        t.SnapToBeat = false;
        t.Assign(new CompRangeRequest(1, 0.25, 0.75));
        Assert.Equal(new[] { new CompSegment(0, 6000, 2), new CompSegment(6000, 18000, 1), new CompSegment(18000, Loop, 2) }, t.Segments);
        t.Assign(new CompRangeRequest(2, 0.3, 0.3));
        Assert.Equal(3, t.Segments.Count);
    }

    [Fact]
    public async Task コンピング_無いテイクとnullは無視_フォルダがなければ何もしない()
    {
        using RecorderViewModel vm = CreateFast();
        vm.TakeComp.Assign(new CompRangeRequest(1, 0, 1));      // フォルダなし
        Assert.Throws<ArgumentNullException>(() => vm.TakeComp.Assign(null!));
        await RecordTakes(vm, 1);
        vm.TakeComp.Assign(new CompRangeRequest(9, 0, 1));
        Assert.Equal(new[] { new CompSegment(0, Loop, 1) }, vm.TakeComp.Segments);
    }

    [Fact]
    public async Task コンピング_テイクを全体に使う()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        TakeCompViewModel t = vm.TakeComp;
        Assert.False(t.UseWholeTakeCommand.CanExecute(null));
        t.UseWholeTakeCommand.Execute(t.Lanes[0]);
        Assert.Equal(new[] { new CompSegment(0, Loop, 1) }, t.Segments);
        t.UseWholeTakeCommand.Execute(t.Lanes[0]);              // 変化なし
        Assert.Equal(new[] { new CompSegment(0, Loop, 1) }, t.Segments);
    }

    [Fact]
    public async Task 試聴_出力先のスピーカーがなければメッセージを出して鳴らさない_試聴中の停止はできる()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        TakeCompViewModel t = vm.TakeComp;
        Env.Output.IsDeviceOpen = false;
        t.PlayCompCommand.Execute(null);
        Assert.False(t.IsPreviewing);
        Assert.False(Env.Output.Sources.ContainsKey("テイクの試聴"));
        Assert.Single(Env.Dialogs.Errors);

        // 鳴らしている途中で出力先が外れても、止める操作は確かめない
        Env.Output.IsDeviceOpen = true;
        t.PlayCompCommand.Execute(null);
        Env.Output.IsDeviceOpen = false;
        t.PlayCompCommand.Execute(null);
        Assert.False(t.IsPreviewing);
        Assert.Single(Env.Dialogs.Errors);
    }

    [Fact]
    public async Task 試聴_完成版とテイクを切り替える_位置が進む_選び直すと鳴らし直す()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        TakeCompViewModel t = vm.TakeComp;
        t.PlayCompCommand.Execute(null);
        Assert.Equal(0, t.PreviewTake);
        Assert.True(t.IsPreviewing);
        Assert.Equal("完成版を試聴中", t.PreviewText);
        NAudio.Wave.ISampleProvider source = Env.Output.Sources["テイクの試聴"];
        var buffer = new float[Loop];      // ステレオで半周
        source.Read(buffer);
        Assert.Equal(0.2f, buffer[0], 3);  // 完成版はテイク2
        t.Tick();
        Assert.Equal(0.5, t.PlayheadRatio, 3);

        Assert.False(t.PlayTakeCommand.CanExecute(null));
        t.PlayTakeCommand.Execute(t.Lanes[0]);
        Assert.Equal(1, t.PreviewTake);
        Assert.Equal("テイク 1 を試聴中", t.PreviewText);
        Env.Output.Sources["テイクの試聴"].Read(buffer);
        Assert.Equal(0.1f, buffer[0], 3);

        t.PlayCompCommand.Execute(null);
        t.UseWholeTakeCommand.Execute(t.Lanes[0]);             // 鳴らし直す
        Env.Output.Sources["テイクの試聴"].Read(buffer);
        Assert.Equal(0.1f, buffer[0], 3);
        Assert.Equal(0, t.PreviewTake);

        t.PlayCompCommand.Execute(null);                       // 停止
        Assert.Equal(-1, t.PreviewTake);
        Assert.False(Env.Output.Sources.ContainsKey("テイクの試聴"));
        Assert.Equal(0, t.PlayheadRatio);

        // ループ録音を始めると試聴は止まる。録音中は試聴・書き出し・開くができない
        t.PlayTakeCommand.Execute(t.Lanes[1]);
        Assert.NotNull(t.SelectedFolder);
        Assert.True(t.OpenFolderCommand.CanExecute(null));
        Assert.True(t.ExportCommand.CanExecute(null));
        t.StartCommand.Execute(null);
        Assert.False(t.IsPreviewing);
        Assert.False(t.PlayCompCommand.CanExecute(null));
        Assert.False(t.PlayTakeCommand.CanExecute(t.Lanes[0]));
        Assert.False(t.ExportCommand.CanExecute(null));
        Assert.False(t.OpenFolderCommand.CanExecute(null));
        Assert.True(t.UseWholeTakeCommand.CanExecute(t.Lanes[0]));   // 選び直しは録音中もできる
        await t.StopLoopRecordingAsync();
    }

    [Fact]
    public async Task 試聴_出せないときは知らせる()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 1);
        Env.Output.AddError = new InvalidOperationException("出せない");
        vm.TakeComp.PlayCompCommand.Execute(null);
        Assert.False(vm.TakeComp.IsPreviewing);
        Assert.Equal("試聴できませんでした。", Env.Status.Messages[^1]);
    }

    [Fact]
    public async Task つなぎ目_範囲に収めて保存し_試聴中なら鳴らし直す()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        TakeCompViewModel t = vm.TakeComp;
        t.PlayCompCommand.Execute(null);
        t.CrossfadeMs = 99;
        Assert.Equal(50, t.CrossfadeMs);
        t.CrossfadeMs = 50;                 // 変化なし
        Assert.Equal(50, new TakeFolderStore(Env.Files).Load(t.CurrentFolderPath!).CrossfadeMs);
        Assert.True(t.IsPreviewing);
    }

    [Fact]
    public async Task 選択の保存に失敗したら知らせる()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        Env.Files.WriteError = new UnauthorizedAccessException("拒否");
        vm.TakeComp.UseWholeTakeCommand.Execute(vm.TakeComp.Lanes[0]);
        Assert.Equal("テイクの選択を保存できませんでした。", Env.Status.Messages[^1]);
    }

    // ── 書き出し ──

    [Fact]
    public async Task 書き出し_完成版のWAVを録音一覧に追加して選ぶ_同名は連番()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        TakeCompViewModel t = vm.TakeComp;
        t.Assign(new CompRangeRequest(1, 0, 0.5));
        t.CrossfadeMs = 0;
        t.ExportCommand.Execute(null);
        string expected = Path.Combine(Env.RecordingFolder, "コンプ_" + t.CurrentFolderName + ".wav");
        Assert.True(File.Exists(expected));
        Assert.Equal(expected, vm.SelectedRecording!.FilePath);
        (float[] samples, NAudio.Wave.WaveFormat format) = TestAudio.ReadWav(expected);
        Assert.Equal(2, format.Channels);
        Assert.Equal(16, format.BitsPerSample);
        Assert.Equal(Loop * 2, samples.Length);
        Assert.Equal(0.1f, samples[0], 3);
        Assert.Equal(0.2f, samples[^1], 3);
        t.ExportCommand.Execute(null);
        Assert.True(File.Exists(Path.Combine(Env.RecordingFolder, "コンプ_" + t.CurrentFolderName + "_2.wav")));
        Assert.Contains("完成版を書き出しました", Env.Status.Messages[^1]);
        Assert.DoesNotContain(vm.Recordings, r => r.FilePath.Contains("take_"));   // テイクは一覧に出ない
    }

    [Fact]
    public async Task 書き出し_24ビットのまま_書けなければエラー()
    {
        Env.Settings.Save(ModeIds.Recorder, new RecorderSettings { BitDepth = 24, Channels = 1 });
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 1);
        vm.TakeComp.ExportCommand.Execute(null);
        Assert.Equal(24, TestAudio.ReadWav(vm.SelectedRecording!.FilePath).Format.BitsPerSample);
        Assert.Equal(1, TestAudio.ReadWav(vm.SelectedRecording!.FilePath).Format.Channels);
        Env.Files.CreateError = new IOException("書けない");
        vm.TakeComp.ExportCommand.Execute(null);
        Assert.Contains("完成版を書き出せませんでした", Env.Dialogs.Errors.Single().Message);
    }

    [Fact]
    public void 書き出し_ビット数が16_24以外なら16ビット()
    {
        using RecorderViewModel vm = CreateFast();
        string folder = Env.Temp.File("32bit");
        Directory.CreateDirectory(folder);
        TestAudio.WriteWav(Path.Combine(folder, "take_01.wav"), Constant(100, 0.5f, 1), 48000, 1);
        new TakeFolderStore(Env.Files).Save(folder, new TakeFolder
        {
            SampleRate = 48000, Channels = 1, BitDepth = 32, LoopFrames = 100, Bpm = 120, BeatsPerBar = 4, Bars = 1,
            Takes = new List<TakeInfo> { new() { Index = 1, FileName = "take_01.wav", Frames = 100 } },
        });
        Assert.True(vm.TakeComp.Open(folder));
        vm.TakeComp.ExportCommand.Execute(null);
        Assert.Equal(16, TestAudio.ReadWav(vm.SelectedRecording!.FilePath).Format.BitsPerSample);
    }

    [Fact]
    public async Task ループ録音_入力の形式が分からないときは録音形式を使う()
    {
        Env.Input.KeepFormatNull = true;
        using RecorderViewModel vm = CreateFast();
        vm.TakeComp.StartCommand.Execute(null);
        Assert.True(vm.TakeComp.IsLoopRecording);
        vm.TakeComp.OnInput(Constant(Loop, 0.1f));
        await vm.TakeComp.StopLoopRecordingAsync();
        Assert.Single(vm.TakeComp.Lanes);
    }

    // ── テイクフォルダを開く ──

    [Fact]
    public async Task 開く_一覧から選んで開く_ダブルクリック相当()
    {
        using RecorderViewModel vm = CreateFast();
        await RecordTakes(vm, 2);
        string first = vm.TakeComp.CurrentFolderPath!;
        Env.Now = Env.Now.AddMinutes(1);
        await RecordTakes(vm, 1);
        TakeCompViewModel t = vm.TakeComp;
        Assert.Equal(2, t.Folders.Count);
        t.SelectedFolder = t.Folders.Single(f => f.Path == first);
        Assert.True(t.OpenFolderCommand.CanExecute(null));
        t.OpenFolderCommand.Execute(null);
        Assert.Equal(first, t.CurrentFolderPath);
        Assert.Equal(2, t.Lanes.Count);
    }

    [Fact]
    public void 開く_情報がない_テイクがない_はエラー()
    {
        using RecorderViewModel vm = CreateFast();
        string folder = Env.Temp.File("空");
        Directory.CreateDirectory(folder);
        Assert.False(vm.TakeComp.Open(folder));
        Assert.Contains("読み込めませんでした", Env.Dialogs.Errors[^1].Message);

        new TakeFolderStore(Env.Files).Save(folder, new TakeFolder
        {
            SampleRate = 48000, Channels = 1, BitDepth = 16, LoopFrames = 100, Bpm = 120, BeatsPerBar = 4, Bars = 1,
            Takes = new List<TakeInfo> { new() { Index = 1, FileName = "take_01.wav", Frames = 100 } },
        });
        Assert.False(vm.TakeComp.Open(folder));
        Assert.Contains("テイクを読み込めませんでした", Env.Dialogs.Errors[^1].Message);
        Assert.False(vm.TakeComp.HasFolder);
    }

    [Fact]
    public void 開く_チャンネル数が違うテイクは合わせる_無いテイクの区間は最後のテイク()
    {
        using RecorderViewModel vm = CreateFast();
        string folder = Env.Temp.File("手作り");
        Directory.CreateDirectory(folder);
        TestAudio.WriteWav(Path.Combine(folder, "take_01.wav"), Constant(100, 0.5f, 2), 48000, 2);
        TestAudio.WriteWav(Path.Combine(folder, "take_02.wav"), Constant(100, 0.25f, 1), 48000, 1);
        new TakeFolderStore(Env.Files).Save(folder, new TakeFolder
        {
            SampleRate = 48000, Channels = 1, BitDepth = 16, LoopFrames = 100, Bpm = 120, BeatsPerBar = 4, Bars = 1,
            Takes = new List<TakeInfo> { new() { Index = 1, FileName = "take_01.wav", Frames = 100 }, new() { Index = 2, FileName = "take_02.wav", Frames = 100 } },
            Comp = new List<CompSegment> { new(0, 50, 1), new(50, 100, 7) },
        });
        Assert.True(vm.TakeComp.Open(folder));
        Assert.Equal(new[] { new CompSegment(0, 50, 1), new CompSegment(50, 100, 2) }, vm.TakeComp.Segments);
        Assert.Equal(0.5f, vm.TakeComp.Lanes[0].Peaks[0], 3);
        Assert.Equal(25, vm.TakeComp.BeatFrames);
    }

    [Fact]
    public void 一覧_表示したときに取り直す_読めなければログ()
    {
        using RecorderViewModel vm = Create();
        string folder = Path.Combine(TakeFolderStore.RootOf(Env.RecordingFolder), "テイク_1");
        Directory.CreateDirectory(folder);
        new TakeFolderStore(Env.Files).Save(folder, new TakeFolder());
        vm.IsTakeMode = false;
        Assert.Empty(vm.TakeComp.Folders);
        vm.IsTakeMode = true;
        Assert.Single(vm.TakeComp.Folders);
        Assert.Null(vm.TakeComp.SelectedFolder);
        vm.IsTakeMode = false;
        Env.Files.EnumerateError = new IOException("読めない");
        vm.IsTakeMode = true;
        Assert.Empty(vm.TakeComp.Folders);
        Assert.Contains(Env.Logger.Messages, m => m.Contains("テイクフォルダの一覧を取得できませんでした"));
    }

    /// <summary>ViewModel を直接作るテスト用の、何もしない録音画面。</summary>
    private sealed class FakeHost : ITakeCompHost
    {
        public bool CanStartLoopRecording => true;

        public RecordingFormat Format => RecordingFormat.Default;

        public string RecordingFolder => "";

        public bool EnsureInput() => true;

        public void StopInputIfIdle()
        {
        }

        public void OnLoopRecordingChanged()
        {
        }

        public void OnCompExported(string path)
        {
        }
    }
}
