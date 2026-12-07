using System.ComponentModel;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Modes;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Presets;
using MusicSoftware.Synth.Tests.Fakes;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Tests.ViewModels;

/// <summary>SynthViewModel のテスト。</summary>
public sealed class SynthViewModelTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();
    private readonly SynthEngine _engine = new();
    private readonly PresetRepository _presets;

    public SynthViewModelTests()
    {
        _presets = new PresetRepository(_dir.Path);
    }

    public void Dispose() => _dir.Dispose();

    private SynthViewModel Create(SynthSettings? settings = null) =>
        new(_engine, _presets, _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, settings);

    private void Flush() => _engine.Read(new float[2]);

    private static MidiMessage Midi(MidiMessageType type, int d1 = 0, int d2 = 0, int v14 = 0) => new(type, 0, d1, d2, v14, 0);

    [Fact]
    public void 作成_引数のnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SynthViewModel(null!, _presets, _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null));
        Assert.Throws<ArgumentNullException>(() => new SynthViewModel(_engine, null!, _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null));
        Assert.Throws<ArgumentNullException>(() => new SynthViewModel(_engine, _presets, null!, _s.Status, _s.Dispatcher, _s.MidiInput, null));
        Assert.Throws<ArgumentNullException>(() => new SynthViewModel(_engine, _presets, _s.Dialogs, null!, _s.Dispatcher, _s.MidiInput, null));
        Assert.Throws<ArgumentNullException>(() => new SynthViewModel(_engine, _presets, _s.Dialogs, _s.Status, null!, _s.MidiInput, null));
        Assert.Throws<ArgumentNullException>(() => new SynthViewModel(_engine, _presets, _s.Dialogs, _s.Status, _s.Dispatcher, null!, null));
    }

    [Fact]
    public void 作成_設定なし_初期設定のプリセット()
    {
        SynthViewModel vm = Create();
        Assert.Equal(BuiltInPresets.DefaultName, vm.SelectedPreset);
        Assert.False(vm.IsModified);
        Assert.Equal(4, vm.Octave);
        Assert.Equal(48, vm.KeyboardLowestNote);
        Assert.Equal(_presets.Names, vm.PresetNames);
        Assert.Equal(BuiltInPresets.DefaultName, _engine.PresetName);
        Assert.False(vm.CanDeletePreset);
        Assert.Equal("MIDI: 未接続", vm.MidiStatus);
        Assert.False(vm.IsMidiConnected);
    }

    // 復元の条件（MCC はテスト仕様書の表 M-5・M-6）
    [Fact]
    public void 作成_前回の音色と編集中の状態を戻す()
    {
        var saved = new SynthPatch { FilterCutoff = 321 };
        SynthViewModel vm = Create(new SynthSettings
        {
            PresetName = "パッド", Octave = 6, PatchJson = PatchSerializer.ToJson(saved), IsModified = true,
        });
        Assert.Equal("パッド", vm.SelectedPreset);
        Assert.Equal(321, vm.FilterCutoff);
        Assert.True(vm.IsModified);
        Assert.Equal(6, vm.Octave);
    }

    [Fact]
    public void 作成_音色が壊れていればプリセットから読み_編集中にしない()
    {
        SynthViewModel vm = Create(new SynthSettings { PresetName = "パッド", PatchJson = "壊れ", IsModified = true });
        Assert.Equal(BuiltInPresets.Create("パッド")!.FilterCutoff, vm.FilterCutoff);
        Assert.False(vm.IsModified);
    }

    [Fact]
    public void 作成_音色はあるが編集中でない()
    {
        SynthViewModel vm = Create(new SynthSettings { PatchJson = PatchSerializer.ToJson(new SynthPatch()), IsModified = false });
        Assert.False(vm.IsModified);
    }

    [Fact]
    public void 作成_ないプリセット名は初期設定にする()
    {
        SynthViewModel vm = Create(new SynthSettings { PresetName = "消えた" });
        Assert.Equal(BuiltInPresets.DefaultName, vm.SelectedPreset);
    }

    [Fact]
    public void 作成_プリセットも読めなければ既定の音色()
    {
        // 利用者のプリセットを選んでいたが、ファイルが壊れた場合
        Directory.CreateDirectory(_dir.Path);
        File.WriteAllText(Path.Combine(_dir.Path, "壊れ.json"), "x");
        _presets.Refresh();
        SynthViewModel vm = Create(new SynthSettings { PresetName = "壊れ" });
        Assert.Equal("壊れ", vm.SelectedPreset);
        Assert.Equal(new SynthPatch().FilterCutoff, vm.FilterCutoff);
    }

    [Fact]
    public void 選択肢がそろっている()
    {
        Assert.Equal(5, SynthViewModel.OscWaveforms.Count);
        Assert.Equal(3, SynthViewModel.FilterModes.Count);
        Assert.Equal(5, SynthViewModel.LfoWaveforms.Count);
        Assert.Equal(3, SynthViewModel.LfoTargets.Count);
        Assert.Equal(3, SynthViewModel.VoiceModes.Count);
        Assert.Equal(4, SynthViewModel.ArpModes.Count);
        Assert.Equal(4, SynthViewModel.ArpDivisions.Count);
    }

    [Fact]
    public void パラメーター_変えると音源へ送り_編集中になり_通知する()
    {
        SynthViewModel vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.Osc1Waveform = OscWaveform.Sine;
        vm.Osc2Waveform = OscWaveform.Triangle;
        vm.Osc2Semitone = 7;
        vm.Osc2Detune = -5;
        vm.OscMix = 0.2;
        vm.AmpAttack = 0.5;
        vm.AmpDecay = 0.6;
        vm.AmpSustain = 0.4;
        vm.AmpRelease = 0.7;
        vm.FilterMode = FilterMode.BandPass;
        vm.FilterCutoff = 1000;
        vm.FilterResonance = 0.9;
        vm.FilterEnvAmount = -0.5;
        vm.FilterAttack = 0.11;
        vm.FilterDecay = 0.12;
        vm.FilterSustain = 0.13;
        vm.FilterRelease = 0.14;
        vm.LfoWaveform = LfoWaveform.Saw;
        vm.LfoRate = 3;
        vm.LfoTarget = LfoTarget.Volume;
        vm.LfoDepth = 0.3;
        vm.VoiceMode = VoiceMode.Mono;
        vm.Portamento = 0.2;
        vm.PitchBendRange = 12;
        vm.MasterVolume = 0.5;
        vm.ArpEnabled = true;
        vm.ArpMode = ArpMode.Down;
        vm.ArpTempo = 90;
        vm.ArpStepsPerBeat = 2;
        vm.ArpOctaves = 3;
        vm.ArpGate = 0.8;

        Assert.True(vm.IsModified);
        Assert.Contains(nameof(SynthViewModel.FilterCutoff), changed);
        Assert.Contains(nameof(SynthViewModel.FilterCutoffKnob), changed);
        Flush();
        SynthPatch p = _engine.CurrentPatch;
        Assert.Equal(OscWaveform.Sine, p.Osc1Waveform);
        Assert.Equal(OscWaveform.Triangle, p.Osc2Waveform);
        Assert.Equal(7, p.Osc2Semitone);
        Assert.Equal(-5, p.Osc2Detune);
        Assert.Equal(0.2, p.OscMix);
        Assert.Equal(0.5, p.AmpAttack);
        Assert.Equal(0.6, p.AmpDecay);
        Assert.Equal(0.4, p.AmpSustain);
        Assert.Equal(0.7, p.AmpRelease);
        Assert.Equal(FilterMode.BandPass, p.FilterMode);
        Assert.Equal(1000, p.FilterCutoff);
        Assert.Equal(0.9, p.FilterResonance);
        Assert.Equal(-0.5, p.FilterEnvAmount);
        Assert.Equal(0.11, p.FilterAttack);
        Assert.Equal(0.12, p.FilterDecay);
        Assert.Equal(0.13, p.FilterSustain);
        Assert.Equal(0.14, p.FilterRelease);
        Assert.Equal(LfoWaveform.Saw, p.LfoWaveform);
        Assert.Equal(3, p.LfoRate);
        Assert.Equal(LfoTarget.Volume, p.LfoTarget);
        Assert.Equal(0.3, p.LfoDepth);
        Assert.Equal(VoiceMode.Mono, p.VoiceMode);
        Assert.Equal(0.2, p.Portamento);
        Assert.Equal(12, p.PitchBendRange);
        Assert.Equal(0.5, p.MasterVolume);
        Assert.True(p.ArpEnabled);
        Assert.Equal(ArpMode.Down, p.ArpMode);
        Assert.Equal(90, p.ArpTempo);
        Assert.Equal(2, p.ArpStepsPerBeat);
        Assert.Equal(3, p.ArpOctaves);
        Assert.Equal(0.8, p.ArpGate);

        // 読み出しも同じ値
        Assert.Equal(OscWaveform.Sine, vm.Osc1Waveform);
        Assert.Equal(OscWaveform.Triangle, vm.Osc2Waveform);
        Assert.Equal(7, vm.Osc2Semitone);
        Assert.Equal(-5, vm.Osc2Detune);
        Assert.Equal(0.2, vm.OscMix);
        Assert.Equal(0.4, vm.AmpSustain);
        Assert.Equal(FilterMode.BandPass, vm.FilterMode);
        Assert.Equal(0.9, vm.FilterResonance);
        Assert.Equal(-0.5, vm.FilterEnvAmount);
        Assert.Equal(0.13, vm.FilterSustain);
        Assert.Equal(LfoWaveform.Saw, vm.LfoWaveform);
        Assert.Equal(LfoTarget.Volume, vm.LfoTarget);
        Assert.Equal(0.3, vm.LfoDepth);
        Assert.Equal(VoiceMode.Mono, vm.VoiceMode);
        Assert.Equal(0.2, vm.Portamento);
        Assert.Equal(12, vm.PitchBendRange);
        Assert.Equal(0.5, vm.MasterVolume);
        Assert.True(vm.ArpEnabled);
        Assert.Equal(ArpMode.Down, vm.ArpMode);
        Assert.Equal(90, vm.ArpTempo);
        Assert.Equal(2, vm.ArpStepsPerBeat);
        Assert.Equal(3, vm.ArpOctaves);
        Assert.Equal(0.8, vm.ArpGate);
        Assert.Equal(1000, vm.CurrentPatch.FilterCutoff);
    }

    [Fact]
    public void パラメーター_同じ値なら何もしない_範囲外は丸める()
    {
        SynthViewModel vm = Create();
        int count = 0;
        vm.PropertyChanged += (_, _) => count++;
        vm.FilterCutoff = vm.FilterCutoff;
        Assert.Equal(0, count);
        Assert.False(vm.IsModified);
        vm.OscMix = 5;
        Assert.Equal(1, vm.OscMix);
    }

    [Fact]
    public void つまみ_対数目盛で読み書きする()
    {
        SynthViewModel vm = Create();
        vm.FilterCutoffKnob = 1;
        Assert.Equal(20000, vm.FilterCutoff, 3);
        Assert.Equal(1, vm.FilterCutoffKnob, 6);
        vm.AmpAttackKnob = 0;
        Assert.Equal(0.001, vm.AmpAttack, 6);
        Assert.Equal(0, vm.AmpAttackKnob, 6);
        vm.AmpDecayKnob = 1;
        Assert.Equal(10, vm.AmpDecay, 6);
        Assert.Equal(1, vm.AmpDecayKnob, 6);
        vm.AmpReleaseKnob = 1;
        Assert.Equal(10, vm.AmpRelease, 6);
        Assert.Equal(1, vm.AmpReleaseKnob, 6);
        vm.FilterAttackKnob = 1;
        Assert.Equal(10, vm.FilterAttack, 6);
        Assert.Equal(1, vm.FilterAttackKnob, 6);
        vm.FilterDecayKnob = 1;
        Assert.Equal(10, vm.FilterDecay, 6);
        Assert.Equal(1, vm.FilterDecayKnob, 6);
        vm.FilterReleaseKnob = 1;
        Assert.Equal(10, vm.FilterRelease, 6);
        Assert.Equal(1, vm.FilterReleaseKnob, 6);
        vm.LfoRateKnob = 1;
        Assert.Equal(20, vm.LfoRate, 6);
        Assert.Equal(1, vm.LfoRateKnob, 6);
    }

    // ---- プリセット ----

    [Fact]
    public void プリセット_選ぶと読み込み_編集中を消す()
    {
        SynthViewModel vm = Create();
        vm.FilterCutoff = 100;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.SelectedPreset = "ベル";
        Assert.Equal("ベル", vm.SelectedPreset);
        Assert.False(vm.IsModified);
        Assert.Equal(BuiltInPresets.Create("ベル")!.FilterCutoff, vm.FilterCutoff);
        Assert.Contains(string.Empty, changed);
        Assert.Equal("ベル", _engine.PresetName);
    }

    // 条件 value is not null && value != _selectedPreset（MCC はテスト仕様書の表 M-3）
    [Fact]
    public void プリセット_nullと同じ名前は無視する()
    {
        SynthViewModel vm = Create();
        vm.FilterCutoff = 100;
        vm.SelectedPreset = null;
        vm.SelectedPreset = BuiltInPresets.DefaultName;
        Assert.True(vm.IsModified);
        Assert.Equal(100, vm.FilterCutoff);
    }

    [Fact]
    public void プリセット_読めなければ知らせて一覧を作り直す()
    {
        SynthViewModel vm = Create();
        Assert.False(vm.LoadPreset("ないもの"));
        Assert.Contains(_s.Status.Messages, m => m.Contains("ないもの"));
        Assert.Equal(BuiltInPresets.DefaultName, vm.SelectedPreset);
    }

    [Fact]
    public void 保存_新しい名前で保存し_選んだ状態にする()
    {
        SynthViewModel vm = Create();
        vm.FilterCutoff = 555;
        Assert.True(vm.SavePreset("  自作  "));
        Assert.Equal("自作", vm.SelectedPreset);
        Assert.False(vm.IsModified);
        Assert.Contains("自作", vm.PresetNames);
        Assert.True(vm.CanDeletePreset);
        Assert.True(vm.DeletePresetCommand.CanExecute(null));
        Assert.Equal("自作", _engine.PresetName);
        Assert.Contains(_s.Status.Messages, m => m.Contains("保存しました"));
    }

    [Fact]
    public void 保存_同じ名前は上書きを確認する_はい()
    {
        SynthViewModel vm = Create();
        vm.SavePreset("自作");
        vm.FilterCutoff = 777;
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(vm.SavePreset("自作"));
        Assert.Single(_s.Dialogs.Confirms);
        Assert.Equal(777, _presets.Find("自作")!.FilterCutoff);
    }

    [Fact]
    public void 保存_同じ名前は上書きを確認する_いいえ()
    {
        SynthViewModel vm = Create();
        vm.FilterCutoff = 600;
        vm.SavePreset("自作");
        vm.FilterCutoff = 777;
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(vm.SavePreset("自作"));
        Assert.Equal(600, _presets.Find("自作")!.FilterCutoff);
    }

    [Fact]
    public void 保存_使えない名前と初期プリセットの名前はエラー()
    {
        SynthViewModel vm = Create();
        Assert.False(vm.SavePreset("a/b"));
        Assert.False(vm.SavePreset("パッド"));
        Assert.Equal(2, _s.Dialogs.Errors.Count);
    }

    [Fact]
    public void 保存_書き込めなければエラー()
    {
        var fs = new FakeFileSystem { WriteError = new IOException("x") };
        var repo = new PresetRepository("/p", null, fs);
        var vm = new SynthViewModel(_engine, repo, _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null);
        Assert.False(vm.SavePreset("a"));
        Assert.Single(_s.Dialogs.Errors);
    }

    [Fact]
    public void 保存コマンド_名前を聞いて保存_キャンセル_入力方法なし()
    {
        SynthViewModel vm = Create();
        vm.SavePresetCommand.Execute(null);                // 入力方法なし → 何もしない
        string? asked = null;
        vm.PresetNamePrompt = d =>
        {
            asked = d;
            return null;
        };
        vm.SavePresetCommand.Execute(null);                // キャンセル
        Assert.Equal(BuiltInPresets.DefaultName, asked);
        Assert.Equal(BuiltInPresets.Names.Count, vm.PresetNames.Count);
        vm.PresetNamePrompt = _ => "コマンド保存";
        vm.SavePresetCommand.Execute(null);
        Assert.Equal("コマンド保存", vm.SelectedPreset);
    }

    // 削除の可否 _selectedPreset is not null && !IsBuiltIn（MCC はテスト仕様書の表 M-4）
    [Fact]
    public void 削除_初期プリセットは削除できない()
    {
        SynthViewModel vm = Create();
        Assert.False(vm.DeletePresetCommand.CanExecute(null));
        vm.DeletePresetCommand.Execute(null);
        Assert.Empty(_s.Dialogs.Confirms);
    }

    [Fact]
    public void 削除_確認してはいなら削除し初期設定に戻る()
    {
        SynthViewModel vm = Create();
        vm.SavePreset("消す");
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeletePresetCommand.Execute(null);
        Assert.DoesNotContain("消す", vm.PresetNames);
        Assert.Equal(BuiltInPresets.DefaultName, vm.SelectedPreset);
        Assert.Contains(_s.Status.Messages, m => m.Contains("削除しました"));
    }

    [Fact]
    public void 削除_いいえなら残す()
    {
        SynthViewModel vm = Create();
        vm.SavePreset("残す");
        _s.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.DeletePresetCommand.Execute(null);
        Assert.Contains("残す", vm.PresetNames);
    }

    [Fact]
    public void 削除_失敗したらエラー()
    {
        var fs = new FakeFileSystem();
        var repo = new PresetRepository("/p", null, fs);
        var vm = new SynthViewModel(_engine, repo, _s.Dialogs, _s.Status, _s.Dispatcher, _s.MidiInput, null);
        vm.SavePreset("a");
        fs.DeleteError = new IOException("x");
        _s.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeletePresetCommand.Execute(null);
        Assert.Single(_s.Dialogs.Errors);
        Assert.Contains("a", vm.PresetNames);
    }

    [Fact]
    public void プリセット番号で選ぶ_範囲外は無視()
    {
        SynthViewModel vm = Create();
        vm.SelectPresetByIndex(1);
        Assert.Equal(vm.PresetNames[1], vm.SelectedPreset);
        vm.SelectPresetByIndex(-1);
        vm.SelectPresetByIndex(999);
        Assert.Equal(vm.PresetNames[1], vm.SelectedPreset);
    }

    // ---- 演奏 ----

    [Fact]
    public void オクターブ_コマンドで上下_端では実行できない()
    {
        SynthViewModel vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.OctaveUpCommand.Execute(null);
        Assert.Equal(5, vm.Octave);
        Assert.Equal(60, vm.KeyboardLowestNote);
        Assert.Contains(nameof(SynthViewModel.KeyboardLowestNote), changed);
        vm.OctaveDownCommand.Execute(null);
        Assert.Equal(4, vm.Octave);
        vm.Octave = 7;
        Assert.False(vm.OctaveUpCommand.CanExecute(null));
        changed.Clear();
        vm.Octave = 9;                       // 丸めて 7 のまま → 通知しない
        Assert.Empty(changed);
        vm.Octave = 1;
        Assert.False(vm.OctaveDownCommand.CanExecute(null));
        Assert.True(vm.OctaveUpCommand.CanExecute(null));
    }

    [Fact]
    public void 画面の鍵盤_押すと鳴って表示_離すと止まる()
    {
        SynthViewModel vm = Create();
        vm.PressKey(60);
        vm.PressKey(60);                     // 2回目は表示の変化なし
        Assert.Equal(new[] { 60 }, vm.PressedNotes);
        Flush();
        Assert.Equal(1, _engine.ActiveVoiceCount);
        vm.ReleaseKey(60);
        vm.ReleaseKey(60);
        Assert.Empty(vm.PressedNotes);
    }

    [Fact]
    public void PCキーボード_各結果()
    {
        SynthViewModel vm = Create();
        Assert.True(vm.HandleKey(new KeyInput("A", true, false, false, false, false)));
        Assert.Equal(new[] { 60 }, vm.PressedNotes);
        Assert.True(vm.HandleKey(new KeyInput("A", true, true, false, false, false)));    // リピート
        Assert.True(vm.HandleKey(new KeyInput("X", true, false, false, false, false)));   // オクターブ
        Assert.Equal(5, vm.Octave);
        Assert.True(vm.HandleKey(new KeyInput("A", false, false, false, false, false)));
        Assert.Empty(vm.PressedNotes);
        Assert.False(vm.HandleKey(new KeyInput("Q", true, false, false, false, false)));
    }

    [Fact]
    public void PCキーボード_タブ切替ですべて離す()
    {
        SynthViewModel vm = Create();
        vm.HandleKey(new KeyInput("A", true, false, false, false, false));
        vm.HandleKey(new KeyInput("D", true, false, false, false, false));
        vm.ReleasePcKeys();
        Assert.Empty(vm.PressedNotes);
    }

    [Fact]
    public void MIDI_ノート_コントロール_ピッチベンド_プログラム()
    {
        SynthViewModel vm = Create();
        vm.HandleMidi(Midi(MidiMessageType.NoteOn, 64, 127));
        Assert.Equal(new[] { 64 }, vm.PressedNotes);
        vm.HandleMidi(Midi(MidiMessageType.ControlChange, 64, 127));
        vm.HandleMidi(Midi(MidiMessageType.PitchBend, v14: 8191));
        Flush();
        Assert.Contains(_engine.Voices, v => v.Note == 64);
        vm.HandleMidi(Midi(MidiMessageType.NoteOff, 64));
        Assert.Empty(vm.PressedNotes);
        vm.HandleMidi(Midi(MidiMessageType.ProgramChange, 2));
        Assert.Equal(vm.PresetNames[2], vm.SelectedPreset);
    }

    [Fact]
    public void MIDI_画面の更新はUIスレッドへ回す()
    {
        _s.Dispatcher.Immediate = false;
        SynthViewModel vm = Create();
        vm.HandleMidi(Midi(MidiMessageType.NoteOn, 60, 100));
        Assert.Empty(vm.PressedNotes);
        Assert.Single(_s.Dispatcher.Pending);
        _s.Dispatcher.Pending[0]();
        Assert.Equal(new[] { 60 }, vm.PressedNotes);
    }

    [Fact]
    public void MIDIの状態表示()
    {
        _s.MidiInput.CurrentDevice = "鍵盤";
        SynthViewModel vm = Create();
        Assert.Equal("MIDI: 接続中（鍵盤）", vm.MidiStatus);
        Assert.True(vm.IsMidiConnected);
        _s.MidiInput.CurrentDevice = null;
        vm.UpdateMidiStatus();
        Assert.Equal("MIDI: 未接続", vm.MidiStatus);
    }

    [Fact]
    public void オシロスコープの更新()
    {
        SynthViewModel vm = Create();
        float[] before = vm.ScopeSamples;
        vm.UpdateScope();
        Assert.NotSame(before, vm.ScopeSamples);
        Assert.Equal(SynthViewModel.ScopeDisplayLength, vm.ScopeSamples.Length);
    }

    [Fact]
    public void 設定の作成()
    {
        SynthViewModel vm = Create();
        vm.Octave = 3;
        vm.FilterCutoff = 999;
        SynthSettings s = vm.CreateSettings();
        Assert.Equal(BuiltInPresets.DefaultName, s.PresetName);
        Assert.Equal(3, s.Octave);
        Assert.True(s.IsModified);
        Assert.Equal(999, PatchSerializer.FromJson(s.PatchJson)!.FilterCutoff);
    }

    // ---- コード演奏 ----

    [Fact]
    public void コード_選択肢がそろっている()
    {
        Assert.Equal(ChordTypes.All.Count, SynthViewModel.ChordTypeChoices.Count);
        Assert.Equal("メジャー", SynthViewModel.ChordTypeChoices[0].Label);
        Assert.Equal("m7（マイナーセブンス）", SynthViewModel.ChordTypeChoices.Single(c => c.Value == ChordTypes.MinorSeventh).Label);
        Assert.Equal(3, SynthViewModel.ChordInversions.Count);
    }

    [Fact]
    public void コード_初期状態はオフ_メジャー_基本形()
    {
        SynthViewModel vm = Create();
        Assert.False(vm.ChordEnabled);
        Assert.Same(ChordTypes.Major, vm.ChordType);
        Assert.Equal(0, vm.ChordInversion);
        Assert.Equal(string.Empty, vm.CurrentChordName);
    }

    [Fact]
    public void コード_前回の設定を戻す_ない記号はメジャー()
    {
        SynthViewModel vm = Create(new SynthSettings { ChordEnabled = true, ChordSymbol = "m7", ChordInversion = 1 });
        Assert.True(vm.ChordEnabled);
        Assert.Same(ChordTypes.MinorSeventh, vm.ChordType);
        Assert.Equal(1, vm.ChordInversion);
        SynthSettings saved = vm.CreateSettings();
        Assert.True(saved.ChordEnabled);
        Assert.Equal("m7", saved.ChordSymbol);
        Assert.Equal(1, saved.ChordInversion);

        SynthViewModel vm2 = Create(new SynthSettings { ChordSymbol = "ないもの" });
        Assert.Same(ChordTypes.Major, vm2.ChordType);
    }

    [Fact]
    public void コード_設定の変更を通知する_同じ値やnullは何もしない()
    {
        SynthViewModel vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.ChordEnabled = true;
        vm.ChordEnabled = true;
        vm.ChordType = ChordTypes.Seventh;
        vm.ChordType = ChordTypes.Seventh;
        vm.ChordType = null!;
        vm.ChordInversion = 2;
        vm.ChordInversion = 2;
        vm.ChordInversion = 5;          // 丸めて 2 のまま
        Assert.Equal(new[] { nameof(SynthViewModel.ChordEnabled), nameof(SynthViewModel.ChordType), nameof(SynthViewModel.ChordInversion) }, changed);
        Assert.Same(ChordTypes.Seventh, vm.ChordType);
        Assert.False(vm.IsModified);    // 音色ではないため編集中にしない
    }

    [Fact]
    public void コード_画面の鍵盤1つでコードが鳴り_コード名を出す()
    {
        SynthViewModel vm = Create();
        vm.ChordEnabled = true;
        vm.ChordType = ChordTypes.MinorSeventh;
        vm.PressKey(57);
        Assert.Equal(new[] { 57, 60, 64, 67 }, vm.PressedNotes.OrderBy(n => n));
        Assert.Equal("Am7", vm.CurrentChordName);
        Flush();
        Assert.Equal(4, _engine.ActiveVoiceCount);
        vm.ReleaseKey(57);
        Assert.Empty(vm.PressedNotes);
        Assert.Equal("Am7", vm.CurrentChordName);   // 最後に鳴らしたコードを表示したまま
        vm.ChordEnabled = false;
        vm.PressKey(60);
        Assert.Equal(string.Empty, vm.CurrentChordName);
    }

    [Fact]
    public void コード_PCキーボードでも鳴る()
    {
        SynthViewModel vm = Create();
        vm.ChordEnabled = true;
        vm.ChordInversion = 1;
        vm.HandleKey(new KeyInput("A", true, false, false, false, false));
        Assert.Equal(new[] { 64, 67, 72 }, vm.PressedNotes.OrderBy(n => n));
        Assert.Equal("C/E", vm.CurrentChordName);
        vm.ReleasePcKeys();
        Assert.Empty(vm.PressedNotes);
    }

    [Fact]
    public void コード_MIDIでも鳴る_画面の更新はUIスレッドへ()
    {
        _s.Dispatcher.Immediate = false;
        SynthViewModel vm = Create();
        vm.ChordEnabled = true;
        vm.HandleMidi(Midi(MidiMessageType.NoteOn, 62, 100));
        Flush();
        Assert.Equal(3, _engine.ActiveVoiceCount);
        Assert.Empty(vm.PressedNotes);
        _s.Dispatcher.Pending.ForEach(a => a());
        _s.Dispatcher.Pending.Clear();
        Assert.Equal(new[] { 62, 66, 69 }, vm.PressedNotes.OrderBy(n => n));
        Assert.Equal("D", vm.CurrentChordName);
        vm.HandleMidi(Midi(MidiMessageType.NoteOff, 62));
        _s.Dispatcher.Pending.ForEach(a => a());
        Assert.Empty(vm.PressedNotes);
    }
}
