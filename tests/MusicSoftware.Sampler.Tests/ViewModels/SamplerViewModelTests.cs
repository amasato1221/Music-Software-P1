using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Tests.Fakes;
using MusicSoftware.Sampler.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sampler.Tests.ViewModels;

/// <summary>SamplerViewModel（画面のロジック）のテスト。複合条件は仕様書 3.5 を参照。</summary>
public sealed class SamplerViewModelTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly FakeDecoder _decoder = new();
    private readonly SamplerEngine _engine = new();
    private readonly KitRepository _kits;

    public SamplerViewModelTests()
    {
        _kits = new KitRepository(_dir.Path, _s.Logger);
        _decoder.Buffers["a.wav"] = TestSamples.Constant(4800, 0.5f);
        _decoder.Buffers["b.wav"] = TestSamples.Constant(9600, 0.5f);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private SamplerViewModel Create(SamplerSettings? settings = null) =>
        new(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, settings!);

    private SamplerViewModel CreateWithSample(int pad = 0)
    {
        SamplerViewModel vm = Create();
        vm.SelectedPadIndex = pad;
        _s.Dialogs.OpenResult.Add("a.wav");
        vm.LoadFileCommand.Execute(null);
        _s.Dialogs.OpenResult.Clear();
        return vm;
    }

    private static KeyInput Down(string key) => new(key, true, false, false, false, false);

    private static KeyInput Up(string key) => new(key, false, false, false, false, false);

    [Fact]
    public void 作成_引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SamplerViewModel(null!, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, new()));
        Assert.Throws<ArgumentNullException>(() => new SamplerViewModel(_engine, null!, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, new()));
        Assert.Throws<ArgumentNullException>(() => new SamplerViewModel(_engine, _kits, null!, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, new()));
        Assert.Throws<ArgumentNullException>(() => new SamplerViewModel(_engine, _kits, _decoder, null!, _s.Status, _s.Dispatcher, _s.AudioInput, new()));
        Assert.Throws<ArgumentNullException>(() => new SamplerViewModel(_engine, _kits, _decoder, _s.Dialogs, null!, _s.Dispatcher, _s.AudioInput, new()));
        Assert.Throws<ArgumentNullException>(() => new SamplerViewModel(_engine, _kits, _decoder, _s.Dialogs, _s.Status, null!, _s.AudioInput, new()));
        Assert.Throws<ArgumentNullException>(() => new SamplerViewModel(_engine, _kits, _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, null!, new()));
    }

    [Fact]
    public void 初期状態_16個の空のパッド_設定なしでも作れる()
    {
        SamplerViewModel vm = Create();
        Assert.Equal(16, vm.Pads.Count);
        Assert.True(vm.Pads[0].IsSelected);
        Assert.Equal("1", vm.Pads[0].KeyLabel);
        Assert.Equal(1, vm.Pads[0].Number);
        Assert.False(vm.SelectedHasSample);
        Assert.Contains("空", vm.SelectedDescription, StringComparison.Ordinal);
        Assert.Empty(vm.Peaks);
        Assert.False(vm.IsKeyboardStyle);
        Assert.False(vm.IsDirty);
        Assert.Equal(4, vm.Octave);
        Assert.Equal("C4", vm.RootNoteName);
        Assert.False(vm.ClearPadCommand.CanExecute(null));
        Assert.False(vm.LoadKitCommand.CanExecute(null));
        Assert.True(vm.SelectPadCommand.CanExecute(3));
    }

    [Fact]
    public void パッドを選ぶ_範囲外は丸める_鍵盤のパッドも変わる()
    {
        SamplerViewModel vm = Create();
        vm.SelectPadCommand.Execute(5);
        Assert.Equal(5, vm.SelectedPadIndex);
        Assert.True(vm.Pads[5].IsSelected);
        Assert.False(vm.Pads[0].IsSelected);
        Assert.Equal(5, _engine.KeyboardPad);
        vm.SelectedPadIndex = 99;
        Assert.Equal(15, vm.SelectedPadIndex);
    }

    [Fact]
    public void ファイルを読み込むとパッドに入る_波形と説明も出る()
    {
        SamplerViewModel vm = CreateWithSample(2);
        Assert.True(vm.SelectedHasSample);
        Assert.Equal("a", vm.Pads[2].Name);
        Assert.Equal("0.10 秒", vm.Pads[2].DurationText);
        Assert.Contains("a（0.10 秒）", vm.SelectedDescription, StringComparison.Ordinal);
        Assert.Equal(SamplerViewModel.PeakCount, vm.Peaks.Length);
        Assert.NotNull(_engine.GetPad(2));
        Assert.True(vm.IsDirty);
        Assert.Contains("1 個の音を読み込みました", _s.Status.Messages);
    }

    [Fact]
    public void 複数のファイルは次のパッドへ順に入る_足りなければ知らせる()
    {
        SamplerViewModel vm = Create();
        vm.SelectedPadIndex = 14;
        _s.Dialogs.OpenResult.AddRange(new[] { "a.wav", "b.wav", "a.wav" });
        vm.LoadFileCommand.Execute(null);
        Assert.True(vm.Pads[14].HasSample);
        Assert.True(vm.Pads[15].HasSample);
        Assert.Contains(_s.Status.Messages, m => m.Contains("パッドが足りない", StringComparison.Ordinal));
    }

    [Fact]
    public void 選ばなければ何もしない()
    {
        SamplerViewModel vm = Create();
        vm.LoadFileCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.Empty(_s.Status.Messages);
    }

    [Fact]
    public void 読めないファイルはエラーを出して次へ進む()
    {
        SamplerViewModel vm = Create();
        _decoder.Errors["x.mp3"] = new InvalidDataException("形式が違います");
        _s.Dialogs.OpenResult.AddRange(new[] { "x.mp3", "a.wav" });
        vm.LoadFileCommand.Execute(null);
        Assert.Single(_s.Dialogs.Errors);
        Assert.True(vm.Pads[0].HasSample);
    }

    [Fact]
    public void 長すぎて切った音は知らせる_元の設定は残る()
    {
        SamplerViewModel vm = Create();
        vm.RootNote = 48;
        _decoder.Buffers["long.wav"] = SampleBuffer.FromInterleaved(new float[SampleBuffer.MaxFrames + 1], 1, 48000);
        _s.Dialogs.OpenResult.Add("long.wav");
        vm.LoadFileCommand.Execute(null);
        Assert.Contains(_s.Status.Messages, m => m.Contains("超えた部分を切りました", StringComparison.Ordinal));
        Assert.Equal(48, vm.RootNote);
    }

    [Fact]
    public void 範囲と設定を変えると音源に反映して正しい値に直す()
    {
        SamplerViewModel vm = CreateWithSample();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.RegionStart = 0.5;
        vm.RegionEnd = 0.2;              // 開始より前 → 開始＋最小幅
        Assert.Equal(0.5 + SampleRegion.MinGap, vm.RegionEnd, 9);
        vm.LoopEnabled = true;
        vm.LoopStart = 0.1;              // 範囲の内側へ
        vm.LoopEnd = 0.9;
        Assert.Equal(0.5, vm.LoopStart);
        Assert.Equal(vm.RegionEnd, vm.LoopEnd, 9);
        vm.RootNote = 200;
        vm.Volume = 0.3;
        vm.IsGate = true;
        vm.AttackMs = 10;
        vm.ReleaseMs = 20;
        Assert.True(vm.IsGate);
        Assert.Equal(10, vm.AttackMs);
        Assert.Equal(20, vm.ReleaseMs);

        PadSound sound = _engine.GetPad(0)!;
        Assert.True(sound.Region.LoopEnabled);
        Assert.Equal(127, sound.RootNote);
        Assert.Equal(0.3f, sound.Volume, 4);
        Assert.True(sound.Gate);
        Assert.Equal(10, sound.AttackMs);
        Assert.Equal(20, sound.ReleaseMs);
        Assert.Equal("G9", vm.RootNoteName);
        Assert.Contains(nameof(SamplerViewModel.RegionEnd), changed);
    }

    [Fact]
    public void 同じ値を入れても未保存にしない()
    {
        SamplerViewModel vm = CreateWithSample();
        vm.SaveKitCommand.Execute(null);   // 名前なし → エラー
        vm.KitName = "a";
        vm.SaveKitCommand.Execute(null);
        Assert.False(vm.IsDirty);
        vm.Volume = vm.Volume;
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public void 範囲を全体に戻す_ループの有無は残す()
    {
        SamplerViewModel vm = CreateWithSample();
        vm.LoopEnabled = true;
        vm.RegionStart = 0.4;
        Assert.True(vm.ResetRegionCommand.CanExecute(null));
        vm.ResetRegionCommand.Execute(null);
        Assert.Equal(0, vm.RegionStart);
        Assert.True(vm.LoopEnabled);
    }

    [Fact]
    public void パッドを空にする()
    {
        SamplerViewModel vm = CreateWithSample();
        Assert.True(vm.ClearPadCommand.CanExecute(null));
        vm.ClearPadCommand.Execute(null);
        Assert.False(vm.Pads[0].HasSample);
        Assert.Null(_engine.GetPad(0));
    }

    [Fact]
    public void パッドを押すと選んで鳴らし_光る_離すと消える()
    {
        SamplerViewModel vm = CreateWithSample(3);
        vm.SelectedPadIndex = 0;
        vm.PressPad(3);
        Assert.Equal(3, vm.SelectedPadIndex);
        Assert.True(vm.Pads[3].IsActive);
        Assert.Equal(1, _engine.ActiveVoiceCount);
        vm.ReleasePad(3);
        Assert.False(vm.Pads[3].IsActive);
    }

    [Fact]
    public void 鍵盤のときは選んだパッドを元の高さで鳴らす_鍵盤の押し表示()
    {
        SamplerViewModel vm = CreateWithSample();
        vm.IsKeyboardStyle = true;
        vm.IsKeyboardStyle = true;   // 同じ値は何もしない
        Assert.Equal(SamplerPlayStyle.Keyboard, _engine.Style);
        vm.PressPad(0);
        Assert.Contains(60, vm.PressedNotes);
        Assert.True(vm.Pads[0].IsActive);
        vm.PressNote(64, 1f);
        vm.ReleaseNote(60);
        Assert.True(vm.Pads[0].IsActive);   // まだ 64 を押している
        vm.ReleaseNote(64);
        Assert.False(vm.Pads[0].IsActive);
        vm.ReleaseNote(64);                 // 二重に離しても変わらない
        Assert.Empty(vm.PressedNotes);
    }

    [Fact]
    public void パッドの範囲外のノートは光らせない()
    {
        SamplerViewModel vm = Create();
        vm.PressNote(80, 1f);
        Assert.All(vm.Pads, p => Assert.False(p.IsActive));
        Assert.Contains(80, vm.PressedNotes);
    }

    [Fact]
    public void PCキーボード_パッドを鳴らす_割り当てのないキーはシェルへ()
    {
        SamplerViewModel vm = CreateWithSample();
        Assert.True(vm.HandleKey(Down("D1")));
        Assert.True(vm.Pads[0].IsActive);
        Assert.True(vm.HandleKey(Down("D1")));   // 押しっぱなし（消費）
        Assert.True(vm.HandleKey(Up("D1")));
        Assert.False(vm.Pads[0].IsActive);
        Assert.False(vm.HandleKey(Down("P")));
    }

    [Fact]
    public void PCキーボード_鍵盤のオクターブ()
    {
        SamplerViewModel vm = Create();
        vm.IsKeyboardStyle = true;
        Assert.True(vm.HandleKey(Down("X")));
        Assert.Equal(5, vm.Octave);
        Assert.Equal(60, vm.KeyboardLowestNote);
        vm.OctaveDownCommand.Execute(null);
        vm.OctaveDownCommand.Execute(null);
        Assert.Equal(3, vm.Octave);
        vm.OctaveUpCommand.Execute(null);
        Assert.Equal(4, vm.Octave);
        Assert.True(vm.OctaveUpCommand.CanExecute(null));
        Assert.True(vm.OctaveDownCommand.CanExecute(null));
    }

    [Fact]
    public void MIDI_ノートは音源へ_表示はUIスレッドで()
    {
        SamplerViewModel vm = CreateWithSample();
        _s.Dispatcher.Immediate = false;
        vm.HandleMidi(new MidiMessage(MidiMessageType.NoteOn, 9, 36, 127, 0, 0));
        Assert.Equal(1, _engine.ActiveVoiceCount);
        Assert.False(vm.Pads[0].IsActive);
        _s.Dispatcher.RunPending();
        Assert.True(vm.Pads[0].IsActive);
        vm.HandleMidi(new MidiMessage(MidiMessageType.NoteOff, 9, 36, 0, 0, 0));
        _s.Dispatcher.RunPending();
        Assert.False(vm.Pads[0].IsActive);
    }

    [Fact]
    public void MIDI_コントロールとピッチベンド_プログラムチェンジは無視()
    {
        SamplerViewModel vm = CreateWithSample();
        vm.HandleMidi(new MidiMessage(MidiMessageType.ControlChange, 0, 7, 0, 0, 0));
        vm.HandleMidi(new MidiMessage(MidiMessageType.PitchBend, 0, 0, 0, 8191, 0));
        vm.HandleMidi(new MidiMessage(MidiMessageType.ProgramChange, 0, 3, 0, 0, 0));
        vm.HandleMidi(new MidiMessage(MidiMessageType.NoteOn, 0, 36, 127, 0, 0));
        Assert.All(TestSamples.Render(_engine, 4), v => Assert.Equal(0f, v));   // 音量 0
    }

    [Fact]
    public void すべて止める()
    {
        SamplerViewModel vm = CreateWithSample();
        vm.HandleKey(Down("D1"));
        vm.PressNote(37, 1f);
        vm.ReleaseAll();
        Assert.Empty(vm.PressedNotes);
        Assert.All(vm.Pads, p => Assert.False(p.IsActive));
        TestSamples.Render(_engine, 480);
        Assert.Equal(0, _engine.ActiveVoiceCount);
    }

    [Fact]
    public void 録音_入力を流して止めると選んだパッドに入る()
    {
        SamplerViewModel vm = Create();
        vm.SelectedPadIndex = 4;
        _s.AudioInput.ActualFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsRecording);
        Assert.False(vm.LoadFileCommand.CanExecute(null));
        Assert.False(vm.SaveKitCommand.CanExecute(null));
        Assert.Equal("0.0 秒", vm.RecordingTime);

        _s.AudioInput.Feed(new float[4800]);
        _s.AudioInput.Feed(new float[10]);   // 0.1 秒のまま（表示は更新しない）
        Assert.Equal("0.1 秒", vm.RecordingTime);
        _s.AudioInput.RaiseStopped(null);    // 正常な停止は何もしない
        Assert.True(vm.IsRecording);

        vm.RecordCommand.Execute(null);
        Assert.False(vm.IsRecording);
        Assert.True(vm.Pads[4].HasSample);
        Assert.Equal("録音", vm.Pads[4].Name);
        Assert.Equal(0, _s.AudioInput.HandlerCount);
        Assert.Equal(1, _s.AudioInput.StopCount);
        Assert.Contains(_s.Status.Messages, m => m.Contains("パッド 5 に録音しました", StringComparison.Ordinal));
    }

    [Fact]
    public void 録音_形式が分からなければ48kHzステレオとみなす_何も録れなければ知らせる()
    {
        SamplerViewModel vm = Create();
        _s.AudioInput.FormatUnknown = true;
        vm.RecordCommand.Execute(null);
        Assert.True(vm.IsRecording);
        _s.AudioInput.Feed(new float[960]);
        vm.StopRecordingIfNeeded();
        Assert.Equal(480, _engine.GetPad(0)!.Buffer.FrameCount);

        vm.RecordCommand.Execute(null);
        vm.StopRecordingIfNeeded();
        Assert.Contains("音が録れていませんでした", _s.Status.Messages);
    }

    [Fact]
    public void 録音_何も録れないうちにデバイスが止まったらその理由を出す()
    {
        SamplerViewModel vm = Create();
        vm.RecordCommand.Execute(null);
        _s.AudioInput.RaiseStopped(new IOException("抜けた"));
        Assert.Contains(_s.Status.Messages, m => m.Contains("抜けた", StringComparison.Ordinal));
        Assert.False(vm.Pads[0].HasSample);
    }

    [Fact]
    public void 録音_止めた後に届いた停止の知らせは無視する()
    {
        SamplerViewModel vm = Create();
        _s.AudioInput.ActualFormat = WaveFormat.CreateIeeeFloatWaveFormat(1000, 1);
        vm.RecordCommand.Execute(null);
        _s.Dispatcher.Immediate = false;
        _s.AudioInput.Feed(new float[SampleBuffer.MaxSeconds * 1000]);
        _s.Dispatcher.Immediate = true;
        vm.RecordCommand.Execute(null);
        int count = _s.Status.Messages.Count;
        _s.Dispatcher.RunPending();
        Assert.False(vm.IsRecording);
        Assert.Equal(count, _s.Status.Messages.Count);
    }

    [Fact]
    public void 録音_ほかのモードが入力を使っていれば始めない()
    {
        SamplerViewModel vm = Create();
        _s.AudioInput.IsRunning = true;
        vm.RecordCommand.Execute(null);
        Assert.False(vm.IsRecording);
        Assert.Contains(_s.Status.Messages, m => m.Contains("使用中", StringComparison.Ordinal));
    }

    [Fact]
    public void 録音_開始に失敗したらエラーを出して購読を外す()
    {
        SamplerViewModel vm = Create();
        _s.AudioInput.StartError = new InvalidOperationException("デバイスなし");
        vm.RecordCommand.Execute(null);
        Assert.False(vm.IsRecording);
        Assert.Single(_s.Dialogs.Errors);
        Assert.Equal(0, _s.AudioInput.HandlerCount);
    }

    [Fact]
    public void 録音_止めるときの失敗は表示だけ_録れた音は残る()
    {
        SamplerViewModel vm = Create();
        vm.RecordCommand.Execute(null);
        _s.AudioInput.Feed(new float[960]);
        _s.AudioInput.StopError = new InvalidOperationException("cannot stop");
        vm.RecordCommand.Execute(null);
        Assert.True(vm.Pads[0].HasSample);
        Assert.Contains("録音デバイスを止めるときにエラーが起きました", _s.Status.Messages);   // 元の文（cannot stop）は出さない
    }

    [Fact]
    public void 録音_上限に達したら止める()
    {
        SamplerViewModel vm = Create();
        _s.AudioInput.ActualFormat = WaveFormat.CreateIeeeFloatWaveFormat(1000, 1);
        vm.RecordCommand.Execute(null);
        _s.AudioInput.Feed(new float[SampleBuffer.MaxSeconds * 1000]);
        Assert.False(vm.IsRecording);
        Assert.Contains(_s.Status.Messages, m => m.Contains("秒に達したので", StringComparison.Ordinal));
    }

    [Fact]
    public void 録音_デバイスが異常終了したら止める()
    {
        SamplerViewModel vm = Create();
        vm.RecordCommand.Execute(null);
        _s.AudioInput.Feed(new float[960]);
        _s.AudioInput.RaiseStopped(new IOException("抜けた"));
        Assert.False(vm.IsRecording);
        Assert.Contains(_s.Status.Messages, m => m.Contains("抜けた", StringComparison.Ordinal));
        vm.StopRecordingIfNeeded();   // 録音中でなければ何もしない
    }

    [Fact]
    public void キットを保存して開く_シーケンサーの音色にも出る()
    {
        SamplerViewModel vm = CreateWithSample(1);
        vm.IsKeyboardStyle = true;
        vm.KitName = " ドラム ";
        vm.SaveKitCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.Equal("ドラム", vm.CurrentKitName);
        Assert.Equal(new[] { "ドラム" }, vm.KitNames);
        Assert.Equal("ドラム", vm.SelectedKitName);
        Assert.Contains("サンプラー: ドラム (鍵盤)", _kits.PresetNames);

        // 同じ名前への上書きは確認しない
        vm.Volume = 0.1;
        vm.SaveKitCommand.Execute(null);
        Assert.Empty(_s.Dialogs.Confirms);

        vm.NewKitCommand.Execute(null);
        Assert.False(vm.Pads[1].HasSample);
        Assert.Equal(string.Empty, vm.KitName);
        Assert.Null(vm.CurrentKitName);

        vm.SelectedKitName = "ドラム";
        Assert.True(vm.LoadKitCommand.CanExecute(null));
        vm.LoadKitCommand.Execute(null);
        Assert.True(vm.Pads[1].HasSample);
        Assert.True(vm.IsKeyboardStyle);
        Assert.Equal(1, vm.SelectedPadIndex);
        Assert.Equal(0.1, vm.Volume, 4);

        // パッドに戻す
        vm.IsKeyboardStyle = false;
        Assert.Equal(SamplerPlayStyle.Pads, _engine.Style);
    }

    [Fact]
    public void 保存_名前が正しくなければエラー()
    {
        SamplerViewModel vm = CreateWithSample();
        vm.KitName = "a/b";
        vm.SaveKitCommand.Execute(null);
        Assert.Single(_s.Dialogs.Errors);
        Assert.True(vm.IsDirty);
        vm.KitName = null!;
        Assert.Equal(string.Empty, vm.KitName);
    }

    [Fact]
    public void 保存_別のキットと同じ名前なら上書きを確認する()
    {
        _kits.Save("a", SamplerKit.Empty);
        SamplerViewModel vm = CreateWithSample();
        vm.KitName = "a";
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.SaveKitCommand.Execute(null);
        Assert.True(vm.IsDirty);

        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.SaveKitCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.Equal(2, _s.Dialogs.Confirms.Count);
    }

    [Fact]
    public void 保存_書き込めなければエラー()
    {
        Directory.CreateDirectory(_dir.Path);
        string file = Path.Combine(_dir.Path, "file");
        File.WriteAllText(file, "x");
        var vm = new SamplerViewModel(_engine, new KitRepository(file, _s.Logger), _decoder, _s.Dialogs, _s.Status, _s.Dispatcher, _s.AudioInput, new());
        vm.KitName = "a";
        vm.SaveKitCommand.Execute(null);
        Assert.Single(_s.Dialogs.Errors);
    }

    [Fact]
    public void 未保存の音があれば新規と開くの前に確認する_いいえなら何もしない()
    {
        _kits.Save("k", SamplerKit.Empty);
        SamplerViewModel vm = CreateWithSample();
        vm.SelectedKitName = "k";
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.NewKitCommand.Execute(null);
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.LoadKitCommand.Execute(null);
        Assert.True(vm.Pads[0].HasSample);
        Assert.Equal(2, _s.Dialogs.Confirms.Count);

        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.LoadKitCommand.Execute(null);
        Assert.False(vm.Pads[0].HasSample);
        Assert.Equal("k", vm.CurrentKitName);
    }

    [Fact]
    public void 未保存でも音がなければ確認しない()
    {
        SamplerViewModel vm = Create();
        vm.IsKeyboardStyle = true;
        Assert.True(vm.IsDirty);
        vm.NewKitCommand.Execute(null);
        Assert.Empty(_s.Dialogs.Confirms);
        Assert.Null(vm.UnsavedName);
        Assert.True(vm.ConfirmSaveChanges());
        Assert.Empty(_s.Dialogs.SaveQuestions);
    }

    [Fact]
    public void 開く_選んでいなければ何もしない_読めなければエラーで一覧を更新()
    {
        SamplerViewModel vm = Create();
        vm.LoadKitCommand.Execute(null);
        vm.DeleteKitCommand.Execute(null);

        _kits.Save("k", SamplerKit.Empty);
        vm.SaveKitCommand.Execute(null);   // 名前なしのエラー（一覧の更新のため）
        _s.Dialogs.Errors.Clear();
        vm.KitName = "x";
        vm.SaveKitCommand.Execute(null);
        vm.SelectedKitName = "k";
        File.WriteAllText(Path.Combine(_dir.Path, "k", KitRepository.KitFileName), "壊れ");
        vm.LoadKitCommand.Execute(null);
        Assert.Single(_s.Dialogs.Errors);
    }

    [Fact]
    public void 削除_確認していいえなら消さない_はいなら消す()
    {
        _kits.Save("k", SamplerKit.Empty);
        _kits.Save("m", SamplerKit.Empty);
        SamplerViewModel vm = Create();
        vm.SelectedKitName = "k";
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.DeleteKitCommand.Execute(null);
        Assert.True(_kits.Exists("k"));

        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeleteKitCommand.Execute(null);
        Assert.False(_kits.Exists("k"));
        Assert.Null(vm.SelectedKitName);
        Assert.Equal(new[] { "m" }, vm.KitNames);
    }

    [Fact]
    public void 削除_開いているキットを消すと未保存の状態になる()
    {
        SamplerViewModel vm = CreateWithSample();
        vm.KitName = "k";
        vm.SaveKitCommand.Execute(null);
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeleteKitCommand.Execute(null);
        Assert.Null(vm.CurrentKitName);
        Assert.True(vm.IsDirty);
        Assert.True(vm.Pads[0].HasSample);
    }

    [Fact]
    public void 削除_消せなければエラー()
    {
        SamplerViewModel vm = Create();
        _kits.Save("k", SamplerKit.Empty);
        vm.KitName = "x";
        vm.SaveKitCommand.Execute(null);   // 一覧を更新
        vm.SelectedKitName = "k";
        Directory.Delete(Path.Combine(_dir.Path, "k"), true);   // ほかで消された
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeleteKitCommand.Execute(null);
        Assert.Single(_s.Dialogs.Errors);
    }

    [Fact]
    public void 前回のキットとパッドとオクターブを戻す_設定を作る()
    {
        SamplerViewModel first = CreateWithSample(2);
        first.KitName = "k";
        first.SaveKitCommand.Execute(null);

        SamplerViewModel vm = Create(new SamplerSettings { LastKit = "k", SelectedPad = 2, Octave = 6 });
        Assert.Equal("k", vm.CurrentKitName);
        Assert.True(vm.Pads[2].HasSample);
        Assert.Equal(2, vm.SelectedPadIndex);
        Assert.Equal(6, vm.Octave);
        Assert.False(vm.IsDirty);

        SamplerSettings saved = vm.CreateSettings();
        Assert.Equal("k", saved.LastKit);
        Assert.Equal(2, saved.SelectedPad);
        Assert.Equal(6, saved.Octave);
    }

    [Fact]
    public void 前回のキットが壊れていれば空で始める()
    {
        Directory.CreateDirectory(Path.Combine(_dir.Path, "k"));
        File.WriteAllText(Path.Combine(_dir.Path, "k", KitRepository.KitFileName), "壊れ");
        SamplerViewModel vm = Create(new SamplerSettings { LastKit = "k" });
        Assert.Equal("k", vm.CurrentKitName);
        Assert.All(vm.Pads, p => Assert.False(p.HasSample));
    }

    [Fact]
    public void 前回のキットがなければ空で始める()
    {
        SamplerViewModel vm = Create(new SamplerSettings { LastKit = "ない" });
        Assert.Null(vm.CurrentKitName);
    }

    [Fact]
    public void 終了の確認_未保存の音があれば聞く()
    {
        SamplerViewModel vm = CreateWithSample();
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(vm.ConfirmSaveChanges());
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(vm.ConfirmSaveChanges());
        Assert.True(Create().ConfirmSaveChanges());
        Assert.Null(Create().UnsavedName);
    }

    /// <summary>
    /// 保存していないキットの3択（docs/tests/保存確認_テスト仕様書.md の表 A）。
    /// 「保存する」はキットの名前があるか（保存できるか）で結果が変わる。
    /// </summary>
    [Theory]
    [InlineData(SaveChoice.Cancel, "ドラム", false, false)]
    [InlineData(SaveChoice.DontSave, "ドラム", true, false)]
    [InlineData(SaveChoice.Save, "", false, false)]        // 名前がなく保存できない
    [InlineData(SaveChoice.Save, "ドラム", true, true)]
    public void 終了の確認_3択(SaveChoice choice, string kitName, bool expected, bool saved)
    {
        SamplerViewModel vm = CreateWithSample();
        vm.KitName = kitName;
        _s.Dialogs.SaveAnswers.Enqueue(choice);
        Assert.Equal(expected, vm.ConfirmSaveChanges());
        string shown = kitName.Length > 0 ? kitName : "無題のキット";
        Assert.Equal($"「{shown}」への変更を保存しますか？\n保存しないと変更は失われます。", Assert.Single(_s.Dialogs.SaveQuestions));
        Assert.Equal(saved, _kits.Exists("ドラム"));
        Assert.Equal(!saved, vm.IsDirty);
        Assert.Equal(choice == SaveChoice.Save && kitName.Length == 0 ? 1 : 0, _s.Dialogs.Errors.Count); // 名前がないことを知らせる
    }

    [Fact]
    public void 未保存の名前_入力中の名前_開いているキット_無題の順()
    {
        SamplerViewModel vm = CreateWithSample();
        Assert.Equal("無題のキット", vm.UnsavedName);
        vm.KitName = " k ";
        Assert.Equal("k", vm.UnsavedName);
        Assert.True(vm.SaveCurrentKit());
        Assert.Null(vm.UnsavedName); // 保存したので変更なし
        vm.KitName = string.Empty;
        vm.Volume = vm.Volume / 2;
        Assert.Equal("k", vm.UnsavedName); // 名前を消しても開いているキットの名前
    }

    [Fact]
    public void 新規の前の確認_保存してから空にする()
    {
        SamplerViewModel vm = CreateWithSample();
        vm.KitName = "k";
        _s.Dialogs.SaveAnswers.Enqueue(SaveChoice.Save);
        vm.NewKitCommand.Execute(null);
        Assert.True(_kits.Exists("k"));
        Assert.False(vm.Pads[0].HasSample);
    }

    [Fact]
    public void 今のキット()
    {
        SamplerViewModel vm = CreateWithSample(3);
        SamplerKit kit = vm.CurrentKit;
        Assert.Equal(3, kit.KeyboardPad);
        Assert.NotNull(kit.Pads[3].Buffer);
    }
}
