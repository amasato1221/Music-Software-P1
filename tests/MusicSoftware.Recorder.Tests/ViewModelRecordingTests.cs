using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.Recording;
using MusicSoftware.Recorder.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>RecorderViewModel：設定、入力デバイス・形式、録音、モニター、チューナー、終了のテスト。</summary>
public class ViewModelRecordingTests : ViewModelTestBase
{
    // ── 作成と設定 ──

    [Fact]
    public void 作成_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new RecorderViewModel(null!, Env.Platform));
        Assert.Throws<ArgumentNullException>(() => new RecorderViewModel(Env.Context, null!));
    }

    [Fact]
    public void 作成_設定がなければ既定値_既定のエフェクトの並び()
    {
        using RecorderViewModel vm = Create();
        Assert.Equal(48000, vm.SelectedSampleRate);
        Assert.Equal(16, vm.SelectedBitDepth);
        Assert.Equal(2, vm.SelectedChannels);
        Assert.True(vm.TunerEnabled);
        Assert.Equal(Env.RecordingFolder, vm.RecordingFolder);
        Assert.Equal(new[] { "ノイズゲート", "リバーブ", "ディレイ" }, vm.Effects.Select(e => e.Name));
        Assert.Same(vm.Chain.Effects[0], vm.Effects[0].Effect);
        Assert.Equal(BuiltInPresets.Names, vm.Presets);
        Assert.False(vm.IsMonitorOn);
        Assert.Equal("モニター OFF", vm.MonitorText);
        Assert.Equal(RecordingState.Stopped, vm.State);
        Assert.Equal("停止中", vm.StateText);
        Assert.Equal("-- dB", vm.LevelText);
        Assert.Equal(new[] { 44100, 48000 }, vm.SampleRates);
        Assert.Equal(new[] { 16, 24 }, vm.BitDepths);
        Assert.Equal(new[] { 1, 2 }, vm.ChannelOptions.Select(c => c.Channels));
        Assert.Equal(EffectFactory.Types.Count, vm.EffectTypes.Count);
        Assert.True(vm.IsMp3Available);
        Assert.False(vm.IsInputRunning);
        Assert.Null(vm.CurrentFilePath);
    }

    [Fact]
    public void 作成_保存した設定を読み込む_保存で書き戻す()
    {
        Env.Settings.Save(ModeIds.Recorder, new RecorderSettings
        {
            SampleRate = 44100,
            BitDepth = 24,
            Channels = 1,
            TunerEnabled = false,
            RecordingFolder = Env.Temp.File("別"),
            Effects = new List<EffectState> { new() { Type = "chorus" } },
        });
        using RecorderViewModel vm = Create();
        Assert.Equal(44100, vm.SelectedSampleRate);
        Assert.Equal(24, vm.SelectedBitDepth);
        Assert.Equal(1, vm.SelectedChannels);
        Assert.False(vm.TunerEnabled);
        Assert.Equal(Env.Temp.File("別"), vm.RecordingFolder);
        Assert.Equal("コーラス", Assert.Single(vm.Effects).Name);

        vm.SelectedEffectType = vm.EffectTypes[0];
        vm.AddEffectCommand.Execute(null);
        vm.SaveState();
        RecorderSettings saved = Env.Settings.Load<RecorderSettings>(ModeIds.Recorder);
        Assert.Equal(new[] { "chorus", "reverb" }, saved.Effects!.Select(e => e.Type));
        Assert.Equal(Env.Temp.File("別"), saved.RecordingFolder);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void 作成_録音フォルダが空なら既定のフォルダ(string? folder)
    {
        Env.Settings.Save(ModeIds.Recorder, new RecorderSettings { RecordingFolder = folder });
        using RecorderViewModel vm = Create();
        Assert.Equal(Env.RecordingFolder, vm.RecordingFolder);
    }

    [Fact]
    public void 設定_選べない形式が入っていたら既定値()
    {
        Assert.Equal(RecordingFormat.Default, new RecorderSettings { SampleRate = 8000 }.GetFormat());
        Assert.Equal(new RecordingFormat(44100, 24, 1), new RecorderSettings { SampleRate = 44100, BitDepth = 24, Channels = 1 }.GetFormat());
        Assert.Equal(192, new RecorderSettings().Mp3BitrateKbps);
    }

    // ── 入力デバイス ──

    [Fact]
    public void デバイス_一覧の先頭は既定_保存したデバイスがあれば選ぶ_なければ既定()
    {
        Env.Input.Devices.Add(new AudioDeviceInfo("mic1", "マイク1", true));
        Env.Input.Devices.Add(new AudioDeviceInfo("mic2", "マイク2", false));
        Env.Settings.Save(ModeIds.Recorder, new RecorderSettings { DeviceId = "mic2" });
        using RecorderViewModel vm = Create();
        vm.RefreshDevicesCommand.Execute(null);
        Assert.Equal(new[] { "既定のデバイス", "マイク1", "マイク2" }, vm.Devices.Select(d => d.Name));
        Assert.Equal("mic2", vm.SelectedDevice!.Id);

        Env.Input.Devices.RemoveAt(1);
        vm.RefreshDevices();
        Assert.Null(vm.SelectedDevice!.Id);
    }

    [Fact]
    public void デバイス_一覧を取れない_既定だけで警告を残す()
    {
        Env.Input.DevicesError = new InvalidOperationException("なし");
        using RecorderViewModel vm = Create();
        vm.RefreshDevices();
        Assert.Single(vm.Devices);
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN 録音デバイスの一覧"));
    }

    [Fact]
    public void デバイス_選び直すと入力を開き直す_止まっていれば開かない_nullや同じものは無視()
    {
        Env.Input.Devices.Add(new AudioDeviceInfo("mic1", "マイク1", true));
        using RecorderViewModel vm = Create();
        vm.RefreshDevices();
        vm.SelectedDevice = vm.Devices[1];   // 入力が止まっている → 開かない
        Assert.Empty(Env.Input.Starts);

        vm.Activate();
        Assert.Equal("mic1", Env.Input.Starts[^1].DeviceId);
        vm.SelectedDevice = null;             // null は無視
        vm.SelectedDevice = vm.Devices[1];    // 同じもの → 何もしない
        vm.SelectedDevice = vm.Devices[0];    // 違うもの → 開き直す
        Assert.Equal(2, Env.Input.Starts.Count);
        Assert.Null(Env.Input.Starts[^1].DeviceId);
        Assert.Equal(1, Env.Input.StopCount);
    }

    [Fact]
    public void デバイス_同じIDの別の選択肢は開き直さない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.SelectedDevice = new InputDeviceOption(null, "別名の既定");
        Assert.Single(Env.Input.Starts);
    }

    [Fact]
    public void 入力_開けない_ステータスで知らせてfalse()
    {
        Env.Input.StartError = new InvalidOperationException("デバイスなし");
        using RecorderViewModel vm = Create();
        Assert.False(vm.EnsureInput());
        Assert.Contains("録音デバイスを開けませんでした", Env.Status.Messages[^1]);
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN"));
    }

    [Fact]
    public void 入力_開いていればそのまま()
    {
        using RecorderViewModel vm = Create();
        Assert.True(vm.EnsureInput());
        Assert.True(vm.EnsureInput());
        Assert.Single(Env.Input.Starts);
        Assert.True(vm.IsInputRunning);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, Env.Input.Starts[0].Format.Encoding);
    }

    // ── 形式 ──

    [Fact]
    public void 形式_変えると設定に入り_周波数とチャンネルは入力を開き直す_ビット数は開き直さない()
    {
        using RecorderViewModel vm = Create();
        vm.SelectedSampleRate = 44100;   // 入力が止まっている → 開かない
        Assert.Empty(Env.Input.Starts);
        vm.Activate();
        vm.SelectedSampleRate = 48000;
        Assert.Equal(48000, Env.Input.Starts[^1].Format.SampleRate);
        vm.SelectedChannels = 1;
        Assert.Equal(1, Env.Input.Starts[^1].Format.Channels);
        vm.SelectedBitDepth = 24;
        Assert.Equal(3, Env.Input.Starts.Count);
        vm.SaveState();
        RecorderSettings s = Env.Settings.Load<RecorderSettings>(ModeIds.Recorder);
        Assert.Equal((48000, 24, 1), (s.SampleRate, s.BitDepth, s.Channels));
    }

    [Fact]
    public void 形式_選べない値や同じ値は無視()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.SelectedSampleRate = 22050;
        vm.SelectedSampleRate = 48000;
        vm.SelectedBitDepth = 8;
        vm.SelectedBitDepth = 16;
        vm.SelectedChannels = 4;
        vm.SelectedChannels = 2;
        Assert.Equal((48000, 16, 2), (vm.SelectedSampleRate, vm.SelectedBitDepth, vm.SelectedChannels));
        Assert.Single(Env.Input.Starts);
    }

    [Fact]
    public async Task 形式_録音中は変えられない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        Assert.False(vm.CanChangeFormat);
        vm.SelectedSampleRate = 44100;
        vm.SelectedBitDepth = 24;
        vm.SelectedChannels = 1;
        Assert.Equal((48000, 16, 2), (vm.SelectedSampleRate, vm.SelectedBitDepth, vm.SelectedChannels));
        await vm.StopRecordingAsync();
        Assert.True(vm.CanChangeFormat);
    }

    // ── 録音 ──

    [Fact]
    public async Task 録音_開始_データ_一時停止_再開_停止で一覧に入り選ばれる()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Assert.True(vm.RecordCommand.CanExecute(null));
        Assert.False(vm.PauseCommand.CanExecute(null));
        Assert.False(vm.StopCommand.CanExecute(null));

        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsRecording);
        Assert.Equal("録音中", vm.StateText);
        Assert.Equal("00:00:00", vm.ElapsedText);
        Assert.EndsWith("録音_20261207_101500.wav", vm.CurrentFilePath);
        Assert.False(vm.RecordCommand.CanExecute(null));
        Assert.False(vm.ChangeFolderCommand.CanExecute(null));

        Env.Input.Raise(TestAudio.Sine(440, 48000, 48000 * 2, 2));   // 2秒
        Assert.Equal("00:00:02", vm.ElapsedText);
        Assert.True(vm.LeftLevel > 0.5);
        Assert.Equal(vm.LeftLevel, vm.RightLevel);
        Assert.StartsWith("L -6 dB / R -6 dB", vm.LevelText);

        vm.PauseCommand.Execute(null);
        Assert.True(vm.IsPaused);
        Assert.Equal("一時停止中", vm.StateText);
        Env.Input.Raise(new float[96000]);
        Assert.Equal("00:00:02", vm.ElapsedText);   // 一時停止中は増えない
        vm.RecordCommand.Execute(null);              // 再開
        Assert.True(vm.IsRecording);
        Assert.Contains("再開", Env.Status.Messages[^1]);

        await vm.StopRecordingAsync();
        Assert.Equal(RecordingState.Stopped, vm.State);
        RecordingItemViewModel saved = Assert.Single(vm.Recordings);
        Assert.Same(saved, vm.SelectedRecording);
        Assert.Equal("0:02", saved.DurationText);
        Assert.Contains("保存しました", Env.Status.Messages[^1]);
        Assert.True(vm.IsInputRunning);   // 表示中なので入力は止めない
    }

    [Fact]
    public async Task 録音_停止ボタンでも保存できる()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        vm.StopCommand.Execute(null);
        await WaitUntil(() => vm.State == RecordingState.Stopped && vm.Recordings.Count == 1);
    }

    [Fact]
    public async Task 録音_停止中に止めても何もしない()
    {
        using RecorderViewModel vm = Create();
        await vm.StopRecordingAsync();
        Assert.Empty(Env.Status.Messages);
    }

    [Fact]
    public void 録音_入力を開けなければ始めない()
    {
        Env.Input.StartError = new InvalidOperationException("なし");
        using RecorderViewModel vm = Create();
        vm.RecordCommand.Execute(null);
        Assert.Equal(RecordingState.Stopped, vm.State);
    }

    [Fact]
    public void 録音_ファイルを作れない_エラーを出して停止のまま()
    {
        Env.Files.CreateError = new UnauthorizedAccessException("拒否");
        using RecorderViewModel vm = Create();
        vm.RecordCommand.Execute(null);
        Assert.Equal(RecordingState.Stopped, vm.State);
        Assert.Contains("録音を開始できませんでした", Env.Dialogs.Errors[0].Message);
    }

    [Fact]
    public async Task 録音_入力の形式が分からない_選んだチャンネル数で録る_データは無視()
    {
        Env.Input.KeepFormatNull = true;
        using RecorderViewModel vm = Create();
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(new float[100]);   // 形式が分からないデータは使わない
        await vm.StopRecordingAsync();
        Assert.Empty(TestAudio.ReadWav(vm.CurrentFilePath!).Samples);
    }

    [Fact]
    public async Task 録音_書き込みに失敗_停止時にエラーを出す_一覧が読めなくても止まる()
    {
        Env.Files.WrapStream = s => new LimitedStream(s, 1000, new IOException("いっぱい"));
        using RecorderViewModel vm = Create();
        vm.Activate();
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(new float[4000]);
        await WaitUntil(() => Env.Logger.Messages.Any(m => m.Contains("書き込みに失敗")));
        Env.Files.EnumerateError = new IOException("読めない");
        await vm.StopRecordingAsync();
        Assert.Contains("エラーが起きました", Env.Dialogs.Errors[^1].Message);
        Assert.Null(vm.SelectedRecording);
        Assert.Equal("録音フォルダを読めませんでした。", Env.Status.Messages[^1]);
    }

    // ── 入力のデータ ──

    [Fact]
    public void データ_停止中は録音時間を更新しない_たまるまではメーターを更新しない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(new float[10]);
        Assert.Equal(0, vm.LeftLevel);
        Env.Input.Raise(TestAudio.Sine(100, 48000, 4800, 2));
        Assert.True(vm.LeftLevel > 0);
        Assert.Equal("00:00:00", vm.ElapsedText);
    }

    [Fact]
    public void データ_チューナーがONなら音程を表示_OFFなら解析しない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(TestAudio.Sine(440, 48000, 4096, 2));
        Assert.StartsWith("A4 ", vm.TunerText);
        Assert.Contains("440.0 Hz", vm.TunerText);

        vm.TunerEnabled = false;
        Assert.Equal("—", vm.TunerText);
        Env.Input.Raise(TestAudio.Sine(220, 48000, 4096, 2));
        Assert.Equal("—", vm.TunerText);
        vm.TunerEnabled = false;   // 同じ値は何もしない
        vm.TunerEnabled = true;
        Env.Input.Raise(new float[4096 * 2]);   // 無音 → 「—」
        Assert.Equal("—", vm.TunerText);
    }

    [Fact]
    public void データ_解析の結果が届く前にチューナーをOFFにしたら表示しない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Dispatcher.Hold = true;
        Env.Input.Raise(TestAudio.Sine(440, 48000, 4096, 2));
        Env.Dispatcher.Hold = false;
        vm.TunerEnabled = false;
        Env.Dispatcher.RunPending();
        Assert.Equal("—", vm.TunerText);
    }

    // ── モニター ──

    [Fact]
    public void モニター_出力先のスピーカーがなければメッセージを出してONにしない()
    {
        using RecorderViewModel vm = Create();
        Env.Output.IsDeviceOpen = false;
        vm.ToggleMonitorCommand.Execute(null);
        Assert.False(vm.IsMonitorOn);
        Assert.Empty(Env.Dialogs.Confirms);   // ヘッドホンの確認より先に止める
        Assert.Equal(MusicSoftware.Audio.Modes.OutputDeviceCheck.Message, Assert.Single(Env.Dialogs.Errors).Message);
        Assert.Empty(Env.Input.Starts);
    }

    [Fact]
    public void モニター_ヘッドホンの確認でいいえなら何もしない()
    {
        using RecorderViewModel vm = Create();
        Env.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.ToggleMonitorCommand.Execute(null);
        Assert.False(vm.IsMonitorOn);
        Assert.Contains("ヘッドホン", Env.Dialogs.Confirms[0]);
        Assert.Empty(Env.Input.Starts);
    }

    [Fact]
    public void モニター_はいならエフェクトつきで出力に流れ_OFFで外れる()
    {
        using RecorderViewModel vm = Create();
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        Assert.True(vm.IsMonitorOn);
        Assert.Equal("モニター ON", vm.MonitorText);
        ISampleProvider source = Env.Output.Sources["録音モニター"];
        Env.Input.Raise(new float[] { 0.5f, 0.5f });
        var buffer = new float[2];
        source.Read(buffer);
        Assert.NotEqual(0.5f, buffer[0]);   // ノイズゲートなどがかかる

        vm.ToggleMonitorCommand.Execute(null);
        Assert.False(vm.IsMonitorOn);
        Assert.Empty(Env.Output.Sources);
        Assert.False(Env.Input.IsRunning);   // タブを表示していない（Activate していない）ので入力も止める
    }

    [Fact]
    public void モニター_入力を開けなければONにならない()
    {
        Env.Input.StartError = new InvalidOperationException("なし");
        using RecorderViewModel vm = Create();
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        Assert.False(vm.IsMonitorOn);
    }

    [Fact]
    public void モニター_入力の形式が分からなければ選んだ形式で作る()
    {
        Env.Input.KeepFormatNull = true;
        using RecorderViewModel vm = Create();
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        Assert.Equal(48000, Env.Output.Sources["録音モニター"].WaveFormat.SampleRate);
    }

    [Fact]
    public void モニター_形式を変えると開き直してモニターも作り直す_開き直せなければOFF()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        vm.SelectedChannels = 1;
        Assert.True(vm.IsMonitorOn);
        Assert.Equal(1, Env.Output.Sources["録音モニター"].WaveFormat.Channels);

        Env.Input.StartError = new InvalidOperationException("外れた");
        vm.SelectedChannels = 2;
        Assert.False(vm.IsMonitorOn);
        Assert.Empty(Env.Output.Sources);
    }

    // ── 表示の切替と入力の停止 ──

    [Fact]
    public async Task 切替_表示中でなく録音もモニターもしていなければ入力を止める()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.Raise(TestAudio.Sine(100, 48000, 4800, 2));
        vm.Deactivate();
        Assert.False(Env.Input.IsRunning);
        Assert.Equal(0, vm.LeftLevel);
        Assert.Equal("-- dB", vm.LevelText);

        // 録音中に別のタブへ → 止めない。停止したら止める
        vm.Activate();
        vm.RecordCommand.Execute(null);
        vm.Deactivate();
        Assert.True(Env.Input.IsRunning);
        await vm.StopRecordingAsync();
        Assert.False(Env.Input.IsRunning);

        // モニター中に別のタブへ → 止めない。モニターを OFF にしたら止める
        vm.Activate();
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        vm.Deactivate();
        Assert.True(Env.Input.IsRunning);
        vm.ToggleMonitorCommand.Execute(null);
        Assert.False(Env.Input.IsRunning);

        // すでに止まっている → Stop を呼ばない
        int stops = Env.Input.StopCount;
        vm.Deactivate();
        Assert.Equal(stops, Env.Input.StopCount);
    }

    // ── デバイスが外れた ──

    [Fact]
    public void デバイス停止_エラーなしの停止は何もしない()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Input.RaiseStopped(null);
        Assert.DoesNotContain(Env.Status.Messages, m => m.Contains("使えなく"));
    }

    [Fact]
    public async Task デバイス停止_録音中なら保存して止めメッセージ()
    {
        using RecorderViewModel vm = Create();
        vm.Activate();
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        vm.RecordCommand.Execute(null);
        Env.Input.Raise(new float[960]);
        Env.Input.RaiseStopped(new IOException("外れた"));
        await WaitUntil(() => vm.State == RecordingState.Stopped && Env.Dialogs.Errors.Count == 1);
        Assert.Contains("そこまでの録音を保存して停止しました", Env.Dialogs.Errors[0].Message);
        Assert.False(vm.IsMonitorOn);
        Assert.Single(vm.Recordings);
    }

    [Fact]
    public async Task デバイス停止_停止中ならステータスだけ()
    {
        using RecorderViewModel vm = Create();
        await vm.HandleDeviceLostAsync(new IOException("外れた"));
        Assert.Equal("録音デバイスが使えなくなりました。", Env.Status.Messages[^1]);
        Assert.Empty(Env.Dialogs.Errors);
    }

    // ── 終了 ──

    [Fact]
    public async Task 終了_何もしていなければtrue()
    {
        using RecorderViewModel vm = Create();
        Assert.True(await vm.CanCloseAsync());
        Assert.Empty(Env.Dialogs.Confirms);
    }

    [Fact]
    public async Task 終了_録音中_いいえならfalse_はいなら保存してtrue()
    {
        using RecorderViewModel vm = Create();
        vm.RecordCommand.Execute(null);
        Env.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await vm.CanCloseAsync());
        Assert.True(vm.IsRecording);
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await vm.CanCloseAsync());
        Assert.Equal(RecordingState.Stopped, vm.State);
    }

    [Fact]
    public void キー入力_割り当てない()
    {
        using RecorderViewModel vm = Create();
        Assert.False(vm.HandleKey(new KeyInput("R", true, false, false, false, false)));
    }

    [Fact]
    public void 破棄_録音とモニターと試聴を止めて入力を閉じる_二度目は何もしない()
    {
        string wav = MakeWav("試聴.wav");
        RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "試聴.wav");
        vm.PlayRecordingCommand.Execute(null);
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.ToggleMonitorCommand.Execute(null);
        vm.RecordCommand.Execute(null);
        vm.Dispose();
        Assert.False(Env.Input.IsRunning);
        Assert.Empty(Env.Output.Sources);
        int stops = Env.Input.StopCount;
        vm.Dispose();
        Assert.Equal(stops, Env.Input.StopCount);
        Env.Input.Raise(new float[10]);   // 購読が外れている
        File.Delete(wav);                  // 試聴のファイルが閉じられている
    }

    [Fact]
    public void 破棄_入力が止まっていればStopを呼ばない()
    {
        RecorderViewModel vm = Create();
        vm.Dispose();
        Assert.Equal(0, Env.Input.StopCount);
    }

    [Fact]
    public void 録音時間の表示()
    {
        Assert.Equal("01:02:03", RecorderViewModel.FormatElapsed(new TimeSpan(1, 2, 3)));
        Assert.Equal("00:00:59", RecorderViewModel.FormatElapsed(TimeSpan.FromSeconds(59.9)));
    }
}
