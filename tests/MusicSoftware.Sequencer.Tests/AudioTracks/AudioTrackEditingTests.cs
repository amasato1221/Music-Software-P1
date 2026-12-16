using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>
/// 音声トラックの編集（クリップの移動・削除の操作、打ち込み欄の編集、シーケンサー画面からの追加・切り替え）のテスト。
/// ピアノロールの初期表示は 0.1 ピクセル/ティック（x=48 → 480ティック）、グリッドは 1/16（120ティック）。
/// </summary>
public sealed class AudioTrackEditingTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    private string Wav(string name, double seconds = 1) => AudioTrackTestData.WriteWav(_dir.File(name), seconds);

    /// <summary>音声トラックを1つ追加して選ぶ（クリップは start の位置）。</summary>
    private SequencerTrack AddAudio(long start = 0, double seconds = 1, string name = "a.wav")
    {
        AudioTrackAddResult r = Vm.AddAudioTracks(new[] { new AudioTrackSource("", Wav(name, seconds), start) });
        Assert.Equal(1, r.Added);
        return Vm.Document.SelectedTrack!;
    }

    private double X(long tick) => Vm.PianoRoll.TickToX(tick);

    // ───────── 操作（元に戻す） ─────────

    [Fact]
    public void 操作_移動と削除を元に戻せる()
    {
        Assert.Throws<ArgumentNullException>(() => new MoveClipCommand(null!, 0, 0));
        Assert.Throws<ArgumentNullException>(() => new RemoveClipCommand(null!, new AudioClipRegion()));
        Assert.Throws<ArgumentNullException>(() => new RemoveClipCommand(new SequencerTrack(), null!));

        var clip = new AudioClipRegion("a.wav", 100, 1);
        var move = new MoveClipCommand(clip, 100, -50);
        Assert.Equal("音声クリップの移動", move.Name);
        move.Execute();
        Assert.Equal(0, clip.StartTick);
        move.Undo();
        Assert.Equal(100, clip.StartTick);

        var track = new SequencerTrack { Kind = TrackKind.Audio };
        var other = new AudioClipRegion("b.wav", 0, 1);
        track.Clips.AddRange(new[] { other, clip });
        var remove = new RemoveClipCommand(track, clip);
        Assert.Equal("音声クリップの削除", remove.Name);
        remove.Execute();
        Assert.Equal(new[] { other }, track.Clips);
        remove.Undo();
        Assert.Equal(new[] { other, clip }, track.Clips);

        // 戻すまでに前が消えていても、範囲内に戻す
        remove.Execute();
        track.Clips.Clear();
        remove.Undo();
        Assert.Equal(new[] { clip }, track.Clips);
    }

    // ───────── 打ち込み欄の編集 ─────────

    [Fact]
    public void 編集_作成の引数()
    {
        Assert.Throws<ArgumentNullException>(() => new AudioClipEditor(null!, Vm.PianoRoll));
        Assert.Throws<ArgumentNullException>(() => new AudioClipEditor(Vm.Document, null!));
        Assert.Throws<ArgumentNullException>(() => Vm.AudioClipEditor.DisplayStartTick(null!));
    }

    [Fact]
    public void 編集_MIDIトラックでは何もしない()
    {
        AudioClipEditor e = Vm.AudioClipEditor;
        Assert.Null(e.Track);
        Assert.Null(e.HitTest(10));
        Assert.False(e.MouseDown(10));
        Assert.False(e.DeleteSelected());
        Assert.Null(e.Selected);
    }

    [Fact]
    public void 編集_押した位置のクリップ_重なりは後のもの_外れはnull()
    {
        SequencerTrack track = AddAudio(start: 480, seconds: 0.5); // 480～960
        var later = new AudioClipRegion("b.wav", 720, 0.5);        // 720～1200
        track.Clips.Add(later);
        AudioClipEditor e = Vm.AudioClipEditor;
        Assert.Same(track.Clips[0], e.HitTest(X(500)));
        Assert.Same(later, e.HitTest(X(800)));
        Assert.Same(later, e.HitTest(X(1100)));
        Assert.Null(e.HitTest(X(479)));
        Assert.Null(e.HitTest(X(1200)));
        Assert.Equal(960, e.DisplayEndTick(track.Clips[0]));
    }

    [Fact]
    public void 編集_ドラッグで移動_グリッドに合わせる_元に戻せる()
    {
        SequencerTrack track = AddAudio(start: 480);
        AudioClipRegion clip = track.Clips[0];
        AudioClipEditor e = Vm.AudioClipEditor;
        int invalidated = 0;
        e.Invalidated += (_, _) => invalidated++;

        Assert.True(e.MouseDown(X(500)));
        Assert.Same(clip, e.Selected);
        Assert.True(e.IsDragging);

        // 250ティック右へ → 730 → グリッド120で 720
        e.MouseMove(X(750));
        Assert.Equal(720, e.DisplayStartTick(clip));
        Assert.Equal(480, clip.StartTick);
        int before = invalidated;
        e.MouseMove(X(751)); // 同じ位置なら描き直さない
        Assert.Equal(before, invalidated);

        Assert.True(e.MouseUp());
        Assert.False(e.IsDragging);
        Assert.Equal(720, clip.StartTick);
        Assert.Equal("音声クリップの移動", Vm.Document.History.UndoName);
        Assert.True(Vm.Undo());
        Assert.Equal(480, clip.StartTick);
    }

    [Fact]
    public void 編集_左端より前には行かない_動かさなければ履歴に残さない()
    {
        SequencerTrack track = AddAudio(start: 240);
        AudioClipRegion clip = track.Clips[0];
        AudioClipEditor e = Vm.AudioClipEditor;
        string? undoName = Vm.Document.History.UndoName;

        Assert.True(e.MouseDown(X(300)));
        e.MouseMove(X(0) - 500);
        Assert.Equal(0, e.DisplayStartTick(clip));
        e.MouseMove(X(300));
        Assert.False(e.MouseUp());
        Assert.Equal(240, clip.StartTick);
        Assert.Equal(undoName, Vm.Document.History.UndoName);

        // ドラッグしていなければ何もしない
        e.MouseMove(X(900));
        Assert.False(e.MouseUp());
    }

    [Fact]
    public void 編集_ドラッグ中に消えたクリップは動かさない_ドラッグの取り消し()
    {
        SequencerTrack track = AddAudio(start: 480);
        AudioClipRegion clip = track.Clips[0];
        AudioClipEditor e = Vm.AudioClipEditor;

        e.MouseDown(X(500));
        e.MouseMove(X(900));
        track.Clips.Clear();
        Assert.False(e.MouseUp());
        Assert.Equal(480, clip.StartTick);

        track.Clips.Add(clip);
        e.MouseDown(X(500));
        e.MouseMove(X(900));
        e.CancelDrag();
        Assert.False(e.IsDragging);
        Assert.Equal(480, e.DisplayStartTick(clip));
        e.CancelDrag(); // ドラッグしていなくても大丈夫
    }

    [Fact]
    public void 編集_選択中のトラックがMIDIに変わったら選択も移動もしない()
    {
        SequencerTrack track = AddAudio(start: 480);
        AudioClipEditor e = Vm.AudioClipEditor;
        e.MouseDown(X(500));
        e.MouseMove(X(900));
        track.Kind = TrackKind.Midi;
        Assert.Null(e.Selected);
        Assert.False(e.MouseUp());
        Assert.Equal(480, track.Clips[0].StartTick);
    }

    [Fact]
    public void トラックがないときは音声トラックの選択ではない()
    {
        Vm.Document.Load(new SequencerProject(), null);
        Assert.Null(Vm.Document.SelectedTrack);
        Assert.False(Vm.IsAudioTrackSelected);
        Assert.Null(Vm.Document.SelectedNoteTrack);
        Assert.Null(Vm.AudioClipEditor.Track);
    }

    [Fact]
    public void 編集_何もないところを押すと選択を外す_削除できない()
    {
        AddAudio(start: 480);
        AudioClipEditor e = Vm.AudioClipEditor;
        e.MouseDown(X(500));
        Assert.NotNull(e.Selected);
        Assert.False(e.MouseDown(X(10)));
        Assert.Null(e.Selected);
        Assert.False(e.IsDragging);
        Assert.False(e.DeleteSelected());
    }

    [Fact]
    public void 編集_削除して元に戻す_選択は外れる()
    {
        SequencerTrack track = AddAudio(start: 0);
        AudioClipEditor e = Vm.AudioClipEditor;
        e.MouseDown(X(10));
        e.MouseUp();
        Assert.True(e.DeleteSelected());
        Assert.Empty(track.Clips);
        Assert.Null(e.Selected);
        Assert.Equal("音声クリップの削除", Vm.Document.History.UndoName);
        Vm.Undo();
        Assert.Single(track.Clips);
        Assert.Null(e.Selected);
    }

    [Fact]
    public void 編集_元に戻してクリップが消えたら選択もなくなる_トラックを変えると選択を外す()
    {
        SequencerTrack track = AddAudio(start: 0);
        AudioClipEditor e = Vm.AudioClipEditor;
        e.MouseDown(X(10));
        track.Clips.Clear();
        Assert.Null(e.Selected);

        track.Clips.Add(new AudioClipRegion("a.wav", 0, 1));
        e.MouseDown(X(10));
        e.ClearSelection();
        Assert.Null(e.Selected);
        e.MouseDown(X(10));
        Vm.Document.SelectedTrackIndex = 0;
        Assert.Null(e.Track);
        Vm.Document.SelectedTrackIndex = 1;
        Assert.Null(e.Selected);
        Assert.False(e.IsDragging);
    }

    // ───────── シーケンサー画面 ─────────

    [Fact]
    public void 追加_1ファイル1トラック_まとめて1回で元に戻せる()
    {
        string drums = Wav("drums.wav", 2);
        string bass = Wav("bass.wav", 1);
        AudioTrackAddResult r = Vm.AddAudioTracks(new[]
        {
            new AudioTrackSource("ドラム", drums, 960),
            new AudioTrackSource("  ", bass, -5),
        });
        Assert.Equal((2, 0), (r.Added, r.Skipped));
        Assert.Equal("2 個の音声トラックを追加しました。", r.Message);
        Assert.Contains(r.Message, _env.Status.Messages);

        List<SequencerTrack> tracks = Vm.Document.Project.Tracks;
        Assert.Equal(3, tracks.Count);
        Assert.Equal(("ドラム", TrackKind.Audio), (tracks[1].Name, tracks[1].Kind));
        Assert.Equal(("bass", 0L), (tracks[2].Name, tracks[2].Clips[0].StartTick));
        Assert.Equal(960, tracks[1].Clips[0].StartTick);
        Assert.Equal(2, tracks[1].Clips[0].DurationSeconds, 3);
        Assert.Equal("drums", tracks[1].Clips[0].Name);
        Assert.Same(tracks[2], Vm.Document.SelectedTrack);
        Assert.True(Vm.IsAudioTrackSelected);
        Assert.True(Vm.SelectedTrack!.IsAudio);
        Assert.Equal(SilentSynthesizer.Label, Vm.SelectedTrack.InstrumentPreset);

        // 再生データにも入る
        Assert.Single(Vm.Player.Snapshot.Tracks[1].Clips);
        Assert.IsType<SilentSynthesizer>(Vm.Player.Snapshot.Tracks[1].Synth);

        Assert.Equal("音声トラックの追加", Vm.Document.History.UndoName);
        Vm.Undo();
        Assert.Single(Vm.Document.Project.Tracks);
        Assert.False(Vm.IsAudioTrackSelected);
    }

    [Fact]
    public void 追加_読めないファイルと上限を超えた分は数えて理由を出す()
    {
        Assert.Throws<ArgumentNullException>(() => Vm.AddAudioTracks(null!));
        AudioTrackAddResult r = Vm.AddAudioTracks(new[] { new AudioTrackSource("x", _dir.File("none.wav")) });
        Assert.Equal((0, 1), (r.Added, r.Skipped));
        Assert.Contains("見つかりません", r.Message, StringComparison.Ordinal);
        Assert.Null(Vm.Document.History.UndoName);

        // 上限：残りは上限－1、上限と同じ数を渡すと1つ余る
        string wav = Wav("a.wav");
        AudioTrackAddResult full = Vm.AddAudioTracks(Enumerable.Range(0, SequencerProject.MaxTracks).Select(i => new AudioTrackSource($"t{i}", wav)).ToList());
        Assert.Equal((SequencerProject.MaxTracks - 1, 1), (full.Added, full.Skipped));
        Assert.Contains($"{SequencerProject.MaxTracks} 個まで", full.Message, StringComparison.Ordinal);
        Assert.False(Vm.AddAudioTrackCommand.CanExecute(null));
    }

    [Fact]
    public void 追加_空の一覧は何もしない()
    {
        AudioTrackAddResult r = Vm.AddAudioTracks(Array.Empty<AudioTrackSource>());
        Assert.Equal((0, 0), (r.Added, r.Skipped));
        Assert.Single(Vm.Document.Project.Tracks);
    }

    [Fact]
    public void 結果の説明_理由がなければ上限()
    {
        Assert.Equal("1 個の音声トラックを追加しました。", SequencerViewModel.DescribeAudioTrackAdd(1, 0, Array.Empty<string>()));
        Assert.Equal("0 個の音声トラックを追加しました。2 個は追加できませんでした（理由）。", SequencerViewModel.DescribeAudioTrackAdd(0, 2, new[] { "理由", "次" }));
        Assert.Contains("32 個まで", SequencerViewModel.DescribeAudioTrackAdd(0, 1, Array.Empty<string>()), StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => SequencerViewModel.CreateAudioTrack(null!, 1));
    }

    [Fact]
    public void ファイルから追加_選ばなければ0_選べば再生位置の小節の頭に置く()
    {
        Assert.Equal(0, Vm.AddAudioTrackFromFiles());

        _env.Dialogs.OpenResults.Enqueue(new[] { Wav("a.wav"), Wav("b.wav") });
        Vm.Seek((1920 * 2) + 500);
        Vm.AddAudioTrackCommand.Execute(null);
        Assert.Equal(3, Vm.Document.Project.Tracks.Count);
        Assert.All(Vm.Document.Project.Tracks.Skip(1), t => Assert.Equal(1920 * 2, t.Clips[0].StartTick));
    }

    [Fact]
    public void 削除キー_音声トラックならクリップ_MIDIならノート()
    {
        Vm.Document.History.Execute(new AddNotesCommand(Vm.Document.SelectedTrack!, new[] { new NoteEvent(0, 480, 60, 100) }));
        Vm.PianoRoll.SelectAll();
        SequencerTrack audio = AddAudio(start: 0);
        Vm.AudioClipEditor.MouseDown(X(10));
        Vm.AudioClipEditor.MouseUp();

        Assert.True(Vm.HandleKey(new KeyInput("Delete", true, false, false, false, false)));
        Assert.Empty(audio.Clips);
        Assert.Single(Vm.Document.Project.Tracks[0].Notes);

        Vm.Document.SelectedTrackIndex = 0;
        Vm.PianoRoll.SelectAll();
        Vm.DeleteCommand.Execute(null);
        Assert.Empty(Vm.Document.Project.Tracks[0].Notes);
    }

    [Fact]
    public void Escape_クリップの選択も外す()
    {
        AddAudio(start: 0);
        Vm.AudioClipEditor.MouseDown(X(10));
        Vm.AudioClipEditor.MouseUp();
        Assert.True(Vm.HandleKey(new KeyInput("Escape", true, false, false, false, false)));
        Assert.Null(Vm.AudioClipEditor.Selected);
    }

    [Fact]
    public void 音声トラックにはノートを置けない_知らせる()
    {
        AddAudio();
        _env.Status.Messages.Clear();
        Assert.False(Vm.InputProgression());
        Assert.False(Vm.InputNoteNumbers());
        Vm.ToggleRecord();
        Assert.False(Vm.IsRecording);
        Assert.Equal(3, _env.Status.Messages.Count(m => m.Contains("音声トラックにはノートを置けません", StringComparison.Ordinal)));

        // ピアノロールの編集も対象にならない
        Assert.Null(Vm.Document.SelectedNoteTrack);
        Vm.PianoRoll.Tool = EditTool.Pencil;
        Vm.PianoRoll.MouseDown(100, 100, false);
        Vm.PianoRoll.MouseUp();
        Assert.Empty(Vm.Document.SelectedTrack!.Notes);
    }

    [Fact]
    public void MIDIトラックなら知らせずに対象にする()
    {
        _env.Status.Messages.Clear();
        Vm.InputProgression();
        Assert.DoesNotContain(_env.Status.Messages, m => m.Contains("音声トラック", StringComparison.Ordinal));
        Assert.Same(Vm.Document.SelectedTrack, Vm.Document.SelectedNoteTrack);
    }

    [Fact]
    public void 録音中に音声トラックへ切り替えたら録音したノートは置かない()
    {
        Vm.ToggleRecord();
        Assert.True(Vm.IsRecording);
        Vm.NoteInput(60, 100, true);
        AddAudio();
        Vm.StopTransport();
        Assert.All(Vm.Document.Project.Tracks, t => Assert.Empty(t.Notes));
    }

    [Fact]
    public void トラック設定_音声トラックは名前だけ変える()
    {
        AddAudio();
        TrackViewModel row = Vm.SelectedTrack!;
        Vm.ApplyTrackSettings(row, "新しい名前", "ドラム: スタンダード", true);
        SequencerTrack model = row.Model;
        Assert.Equal("新しい名前", model.Name);
        Assert.Null(model.InstrumentPreset);
        Assert.False(model.IsDrum);
        Assert.True(model.IsAudio);
    }

    [Fact]
    public void 読み込み直し_長さをファイルに合わせ_読めないものは知らせる()
    {
        SequencerTrack track = AddAudio(seconds: 1);
        track.Clips[0].DurationSeconds = 99;
        track.Clips.Add(new AudioClipRegion(_dir.File("gone.wav"), 0, 5));
        _env.Status.Messages.Clear();
        Assert.Equal(1, Vm.RefreshClipDurations());
        Assert.Equal(1, track.Clips[0].DurationSeconds, 3);
        Assert.Equal(5, track.Clips[1].DurationSeconds);
        Assert.Contains(_env.Status.Messages, m => m.StartsWith("1 個の音声クリップを読めません", StringComparison.Ordinal));

        track.Clips.RemoveAt(1);
        _env.Status.Messages.Clear();
        Assert.Equal(0, Vm.RefreshClipDurations());
        Assert.Empty(_env.Status.Messages);
    }

    [Fact]
    public void 読む部品の差し替え_nullは例外_差し替えたら再生データを作り直す()
    {
        AddAudio();
        Assert.Throws<ArgumentNullException>(() => Vm.AudioClips = null!);
        var lib = new AudioClipLibrary();
        Vm.AudioClips = lib;
        Assert.Same(lib, Vm.AudioClips);
        Assert.Equal(1, lib.CachedCount);
        Assert.Single(Vm.Player.Snapshot.Tracks[1].Clips);
    }

    [Fact]
    public void 保存して開き直すと音声トラックが戻る()
    {
        SequencerTrack track = AddAudio(start: 480, seconds: 0.5);
        string path = _dir.File("song.msproj");
        _env.Dialogs.SaveResults.Enqueue(path);
        Assert.True(Vm.SaveAs());

        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        Assert.True(Vm.Open());
        SequencerTrack loaded = Vm.Document.Project.Tracks[1];
        Assert.NotSame(track, loaded);
        Assert.True(loaded.IsAudio);
        Assert.Equal(480, loaded.Clips[0].StartTick);
        Assert.Single(Vm.Player.Snapshot.Tracks[1].Clips);
    }

    [Fact]
    public async Task 書き出し_画面からの書き出しも音声クリップを鳴らす()
    {
        AddAudio(start: 0, seconds: 0.5);
        string output = _dir.File("mix.wav");
        _env.Dialogs.SaveResults.Enqueue(output);
        Vm.ExportDialogHandler = d =>
        {
            d.Format = d.Formats.First(f => f.Value == MusicSoftware.Sequencer.Export.AudioFormat.Wav32Float);
            d.MasteringEnabled = false;
            return true;
        };
        Assert.True(await Vm.ExportAudioAsync());
        using var reader = new WaveFileReader(output);
        var data = new float[2];
        reader.ToSampleProvider().Read(data);
        Assert.Equal(0.5f * 0.8f, data[0], 3);
    }
}
