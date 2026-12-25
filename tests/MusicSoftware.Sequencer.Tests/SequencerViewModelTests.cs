using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>SequencerViewModel のテスト。</summary>
public sealed class SequencerViewModelTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext()) { ExportDialogHandler = d => Dialog(d) };

    /// <summary>書き出しダイアログで行う操作（既定は何もせず OK）</summary>
    private Func<ExportDialogViewModel, bool> Dialog { get; set; } = _ => true;

    private FakeSynth Synth(int track = 0) => (FakeSynth)Vm.Player.Snapshot.Tracks[track].Synth;

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    private static KeyInput Key(string key, bool down = true, bool ctrl = false, bool shift = false, bool alt = false, bool repeat = false) =>
        new(key, down, repeat, ctrl, shift, alt);

    private void AddNote(long start = 0, long length = 480, int note = 60)
    {
        Vm.Document.History.Execute(new AddNotesCommand(Vm.Document.SelectedTrack!, new[] { new NoteEvent(start, length, note, 100) }));
    }

    // ───── 作成・設定 ─────

    [Fact]
    public void 作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SequencerViewModel(null!));
    }

    [Fact]
    public void 作成_初期状態()
    {
        Assert.Single(Vm.Tracks);
        Assert.Single(_env.Output.Sources);
        Assert.Same(Vm.Tracks[0], Vm.SelectedTrack);
        Assert.Equal("1/16", Vm.SelectedGrid.Label);
        Assert.Equal(120, Vm.PianoRoll.GridTicks);
        Assert.Equal("無題", Vm.Title);
        Assert.Equal("1:1:000", Vm.PositionText);
        Assert.False(Vm.MetronomeEnabled);
        Assert.True(Vm.CountInEnabled);
        Assert.Equal(new[] { 2, 4, 8, 16 }, Vm.Denominators);
        Assert.IsType<UnsupportedMp3Encoder>(Vm.Mp3Encoder);
        Assert.Equal(string.Empty, Vm.LastExportReport);
        Assert.Equal(8, Vm.Grids.Count);
        Assert.NotNull(Vm.Recorder);
        Assert.Equal(4, Vm.KeyboardOctave);
    }

    [Fact]
    public void 作成_保存した設定を使う_範囲外は直す()
    {
        _env.Settings.Values[ModeIds.Sequencer] = new SequencerSettings { Metronome = true, GridIndex = 99, ExportBits = 8, MetronomeVolume = 0.3f };
        Assert.True(Vm.MetronomeEnabled);
        Assert.Equal("1/32 3連", Vm.SelectedGrid.Label);
        Assert.Equal(0.3f, Vm.Player.MetronomeVolume);
    }

    [Fact]
    public void 設定の保存()
    {
        Vm.MetronomeEnabled = true;
        Vm.CountInEnabled = false;
        Vm.SelectedGrid = Vm.Grids[0];
        Vm.SaveSettings();
        var s = (SequencerSettings)_env.Settings.Values[ModeIds.Sequencer];
        Assert.True(s.Metronome);
        Assert.False(s.CountIn);
        Assert.Equal(0, s.GridIndex);
    }

    [Fact]
    public void グリッド_nullや同じ値は無視()
    {
        GridValue before = Vm.SelectedGrid;
        Vm.SelectedGrid = null!;
        Vm.SelectedGrid = before;
        Assert.Same(before, Vm.SelectedGrid);
        Vm.SelectedGrid = Vm.Grids[4];
        Assert.Equal(320, Vm.PianoRoll.GridTicks);
    }

    [Fact]
    public void テンポ_範囲に丸める_同じ値なら変更なし()
    {
        var names = new List<string?>();
        Vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        Vm.Tempo = 120;
        Assert.False(Vm.Document.IsDirty);
        Vm.Tempo = 999;
        Assert.Equal(300, Vm.Tempo);
        Assert.Equal(300, Vm.Clock.Tempo);
        Assert.True(Vm.Document.IsDirty);
        Assert.Contains(nameof(Vm.Tempo), names);
    }

    [Fact]
    public void 拍子_分子は丸め_分母は不正なら無視()
    {
        Vm.Numerator = 4;
        Assert.False(Vm.Document.IsDirty);
        Vm.Numerator = 0;
        Assert.Equal(1, Vm.Numerator);
        Vm.Denominator = 3;
        Assert.Equal(4, Vm.Denominator);
        Vm.Denominator = 4;
        Vm.Denominator = 8;
        Assert.Equal(8, Vm.Denominator);
        Assert.Equal(240, Vm.Clock.TicksPerBeat);
    }

    [Fact]
    public void ループ_切り替え()
    {
        Vm.LoopEnabled = false;
        Assert.False(Vm.Document.IsDirty);
        Vm.LoopEnabled = true;
        Assert.True(Vm.LoopEnabled);
        Assert.True(Vm.Player.Snapshot.LoopActive);
    }

    [Fact]
    public void ループ範囲_グリッドに丸め_逆順や幅0も直す()
    {
        Vm.SetLoopRange(1930, 500);
        Assert.Equal(480, Vm.Document.Project.Loop.StartTick);
        Assert.Equal(1920, Vm.Document.Project.Loop.EndTick);
        Assert.True(Vm.LoopEnabled);
        Vm.SetLoopRange(-100, 10);
        Assert.Equal(0, Vm.Document.Project.Loop.StartTick);
        Assert.Equal(120, Vm.Document.Project.Loop.EndTick);
        Vm.PianoRoll.GridTicks = 0;
        Vm.SetLoopRange(50, 50);
        Assert.Equal(51, Vm.Document.Project.Loop.EndTick);
    }

    [Fact]
    public void ツール_ラジオボタン用の切り替え()
    {
        Vm.IsPencilTool = true;
        Assert.Equal(EditTool.Pencil, Vm.Tool);
        Assert.True(Vm.IsPencilTool);
        Vm.IsSelectTool = false;
        Assert.Equal(EditTool.Pencil, Vm.Tool);
        Vm.IsEraserTool = true;
        Assert.True(Vm.IsEraserTool);
        Assert.False(Vm.IsSelectTool);
        Vm.IsSelectTool = true;
        Assert.Equal(EditTool.Select, Vm.PianoRoll.Tool);
    }

    [Fact]
    public void PCキーボードのオクターブ_範囲に丸める()
    {
        Vm.KeyboardOctave = -5;
        Assert.Equal(0, Vm.KeyboardOctave);
        Vm.KeyboardOctave = 20;
        Assert.Equal(8, Vm.KeyboardOctave);
    }

    // ───── トラック ─────

    [Fact]
    public void トラック_追加は上限まで_削除は1つ残す()
    {
        Assert.False(Vm.RemoveTrackCommand.CanExecute(null));
        Assert.False(Vm.RemoveTrack());
        for (int i = 1; i < SequencerProject.MaxTracks; i++)
        {
            Assert.True(Vm.AddTrack());
        }

        Assert.Equal(SequencerProject.MaxTracks, Vm.Tracks.Count);
        Assert.Same(Vm.Tracks[^1], Vm.SelectedTrack);
        Assert.Equal($"トラック {SequencerProject.MaxTracks}", Vm.Tracks[^1].Name);
        Assert.False(Vm.AddTrackCommand.CanExecute(null));
        Assert.False(Vm.AddTrack());
        Assert.Contains("32 個まで", _env.Status.Messages[^1]);

        Assert.True(Vm.RemoveTrack());
        Assert.Equal(SequencerProject.MaxTracks - 1, Vm.Tracks.Count);
        Assert.Equal(SequencerProject.MaxTracks, _env.Factory.Created.Count);
        Assert.True(_env.Factory.Created[^1].Disposed);
        Vm.Undo();
        Assert.Equal(SequencerProject.MaxTracks, Vm.Tracks.Count);
    }

    [Fact]
    public void トラック_トラックがなければ削除しない()
    {
        Vm.Document.Load(new SequencerProject(), null);
        Assert.Null(Vm.SelectedTrack);
        Assert.False(Vm.RemoveTrack());
    }

    [Fact]
    public void トラック_選択の変更とミュート()
    {
        Vm.AddTrack();
        Vm.SelectedTrack = null;
        Assert.Same(Vm.Tracks[1], Vm.SelectedTrack);
        Vm.SelectedTrack = Vm.Tracks[0];
        Assert.Equal(0, Vm.Document.SelectedTrackIndex);
        Vm.Tracks[1].Mute = true;
        Assert.False(Vm.Player.Snapshot.Tracks[1].Audible);
        Assert.True(Vm.Document.IsDirty);
    }

    [Fact]
    public void トラック設定_名前_音色_ドラム()
    {
        TrackViewModel t = Vm.Tracks[0];
        Assert.Throws<ArgumentNullException>(() => Vm.ApplyTrackSettings(null!, "x", null, false));
        Vm.ApplyTrackSettings(t, "  メロディ ", "ピアノ", true);
        Assert.Equal("メロディ", t.Name);
        Assert.True(t.IsDrum);
        Assert.Equal("ピアノ", Synth().PresetName);
        Assert.True(Vm.Document.IsDirty);

        Vm.ApplyTrackSettings(t, " ", "ピアノ", false);
        Assert.Equal("メロディ", t.Name);
        Vm.ApplyTrackSettings(t, "a", null, false);
        Assert.Null(t.Model.InstrumentPreset);
        Assert.Equal("ピアノ", Synth().PresetName);
    }

    [Fact]
    public void トラック設定_楽器のないトラックでも落ちない()
    {
        var other = new TrackViewModel(new SequencerTrack(), 9, new UndoHistory());
        Vm.ApplyTrackSettings(other, "x", "ピアノ", false);
        Assert.Equal("ピアノ", other.Model.InstrumentPreset);
        Assert.Empty(Vm.GetPresetNames(other));
        // シンセ・サンプラーの音色（偽の楽器は3つ）のあとにドラムの音色が続く
        IReadOnlyList<string> names = Vm.GetPresetNames(Vm.Tracks[0]);
        Assert.Equal(new[] { "既定", "ピアノ", "ベース" }, names.Take(3));
        Assert.Equal(Vm.Drums.PresetNames, names.Skip(3));
        Assert.Throws<ArgumentNullException>(() => Vm.GetPresetNames(null!));
    }

    // ───── 題名・元に戻す ─────

    [Fact]
    public void 題名と元に戻すの表示()
    {
        Assert.Equal("元に戻す", Vm.UndoText);
        Assert.Equal("やり直し", Vm.RedoText);
        Assert.False(Vm.UndoCommand.CanExecute(null));
        AddNote();
        Assert.Equal("無題 *", Vm.Title);
        Assert.Equal("元に戻す：ノートの追加", Vm.UndoText);
        Assert.True(Vm.UndoCommand.CanExecute(null));
        Assert.True(Vm.Undo());
        Assert.Equal("やり直し：ノートの追加", Vm.RedoText);
        Assert.True(Vm.RedoCommand.CanExecute(null));
        Assert.True(Vm.Redo());
    }

    // ───── ファイル ─────

    [Fact]
    public void 新規_未保存の変更があれば確認()
    {
        AddNote();
        _env.Dialogs.ConfirmResults.Enqueue(false);
        Assert.False(Vm.New());
        Assert.Single(Vm.Document.SelectedTrack!.Notes);
        _env.Dialogs.ConfirmResults.Enqueue(true);
        Assert.True(Vm.New());
        Assert.Empty(Vm.Document.SelectedTrack!.Notes);
        Assert.Equal("「無題」への変更を保存しますか？\n保存しないと変更は失われます。", _env.Dialogs.Confirms[^1]);
        Assert.True(Vm.New());
    }

    /// <summary>
    /// 保存していない変更があるときの3択（docs/tests/保存確認_テスト仕様書.md の表 A）。
    /// 「保存する」は保存先を選んだかで結果が変わる。続けられたときだけ新しいプロジェクトになる。
    /// </summary>
    [Theory]
    [InlineData(SaveChoice.Cancel, false, false, false)]
    [InlineData(SaveChoice.DontSave, false, true, false)]
    [InlineData(SaveChoice.Save, false, false, false)]   // 保存先を選ばなかった
    [InlineData(SaveChoice.Save, true, true, true)]
    public void 新規_保存する_保存しない_キャンセル(SaveChoice choice, bool pickPath, bool expected, bool saved)
    {
        AddNote();
        string path = _dir.File("a.msproj");
        _env.Dialogs.SaveAnswers.Enqueue(choice);
        if (pickPath)
        {
            _env.Dialogs.SaveResults.Enqueue(path);
        }

        Assert.Equal(expected, Vm.New());
        Assert.Equal(saved, File.Exists(path));
        Assert.Equal(expected ? 0 : 1, Vm.Document.SelectedTrack!.Notes.Count);
        Assert.Single(_env.Dialogs.SaveQuestions);
    }

    [Fact]
    public void 未保存の名前_無題かファイル名_変更がなければnull()
    {
        Assert.Null(Vm.UnsavedName);
        Assert.True(Vm.ConfirmSaveChanges());
        Assert.Empty(_env.Dialogs.Confirms);
        AddNote();
        Assert.Equal("無題", Vm.UnsavedName);
        string path = _dir.File("曲A.msproj");
        _env.Dialogs.SaveResults.Enqueue(path);
        Assert.True(Vm.Save());
        Assert.Null(Vm.UnsavedName);
        AddNote(960);
        Assert.Equal("曲A", Vm.UnsavedName);

        // 保存先が決まっていれば「保存する」でそのまま上書きする
        _env.Dialogs.SaveAnswers.Enqueue(SaveChoice.Save);
        Assert.True(Vm.ConfirmSaveChanges());
        Assert.Equal("「曲A」への変更を保存しますか？\n保存しないと変更は失われます。", _env.Dialogs.SaveQuestions[^1]);
        Assert.Null(Vm.UnsavedName);
    }

    [Fact]
    public void 保存と開く()
    {
        string path = _dir.File("曲.msproj");
        AddNote();
        Vm.Tempo = 100;

        // 未保存なので名前を付けて保存（キャンセル）
        Assert.False(Vm.Save());
        Assert.Equal("無題.msproj", _env.Dialogs.SaveDefaultNames[^1]);
        _env.Dialogs.SaveResults.Enqueue(path);
        Assert.True(Vm.Save());
        Assert.Equal("曲", Vm.Title);
        Assert.Contains("保存しました", _env.Status.Messages[^1]);

        // 2回目は上書き
        AddNote(960);
        Assert.True(Vm.Save());
        Assert.Equal("曲.mid", SaveDefaultAfterMidiCancel());

        Assert.True(Vm.New());
        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        Assert.True(Vm.Open());
        Assert.Equal(2, Vm.Document.SelectedTrack!.Notes.Count);
        Assert.Equal(100, Vm.Tempo);
        Assert.Equal(path, Vm.Document.FilePath);
        Assert.Contains("開きました", _env.Status.Messages[^1]);
    }

    private string SaveDefaultAfterMidiCancel()
    {
        Vm.ExportMidi();
        return _env.Dialogs.SaveDefaultNames[^1];
    }

    [Fact]
    public void 開く_確認でいいえ_選択キャンセル_壊れたファイル()
    {
        AddNote();
        _env.Dialogs.ConfirmResults.Enqueue(false);
        Assert.False(Vm.Open());

        Vm.Document.MarkSaved("x");
        Assert.False(Vm.Open());

        string broken = _dir.File("broken.msproj");
        File.WriteAllText(broken, "{ 壊れている");
        _env.Dialogs.OpenResults.Enqueue(new[] { broken });
        Assert.False(Vm.Open());
        Assert.Contains("プロジェクトを開けませんでした。", _env.Dialogs.Errors[^1]);
        Assert.StartsWith("W ", _env.Logger.Lines[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void 保存_書けない場所はエラー()
    {
        _env.Dialogs.SaveResults.Enqueue(Path.Combine(_dir.Path, "ない", "a.msproj"));
        Assert.False(Vm.SaveAs());
        Assert.Contains("保存できませんでした。", _env.Dialogs.Errors[^1]);
    }

    [Fact]
    public void MIDI_書き出して読み込む()
    {
        string path = _dir.File("a.mid");
        AddNote(0, 480, 64);
        _env.Dialogs.SaveResults.Enqueue(path);
        Assert.True(Vm.ExportMidi());
        Assert.Contains("MIDI に書き出しました", _env.Status.Messages[^1]);
        Assert.DoesNotContain("共有", _env.Status.Messages[^1]);

        _env.Dialogs.ConfirmResults.Enqueue(true);
        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        Assert.True(Vm.ImportMidi());
        Assert.Equal(64, Vm.Document.SelectedTrack!.Notes[0].Note);
        Assert.Null(Vm.Document.FilePath);
        Assert.DoesNotContain("上限", _env.Status.Messages[^1]);
    }

    [Fact]
    public void MIDI_読み込み_上限を超えたトラックは知らせる()
    {
        var p = new SequencerProject();
        for (int i = 0; i < SequencerProject.MaxTracks + 1; i++)
        {
            p.Tracks.Add(new SequencerTrack());
            p.Tracks[i].Notes.Add(new NoteEvent(0, 10, 60, 100));
        }

        string path = _dir.File("many.mid");
        using (FileStream s = File.Create(path))
        {
            MidiFileConverter.Export(p, s);
        }

        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        Assert.True(Vm.ImportMidi());
        Assert.Contains("1 トラックは読み込んでいません", _env.Status.Messages[^1]);
    }

    [Fact]
    public void MIDI_確認でいいえ_キャンセル_壊れたファイル_書けない場所()
    {
        AddNote();
        _env.Dialogs.ConfirmResults.Enqueue(false);
        Assert.False(Vm.ImportMidi());
        _env.Dialogs.ConfirmResults.Enqueue(true);
        Assert.False(Vm.ImportMidi());

        string broken = _dir.File("broken.mid");
        File.WriteAllBytes(broken, new byte[] { 1, 2, 3 });
        Vm.Document.MarkSaved("x");
        _env.Dialogs.OpenResults.Enqueue(new[] { broken });
        Assert.False(Vm.ImportMidi());
        Assert.Contains("MIDI ファイルを読み込めませんでした。", _env.Dialogs.Errors[^1]);

        Assert.False(Vm.ExportMidi());
        _env.Dialogs.SaveResults.Enqueue(Path.Combine(_dir.Path, "ない", "a.mid"));
        Assert.False(Vm.ExportMidi());
        Assert.Contains("MIDI ファイルに書き出せませんでした。", _env.Dialogs.Errors[^1]);
    }

    // ───── WAV 書き出し ─────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WAV_書き出し_終わったらプレイヤーで開くか尋ねる(bool open)
    {
        var log = new TaskLog(_env.Tasks);
        string path = _dir.File("a.wav");
        AddNote();
        Dialog = d =>
        {
            d.Format = d.Formats.First(f => f.Value == AudioFormat.Wav24);
            return true;
        };
        _env.Dialogs.SaveResults.Enqueue(path);
        _env.Dialogs.ConfirmResults.Enqueue(open);
        Assert.True(await Vm.ExportAudioAsync());
        Assert.True(File.Exists(path));
        Assert.False(Vm.IsExporting);
        Assert.Equal(1, Vm.ExportProgress);
        Assert.True(_env.Dispatcher.Posted > 0);
        Assert.Equal("無題.wav", _env.Dialogs.SaveDefaultNames[^1]);
        Assert.Equal(open, _env.Playlist.Calls.Count == 1);
        Assert.Equal(open ? ModeIds.Player : ModeIds.Sequencer, _env.Navigator.CurrentModeId);
        if (open)
        {
            Assert.Equal(new[] { path }, _env.Playlist.Calls[0].Files);
            Assert.True(_env.Playlist.Calls[0].PlayNow);
        }
        Assert.Contains(log.Texts, t => t.StartsWith("書き出し ", StringComparison.Ordinal) && t.EndsWith('%'));   // ステータスバー・タスクバーに出す（Issue #181）
        Assert.Equal(new[] { "書き出し" }, log.Completed);
        Assert.Empty(_env.Tasks.Running);
    }

    [Fact]
    public async Task WAV_保存先を選ばなければ何もしない()
    {
        var log = new TaskLog(_env.Tasks);
        Assert.False(await Vm.ExportAudioAsync());
        Assert.False(Vm.IsExporting);
        Assert.Empty(log.Texts);   // 始めないので出さない
    }

    [Fact]
    public async Task WAV_書けない場所はエラー()
    {
        var log = new TaskLog(_env.Tasks);
        _env.Dialogs.SaveResults.Enqueue(Path.Combine(_dir.Path, "ない", "a.wav"));
        Assert.False(await Vm.ExportAudioAsync());
        Assert.Contains("書き出せませんでした。", _env.Dialogs.Errors[^1]);
        Assert.True(log.Showed("書き出し"));
        Assert.Empty(log.Completed);   // 失敗では終わりを知らせない
        Assert.Empty(_env.Tasks.Running);
    }

    [Fact]
    public async Task WAV_書き出し中は重ねて始めない_中止できる()
    {
        var gate = new ManualResetEventSlim(false);
        var factory = new BlockingFactory(gate);
        var env = new TestEnvironment();
        var context = env.CreateContext();
        using var vm = new SequencerViewModel(new Audio.Modes.ModeContext
        {
            Dispatcher = context.Dispatcher,
            Dialogs = context.Dialogs,
            Settings = context.Settings,
            Logger = context.Logger,
            Status = context.Status,
            Tasks = env.Tasks,
            Navigator = context.Navigator,
            AudioOutput = context.AudioOutput,
            AudioInput = context.AudioInput,
            MidiInput = context.MidiInput,
            SynthesizerFactory = factory,
            PlaylistSink = context.PlaylistSink,
        });
        vm.ExportDialogHandler = _ => true;
        var log = new TaskLog(env.Tasks);
        string path = _dir.File("c.wav");
        env.Dialogs.SaveResults.Enqueue(path);
        factory.Block = true;
        Task<bool> first = vm.ExportAudioAsync();
        Assert.True(vm.IsExporting);
        Assert.False(vm.ExportAudioCommand.CanExecute(null));
        Assert.False(await vm.ExportAudioAsync());
        vm.CancelExportCommand.Execute(null);
        gate.Set();
        Assert.False(await first);
        Assert.Contains("中止しました", env.Status.Messages[^1]);
        Assert.False(File.Exists(path));
        Assert.True(vm.ExportAudioCommand.CanExecute(null));
        Assert.True(log.Showed("書き出し"));
        Assert.Empty(log.Completed);   // 中止では終わりを知らせない
        Assert.Empty(env.Tasks.Running);
    }

    [Fact]
    public async Task WAV_書き出し中に破棄すると中止する()
    {
        var gate = new ManualResetEventSlim(false);
        var factory = new BlockingFactory(gate) { Block = true };
        var env = new TestEnvironment();
        var context = env.CreateContext();
        var vm = new SequencerViewModel(new Audio.Modes.ModeContext
        {
            Dispatcher = context.Dispatcher,
            Dialogs = context.Dialogs,
            Settings = context.Settings,
            Logger = context.Logger,
            Status = context.Status,
            Navigator = context.Navigator,
            AudioOutput = context.AudioOutput,
            AudioInput = context.AudioInput,
            MidiInput = context.MidiInput,
            SynthesizerFactory = new SineFallback(factory),
            PlaylistSink = context.PlaylistSink,
        });
        vm.ExportDialogHandler = _ => true;
        env.Dialogs.SaveResults.Enqueue(_dir.File("d.wav"));
        Task<bool> task = vm.ExportAudioAsync();
        vm.Dispose();
        gate.Set();
        Assert.False(await task);
    }

    /// <summary>画面用の楽器はすぐ作り、書き出し用（2回目以降）は止める。</summary>
    private sealed class SineFallback(BlockingFactory inner) : ISynthesizerFactory
    {
        private int _count;

        public ISynthesizer Create(string? presetName = null) =>
            Interlocked.Increment(ref _count) == 1 ? new FakeSynth(presetName) : inner.Create(presetName);
    }

    [Fact]
    public void WAV_書き出し中でなければ中止は何もしない()
    {
        Vm.CancelExport();
        Vm.ExportAudioCommand.Execute(null);
        Assert.False(Vm.IsExporting);
    }

    // ───── 書き出しダイアログ・ステム・マスタリング補助 ─────

    [Fact]
    public async Task 書き出し_ダイアログを出せないときやキャンセルは何もしない()
    {
        Vm.ExportDialogHandler = null;
        Assert.False(await Vm.ExportAudioAsync());
        Vm.ExportDialogHandler = _ => false;
        Assert.False(await Vm.ExportAudioAsync());
        Assert.Empty(_env.Dialogs.SaveDefaultNames);
        Assert.Null(((SequencerSettings?)(_env.Settings.Values.GetValueOrDefault(ModeIds.Sequencer)))?.ExportFormat);
    }

    [Fact]
    public async Task 書き出し_書き出せない設定なら何もしない()
    {
        // ノートがないのにステムを選んだ
        Dialog = d =>
        {
            d.Stems = true;
            return true;
        };
        Assert.False(await Vm.ExportAudioAsync());
        Assert.Empty(_env.Dialogs.SaveDefaultNames);
    }

    [Fact]
    public async Task 書き出し_ダイアログの選択を保存し_形式に合う名前とフィルターで尋ねる()
    {
        Vm.Mp3Encoder = new FakeMp3Encoder();
        Dialog = d =>
        {
            Assert.True(d.Formats.Count == 6);
            d.Format = d.Formats.First(f => f.Value == AudioFormat.Mp3);
            return true;
        };
        Assert.False(await Vm.ExportAudioAsync());
        Assert.Equal("無題.mp3", _env.Dialogs.SaveDefaultNames[^1]);
        Assert.StartsWith("MP3", _env.Dialogs.SaveFilters[^1]);
        Vm.SaveSettings();
        Assert.Equal("Mp3", ((SequencerSettings)_env.Settings.Values[ModeIds.Sequencer]).ExportFormat);
    }

    [Fact]
    public async Task 書き出し_ステムはフォルダを選ぶ_選ばなければ何もしない()
    {
        var log = new TaskLog(_env.Tasks);
        AddNote();
        Dialog = d =>
        {
            d.Stems = true;
            return true;
        };
        Assert.False(await Vm.ExportAudioAsync());
        _env.Dialogs.FolderResults.Enqueue(_dir.Path);
        Assert.True(await Vm.ExportAudioAsync());
        Assert.True(File.Exists(_dir.File("無題_01_トラック 1.wav")));
        Assert.Contains("ステムを 1 個書き出しました", _env.Status.Messages[^1]);
        Assert.Equal(1, Vm.ExportProgress);
        Assert.Empty(_env.Dialogs.Confirms);
        Assert.Equal(new[] { "書き出し" }, log.Completed);
    }

    [Fact]
    public async Task 書き出し_マスタリング補助の結果を確認に出す()
    {
        AddNote();
        Dialog = d =>
        {
            d.MasteringEnabled = true;
            d.Amount = 100;
            return true;
        };
        Vm.DitherSeed = 1;
        _env.Dialogs.SaveResults.Enqueue(_dir.File("m.wav"));
        _env.Dialogs.ConfirmResults.Enqueue(false);
        Assert.True(await Vm.ExportAudioAsync());
        Assert.StartsWith("マスタリング補助：", Vm.LastExportReport);
        Assert.Contains(Vm.LastExportReport, _env.Dialogs.Confirms[^1]);
        Assert.Contains("プレイヤーで開きますか", _env.Dialogs.Confirms[^1]);
    }

    [Fact]
    public void 結果の文_マスタリングなし_あり_無音()
    {
        var a = new AudioAnalysis(-20.04, -3.21, 0, 0);
        Assert.Equal("音量：-20.0 LUFS（ピーク -3.2 dBFS）", SequencerViewModel.BuildReport(new MixExportResult("a", 1, a, null, null, 0, 0, 0)));

        var plan = new MasteringPlan(1.5, -2, -14, 2, -14, -1);
        var after = new AudioAnalysis(-14.1, -1, 0, 0);
        Assert.Equal(
            "マスタリング補助：-20.0 LUFS（ピーク -3.2 dBFS） → -14.1 LUFS（ピーク -1.0 dBFS）\n低域 +1.5dB、高域 -2.0dB、コンプ 最大 0.5dB、音量 +5.9dB、リミッター 最大 0.0dB",
            SequencerViewModel.BuildReport(new MixExportResult("a", 1, a, after, plan, 5.94, 0.5, 0)));

        var silent = new AudioAnalysis(double.NegativeInfinity, double.NegativeInfinity, 0, 0);
        Assert.Equal("音量：無音", SequencerViewModel.BuildReport(new MixExportResult("a", 1, silent, null, null, 0, 0, 0)));

        // 計画はあるが後の解析がない（通常は起きない）ときはマスタリングなしの表示
        Assert.Equal("音量：無音", SequencerViewModel.BuildReport(new MixExportResult("a", 1, silent, null, plan, 0, 0, 0)));
        Assert.StartsWith("マスタリング補助：無音 → 無音\n低域 0.0dB", SequencerViewModel.BuildReport(new MixExportResult("a", 1, silent, silent, new MasteringPlan(0, 0, 0, 1, double.NegativeInfinity, -1), 0, 0, 0)));
    }

    private sealed class BlockingFactory(ManualResetEventSlim gate) : ISynthesizerFactory
    {
        public bool Block { get; set; }

        public ISynthesizer Create(string? presetName = null)
        {
            if (Block)
            {
                gate.Wait();
            }

            return new FakeSynth(presetName);
        }
    }

    // ───── 再生・録音 ─────

    [Fact]
    public void 再生と停止_先頭へ_移動()
    {
        AddNote(0, 4800);
        Vm.TogglePlay();
        Assert.True(Vm.IsPlaying);
        Vm.Player.Read(new float[48000]);
        Vm.RefreshPosition();
        Assert.Equal(480, Vm.PositionTick);
        Assert.Equal("1:2:000", Vm.PositionText);
        Vm.TogglePlay();
        Assert.False(Vm.IsPlaying);
        Assert.Equal(480, Vm.PositionTick);
        Vm.Rewind();
        Assert.Equal(0, Vm.PositionTick);
        Vm.Seek(1920);
        Assert.Equal("2:1:000", Vm.PositionText);
        Vm.SetLoopRange(960, 1920);
        Vm.Rewind();
        Assert.Equal(960, Vm.PositionTick);
    }

    [Fact]
    public void 再生_出力先のスピーカーがなければメッセージを出して再生しない()
    {
        AddNote(0, 4800);
        _env.Output.IsDeviceOpen = false;
        Vm.TogglePlay();
        Assert.False(Vm.IsPlaying);
        Assert.Equal(Audio.Modes.OutputDeviceCheck.Message, Assert.Single(_env.Dialogs.Errors));

        // 選び直せば再生できる
        _env.Output.IsDeviceOpen = true;
        Vm.TogglePlay();
        Assert.True(Vm.IsPlaying);
        Assert.Single(_env.Dialogs.Errors);
    }

    [Fact]
    public void 録音_カウントインつき_止めるとノートを加える_元に戻せる()
    {
        Vm.ToggleRecord();
        Assert.True(Vm.IsRecording);
        Assert.True(Vm.IsPlaying);
        Assert.Equal(-1920, Vm.Player.PositionTick);
        Vm.Player.Read(new float[(1920 + 480) * 50 * 2]);
        Vm.NoteInput(60, 100, true);
        Vm.Player.Read(new float[480 * 50 * 2]);
        Vm.NoteInput(60, 0, false);
        Vm.ToggleRecord();
        Assert.False(Vm.IsRecording);
        Assert.False(Vm.IsPlaying);
        NoteEvent n = Assert.Single(Vm.Document.SelectedTrack!.Notes);
        Assert.Equal((480L, 480L), (n.StartTick, n.LengthTicks));
        Assert.Equal("録音", Vm.Document.History.UndoName);
        Assert.Contains("1 個のノートを録音しました。", _env.Status.Messages[^1]);
    }

    [Fact]
    public void 録音_カウントインなし_再生中から始める_何も弾かなければ何も加えない()
    {
        Vm.CountInEnabled = false;
        AddNote(0, 9600);
        Vm.TogglePlay();
        Vm.ToggleRecord();
        Assert.Equal(0, Vm.Player.PositionTick);
        Vm.StopTransport();
        Assert.Single(Vm.Document.SelectedTrack!.Notes);
        Assert.Equal("ノートの追加", Vm.Document.History.UndoName);
    }

    [Fact]
    public void 録音_トラックがなければ始めない()
    {
        Vm.Document.Load(new SequencerProject(), null);
        Vm.ToggleRecord();
        Assert.False(Vm.IsRecording);
    }

    [Fact]
    public void 録音中に読み込みをしたら録音をやめる()
    {
        Vm.ToggleRecord();
        Vm.Document.Load(SequencerProject.CreateDefault(), null);
        Assert.False(Vm.IsRecording);
        Assert.False(Vm.Recorder.IsRecording);
    }

    [Fact]
    public void 録音中にトラックがなくなったらノートは捨てる()
    {
        Vm.ToggleRecord();
        Vm.NoteInput(60, 100, true);
        Vm.Document.History.Execute(new Editing.RemoveTrackCommand(Vm.Document.Project, Vm.Document.Project.Tracks[0]));
        Vm.StopTransport();
        Assert.False(Vm.IsRecording);
    }

    [Fact]
    public void 鍵盤の入力_選択中のトラックの楽器で鳴らす()
    {
        Vm.NoteInput(60, 127, true);
        Assert.Contains("on 60 1.00", Synth().Log);
        Vm.NoteInput(60, 0, false);
        Assert.Contains("off 60", Synth().Log);
        Vm.NoteInput(128, 100, true);
        Vm.NoteInput(-1, 100, true);
        Assert.Equal(2, Synth().Log.Count);

        Vm.Document.Load(new SequencerProject(), null);
        Vm.NoteInput(60, 100, true);
    }

    [Fact]
    public void MIDIキーボード_ノート_コントロール_ピッチベンド()
    {
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.NoteOn, 0, 60, 64, 0, 0));
        Assert.Contains(60, Synth().On);
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.NoteOn, 0, 60, 0, 0, 0));
        Assert.DoesNotContain(60, Synth().On);
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.NoteOn, 0, 62, 64, 0, 0));
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.NoteOff, 0, 62, 0, 0, 0));
        Assert.Empty(Synth().On);
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.ControlChange, 0, 64, 127, 0, 0));
        Assert.Equal(1f, Synth().Controls[64]);
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.PitchBend, 0, 0, 0, 4096, 0));
        Assert.Equal(1f, Synth().PitchBend);
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.ProgramChange, 0, 5, 0, 0, 0));

        // 楽器がなければ何もしない
        Vm.Document.Load(new SequencerProject(), null);
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.ControlChange, 0, 64, 127, 0, 0));
        Vm.OnMidiMessage(new MidiMessage(MidiMessageType.PitchBend, 0, 0, 0, 4096, 0));
    }

    [Fact]
    public void 試し弾き_停止中だけ鳴らす()
    {
        Vm.IsPencilTool = true;
        Vm.PianoRoll.MouseDown(10, 290, false);
        Assert.Contains("on 60 0.79", Synth().Log);
        Vm.PianoRoll.MouseUp();
        Assert.Contains("off 60", Synth().Log);

        Vm.TogglePlay();
        Synth().Log.Clear();
        Vm.PianoRoll.MouseDown(100, 290, false);
        Vm.PianoRoll.MouseUp();
        Assert.DoesNotContain(Synth().Log, l => l.StartsWith("on", StringComparison.Ordinal));
    }

    [Fact]
    public void 試し弾き_楽器がまだないトラックでは何もしない()
    {
        // トラックなしで読み込んだ後、履歴を通さずにトラックを足して選ぶ（楽器はまだ作られていない）
        Vm.Document.Load(new SequencerProject(), null);
        int created = _env.Factory.Created.Count;
        Vm.Document.Project.Tracks.Add(new SequencerTrack());
        Vm.Document.SelectedTrackIndex = 0;
        Assert.Null(Vm.SelectedTrack);
        Vm.IsPencilTool = true;
        Vm.PianoRoll.MouseDown(10, 290, false);
        Assert.Equal(created, _env.Factory.Created.Count);
        Assert.All(_env.Factory.Created, synth => Assert.DoesNotContain(60, synth.On));

        // ノートを置き終えると楽器が作られる
        Vm.PianoRoll.MouseUp();
        Assert.Equal(created + 1, _env.Factory.Created.Count);
    }

    [Fact]
    public void 楽器の作り直し()
    {
        FakeSynth old = Synth();
        Vm.RecreateSynths();
        Assert.True(old.Disposed);
        Assert.NotSame(old, Synth());
    }

    [Fact]
    public void 破棄_2回呼んでもよい()
    {
        FakeSynth s = Synth();
        Vm.Dispose();
        Vm.Dispose();
        Assert.True(s.Disposed);
        Assert.Empty(_env.Output.Sources);
    }

    // ───── キー入力 ─────

    [Fact]
    public void キー_null_Altは処理しない()
    {
        Assert.Throws<ArgumentNullException>(() => Vm.HandleKey(null!));
        Assert.False(Vm.HandleKey(Key("Z", alt: true)));
    }

    [Fact]
    public void キー_Ctrlの組み合わせ()
    {
        AddNote();
        Assert.True(Vm.HandleKey(Key("Z", ctrl: true)));
        Assert.Empty(Vm.Document.SelectedTrack!.Notes);
        Assert.True(Vm.HandleKey(Key("Y", ctrl: true)));
        Assert.Single(Vm.Document.SelectedTrack!.Notes);
        Vm.HandleKey(Key("Z", ctrl: true));
        Assert.True(Vm.HandleKey(Key("Z", ctrl: true, shift: true)));
        Assert.Single(Vm.Document.SelectedTrack!.Notes);
        Assert.True(Vm.HandleKey(Key("A", ctrl: true)));
        Assert.Single(Vm.PianoRoll.Selection);
        Assert.True(Vm.HandleKey(Key("C", ctrl: true)));
        Assert.True(Vm.HandleKey(Key("V", ctrl: true)));
        Assert.Equal(2, Vm.Document.SelectedTrack!.Notes.Count);
        Assert.True(Vm.HandleKey(Key("X", ctrl: true)));
        Assert.Single(Vm.Document.SelectedTrack!.Notes);
        Assert.False(Vm.HandleKey(Key("S", ctrl: true)));   // 保存はシェルのファイルメニュー（Ctrl+S）から SequencerModule を通して行う
        Assert.False(Vm.HandleKey(Key("Q", ctrl: true)));
        Assert.False(Vm.HandleKey(Key("Z", down: false, ctrl: true)));
    }

    [Fact]
    public void キー_PCキーボードで演奏_押し続けの繰り返しは無視()
    {
        Assert.True(Vm.HandleKey(Key("A")));
        Assert.Contains(60, Synth().On);
        Assert.True(Vm.HandleKey(Key("A", repeat: true)));
        Assert.True(Vm.HandleKey(Key("A", down: false)));
        Assert.Empty(Synth().On);
        Assert.Equal(2, Synth().Log.Count);
        Assert.True(Vm.HandleKey(Key("X")));
        Assert.True(Vm.HandleKey(Key("P")));
        Assert.Contains(72 + 15, Synth().On);
        Assert.True(Vm.HandleKey(Key("Z")));
        Assert.Equal(4, Vm.KeyboardOctave);
    }

    [Fact]
    public void キー_再生_削除_先頭_クオンタイズ_矢印_Esc()
    {
        AddNote(10, 100, 60);
        Assert.True(Vm.HandleKey(Key("Space")));
        Assert.True(Vm.IsPlaying);
        Assert.True(Vm.HandleKey(Key("Space")));
        Assert.True(Vm.HandleKey(Key("Home")));
        Assert.True(Vm.HandleKey(Key("Q")));
        NoteEvent n = Vm.Document.SelectedTrack!.Notes[0];
        Assert.Equal(0, n.StartTick);
        Vm.PianoRoll.SelectAll();
        Assert.True(Vm.HandleKey(Key("Up")));
        Assert.Equal(61, n.Note);
        Assert.True(Vm.HandleKey(Key("Up", shift: true)));
        Assert.Equal(73, n.Note);
        Assert.True(Vm.HandleKey(Key("Down", shift: true)));
        Assert.True(Vm.HandleKey(Key("Down")));
        Assert.Equal(60, n.Note);
        Assert.True(Vm.HandleKey(Key("Right")));
        Assert.Equal(120, n.StartTick);
        Assert.True(Vm.HandleKey(Key("Left")));
        Assert.Equal(0, n.StartTick);
        Assert.True(Vm.HandleKey(Key("Escape")));
        Assert.Empty(Vm.PianoRoll.Selection);
        Vm.PianoRoll.SelectAll();
        Assert.True(Vm.HandleKey(Key("Delete")));
        Assert.Empty(Vm.Document.SelectedTrack!.Notes);
        Assert.True(Vm.HandleKey(Key("Back")));
        Assert.False(Vm.HandleKey(Key("F5")));
        Assert.False(Vm.HandleKey(Key("Space", down: false)));
    }

    // ───── コマンド ─────

    [Fact]
    public void コマンドから各操作を呼ぶ()
    {
        _env.Dialogs.ConfirmResults.Enqueue(true);
        AddNote();
        Vm.SelectAllCommand.Execute(null);
        Vm.CopyCommand.Execute(null);
        Vm.PasteCommand.Execute(null);
        Vm.CutCommand.Execute(null);
        Vm.UndoCommand.Execute(null);
        Vm.RedoCommand.Execute(null);
        Vm.QuantizeCommand.Execute(null);
        Vm.SelectAllCommand.Execute(null);
        Vm.DeleteCommand.Execute(null);
        Assert.Empty(Vm.Document.SelectedTrack!.Notes);
        Vm.PlayCommand.Execute(null);
        Vm.StopCommand.Execute(null);
        Vm.RewindCommand.Execute(null);
        Vm.RecordCommand.Execute(null);
        Vm.RecordCommand.Execute(null);
        Vm.AddTrackCommand.Execute(null);
        Vm.RemoveTrackCommand.Execute(null);
        Vm.SaveCommand.Execute(null);
        Vm.SaveAsCommand.Execute(null);
        Vm.ExportMidiCommand.Execute(null);
        Vm.OpenCommand.Execute(null);
        Vm.ImportMidiCommand.Execute(null);
        Vm.NewCommand.Execute(null);
        Assert.False(Vm.IsPlaying);
    }

    [Theory]
    [InlineData(typeof(IOException), true)]
    [InlineData(typeof(UnauthorizedAccessException), true)]
    [InlineData(typeof(InvalidDataException), true)]
    [InlineData(typeof(System.Text.Json.JsonException), true)]
    [InlineData(typeof(NotSupportedException), true)]
    [InlineData(typeof(ArgumentException), true)]
    [InlineData(typeof(InvalidOperationException), false)]
    public void ファイルのエラーの判定(Type type, bool expected)
    {
        Assert.Equal(expected, SequencerViewModel.IsFileError((Exception)Activator.CreateInstance(type)!));
    }

    // ───── コード・キー ─────

    [Fact]
    public void コード名_読めればピアノロールに渡す_読めなければメッセージ()
    {
        Assert.Equal("C", Vm.ChordText);
        Assert.Null(Vm.ChordError);
        Vm.ChordText = "F#m7-5";
        Assert.Equal("F#m7-5", Vm.PianoRoll.Chord!.Name);
        Vm.ChordText = "Xyz";
        Assert.Null(Vm.PianoRoll.Chord);
        Assert.Equal("コード名を読めません", Vm.ChordError);
        Vm.ChordText = null!;
        Assert.Equal(string.Empty, Vm.ChordText);
        Assert.False(Vm.IsChordTool);
        Vm.IsChordTool = true;
        Assert.Equal(EditTool.Chord, Vm.Tool);
        Assert.True(Vm.IsChordTool);
        Vm.IsChordTool = false;
        Assert.Equal(EditTool.Chord, Vm.Tool);
        Assert.Equal(3, Vm.Inversions.Count);
        Vm.Inversion = 9;
        Assert.Equal(2, Vm.Inversion);
        Assert.Equal(2, Vm.PianoRoll.Inversion);
    }

    [Fact]
    public void 置けない段に置こうとしたらステータスで知らせる()
    {
        Vm.PlacementLimit = PlacementLimit.Scale;
        Vm.IsPencilTool = true;
        Vm.PianoRoll.MouseDown(0, 290 - 12, false);
        Vm.PianoRoll.MouseUp();
        Assert.Contains("この段には置けません", _env.Status.Messages[^1]);
    }

    [Fact]
    public void キーとスケールと制限_変わったら未保存にする_同じ値なら何もしない()
    {
        Assert.Equal(12, Vm.KeyRoots.Count);
        Assert.Equal("F#/G♭", Vm.KeyRoots[6].Value);
        Assert.Equal(7, Vm.ScaleTypes.Count);
        Assert.Equal(3, Vm.PlacementLimits.Count);
        Vm.KeyRoot = 12;
        Vm.SelectedScale = Scales.Major;
        Vm.SelectedScale = null!;
        Vm.PlacementLimit = PlacementLimit.None;
        Assert.False(Vm.Document.IsDirty);

        var names = new List<string?>();
        Vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        Vm.KeyRoot = 17;
        Vm.SelectedScale = Scales.NaturalMinor;
        Vm.PlacementLimit = PlacementLimit.Scale;
        Assert.Equal(5, Vm.KeyRoot);
        Assert.Same(Scales.NaturalMinor, Vm.SelectedScale);
        Assert.True(Vm.Document.IsDirty);
        Assert.Contains(nameof(Vm.KeyRoot), names);

        // F minor のスケール
        Assert.Equal(new[] { 65, 67, 68, 70, 72, 73, 75 }, Enumerable.Range(65, 12).Where(Vm.IsNoteAllowed));

        // コードの構成音（Fm）
        Vm.ChordText = "Fm";
        Vm.PlacementLimit = PlacementLimit.ChordTones;
        Assert.Equal(new[] { 65, 68, 72 }, Enumerable.Range(65, 12).Where(Vm.PianoRoll.IsNoteAllowed));

        // 読み込んだら表示し直す
        names.Clear();
        Vm.Document.Load(SequencerProject.CreateDefault(), null);
        Assert.Contains(nameof(Vm.PlacementLimit), names);
        Assert.Equal(PlacementLimit.None, Vm.PlacementLimit);
    }

    [Fact]
    public void スケール名が不明なときはメジャーとして扱う()
    {
        Vm.Document.Project.ScaleName = "不明";
        Assert.Same(Scales.Major, Vm.SelectedScale);
    }

    [Fact]
    public void コード進行_再生位置の小節の頭から入力_1つの操作()
    {
        Vm.Seek(1930);
        Vm.ProgressionText = "C | Am";
        Assert.True(Vm.InputProgression());
        Assert.Null(Vm.ProgressionError);
        var notes = Vm.Document.SelectedTrack!.Notes;
        Assert.Equal(6, notes.Count);
        Assert.Equal(1920, notes.Min(n => n.StartTick));
        Assert.Equal("コード進行の入力", Vm.Document.History.UndoName);
        Assert.Contains("2 個のコードを入力しました。", _env.Status.Messages[^1]);
        Vm.Undo();
        Assert.Empty(notes);
    }

    [Fact]
    public void コード進行_置ける音の制限を受けない_転回形を使う()
    {
        Vm.PlacementLimit = PlacementLimit.Scale;
        Vm.Inversion = 1;
        Vm.ProgressionText = "C#";
        Vm.InputProgressionCommand.Execute(null);
        Assert.Equal(new[] { 53, 56, 61 }, Vm.Document.SelectedTrack!.Notes.Select(n => n.Note).OrderBy(n => n));
    }

    [Fact]
    public void コード進行_読めないとき_空のとき_トラックがないとき()
    {
        Vm.ProgressionText = "C | Xyz";
        Assert.False(Vm.InputProgression());
        Assert.Equal("読めないコード：Xyz", Vm.ProgressionError);
        Assert.Equal(Vm.ProgressionError, _env.Status.Messages[^1]);
        Vm.ProgressionText = null!;
        Assert.Equal(string.Empty, Vm.ProgressionText);
        Assert.False(Vm.InputProgression());
        Assert.Equal("コードが入っていません。", Vm.ProgressionError);
        Assert.Empty(Vm.Document.SelectedTrack!.Notes);

        Vm.Document.Load(new SequencerProject(), null);
        Vm.ProgressionText = "C";
        Assert.False(Vm.InputProgression());
    }
}
