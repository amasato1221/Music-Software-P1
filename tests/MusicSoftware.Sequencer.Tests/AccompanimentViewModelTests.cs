using MusicSoftware.Sequencer.Accompaniment;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>AccompanimentViewModel（コードトラックと自動伴奏の画面操作）のテスト。</summary>
public sealed class AccompanimentViewModelTests
{
    private const long Bar = 1920;

    private readonly SequencerDocument _doc = new();
    private readonly List<string> _messages = new();
    private long _position;
    private string _progression = "C | Am | F | G7";
    private int _nextSeed = 100;
    private AccompanimentViewModel? _vm;

    private AccompanimentViewModel Vm => _vm ??= new AccompanimentViewModel(_doc, _messages.Add, () => _position, () => _progression, () => _nextSeed++);

    private SequencerProject Project => _doc.Project;

    private string Chords => string.Join(" ", Project.ChordTrack.Select(r => $"{r.Name}@{r.StartTick}+{r.LengthTicks}"));

    private void AddChords(string text = "C | Am | F | G7")
    {
        _progression = text;
        Assert.True(Vm.ProgressionToChordTrack());
    }

    // ───── 作成 ─────

    [Fact]
    public void 作成_引数の確認と初期値()
    {
        Assert.Throws<ArgumentNullException>(() => new AccompanimentViewModel(null!, _ => { }, () => 0, () => string.Empty));
        Assert.Throws<ArgumentNullException>(() => new AccompanimentViewModel(_doc, null!, () => 0, () => string.Empty));
        Assert.Throws<ArgumentNullException>(() => new AccompanimentViewModel(_doc, _ => { }, null!, () => string.Empty));
        Assert.Throws<ArgumentNullException>(() => new AccompanimentViewModel(_doc, _ => { }, () => 0, null!));

        // 種を作る関数を省略しても作れる
        var vm = new AccompanimentViewModel(_doc, _ => { }, () => 0, () => "C");
        Assert.False(vm.NewVariation());

        Assert.Equal(SessionPart.Drums, Vm.Part);
        Assert.Equal(AccompanimentGenre.Pop, Vm.Genre);
        Assert.Equal(4, Vm.Parts.Count);
        Assert.Equal(5, Vm.Genres.Count);
        Assert.Equal(3, Vm.Resolutions.Count);
        Assert.Equal("伴奏トラックを作る", Vm.GenerateText);
        Assert.False(Vm.ApplyChordCommand.CanExecute(null));
        Assert.False(Vm.ClearChordTrackCommand.CanExecute(null));
        Assert.False(Vm.RegenerateAllCommand.CanExecute(null));
    }

    [Fact]
    public void 設定の値は範囲に収める()
    {
        Vm.Style = 9;
        Assert.Equal(2, Vm.Style);
        Vm.Intensity = -1;
        Assert.Equal(0, Vm.Intensity);
        Vm.Loudness = 2;
        Assert.Equal(1, Vm.Loudness);
        Vm.SelectedChordText = null!;
        Assert.Equal(string.Empty, Vm.SelectedChordText);
        Vm.DetectResolution = 0;
        Assert.Equal(0, Vm.DetectResolution);

        var changed = new List<string?>();
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Vm.Part = SessionPart.Keys;
        Assert.Contains(nameof(AccompanimentViewModel.Styles), changed);
        Assert.Equal("アルペジオ", Vm.Styles[2]);
        changed.Clear();
        Vm.Part = SessionPart.Keys;
        Assert.Empty(changed);
        Vm.Genre = AccompanimentGenre.Rock;
        Assert.Equal(AccompanimentGenre.Rock, Vm.CurrentSettings.Genre);
    }

    // ───── コードトラック ─────

    [Fact]
    public void 進行から_再生位置の小節から入れて元に戻せる()
    {
        _position = Bar + 100;
        int events = 0;
        Vm.ChordTrackChanged += (_, _) => events++;
        AddChords("C | Am");
        Assert.Equal("C@1920+1920 Am@3840+1920", Chords);
        Assert.True(events > 0);
        Assert.Contains("2 個", _messages[^1]);
        Assert.True(Vm.ClearChordTrackCommand.CanExecute(null));

        // 上書き
        _position = 0;
        AddChords("F | G");
        Assert.Equal("F@0+1920 G@1920+1920 Am@3840+1920", Chords);
        _doc.History.Undo();
        Assert.Equal("C@1920+1920 Am@3840+1920", Chords);
    }

    [Fact]
    public void 進行から_読めないときと空のとき()
    {
        _progression = "C | ほげ";
        Assert.False(Vm.ProgressionToChordTrack());
        Assert.Equal("読めないコード：ほげ", _messages[^1]);
        _progression = " - ";
        Assert.False(Vm.ProgressionToChordTrack());
        Assert.Equal("コードが入っていません。", _messages[^1]);
        Assert.Empty(Project.ChordTrack);
    }

    [Fact]
    public void 検出_選択中のトラックから()
    {
        SequencerTrack track = _doc.SelectedTrack!;
        foreach (int n in new[] { 57, 60, 64 })
        {
            track.Notes.Add(new NoteEvent(0, Bar, n, 100));
        }

        Vm.DetectResolution = 2;
        Assert.True(Vm.DetectFromSelectedTrack());
        Assert.Equal("Am@0+1920", Chords);
        Assert.Contains("検出しました", _messages[^1]);
    }

    [Fact]
    public void 検出_できないとき()
    {
        SequencerTrack track = _doc.SelectedTrack!;
        Assert.False(Vm.DetectFromSelectedTrack());
        Assert.Equal("選択中のトラックにノートがありません。", _messages[^1]);

        track.Notes.Add(new NoteEvent(0, Bar, 60, 100));
        Assert.False(Vm.DetectFromSelectedTrack());
        Assert.StartsWith("コードを判定できませんでした", _messages[^1]);

        track.IsDrum = true;
        Assert.False(Vm.DetectFromSelectedTrack());
        Assert.StartsWith("ドラムのトラック", _messages[^1]);

        // トラックがない
        _doc.Load(new SequencerProject(), null);
        Assert.False(Vm.DetectFromSelectedTrack());
        Assert.False(Vm.IsEditingAccompanimentTrack);
    }

    [Fact]
    public void 選んだコードの書き換えと削除()
    {
        AddChords();
        Vm.SelectChordAt(Bar + 5);
        Assert.Equal("Am", Vm.SelectedChordText);
        Assert.Equal(Bar, Vm.SelectedRegion!.StartTick);
        Assert.True(Vm.ApplyChordCommand.CanExecute(null));

        Vm.SelectedChordText = "Am7";
        Assert.True(Vm.ApplySelectedChord());
        Assert.Equal("C@0+1920 Am7@1920+1920 F@3840+1920 G7@5760+1920", Chords);

        Vm.SelectedChordText = "ほげ";
        Assert.False(Vm.ApplySelectedChord());
        Assert.Equal("コード名を読めません", Vm.ChordError);

        // 別のコードを選ぶとエラーは消える
        Vm.SelectChordAt(0);
        Assert.Null(Vm.ChordError);
        Assert.True(Vm.DeleteSelectedChord());
        Assert.Equal("Am7@1920+1920 F@3840+1920 G7@5760+1920", Chords);
        Assert.Null(Vm.SelectedRegion);
        Assert.Equal(string.Empty, Vm.SelectedChordText);
    }

    [Fact]
    public void 選んでいないときは書き換えも削除もしない()
    {
        AddChords();
        Vm.SelectChordAt(100 * Bar);
        Assert.Null(Vm.SelectedRegion);
        Assert.Equal(string.Empty, Vm.SelectedChordText);
        Assert.False(Vm.ApplySelectedChord());
        Assert.False(Vm.DeleteSelectedChord());
    }

    [Fact]
    public void 元に戻して選んだコードがなくなったら選択を外す()
    {
        AddChords("C");
        Vm.SelectChordAt(0);
        _doc.History.Undo();
        Assert.Null(Vm.SelectedRegion);
        Assert.Equal(string.Empty, Vm.SelectedChordText);
    }

    [Fact]
    public void すべて消す()
    {
        Assert.False(Vm.ClearChordTrack());
        AddChords();
        Vm.SelectChordAt(0);
        Assert.True(Vm.ClearChordTrack());
        Assert.Empty(Project.ChordTrack);
        Assert.Null(Vm.SelectedRegion);
        _doc.History.Undo();
        Assert.Equal(4, Project.ChordTrack.Count);
    }

    // ───── 自動伴奏 ─────

    [Fact]
    public void 伴奏_コードトラックが空なら作らない()
    {
        Assert.False(Vm.Generate());
        Assert.StartsWith("コードトラックが空です", _messages[^1]);
        Assert.Single(Project.Tracks);
    }

    [Fact]
    public void 伴奏_新しいトラックを作って元に戻せる()
    {
        AddChords();
        Vm.Part = SessionPart.Bass;
        Vm.Genre = AccompanimentGenre.Rock;
        Vm.Style = 1;
        Assert.True(Vm.Generate());
        Assert.Equal(2, Project.Tracks.Count);
        SequencerTrack track = Project.Tracks[1];
        Assert.Equal("伴奏：ベース（ロック）", track.Name);
        Assert.Equal("シンセベース", track.InstrumentPreset);
        Assert.False(track.IsDrum);
        Assert.Equal(SessionPart.Bass, track.Accompaniment!.Part);
        Assert.NotEmpty(track.Notes);
        Assert.Same(track, _doc.SelectedTrack);
        Assert.True(Vm.IsEditingAccompanimentTrack);
        Assert.Equal("このトラックを作り直す", Vm.GenerateText);
        Assert.True(Vm.RegenerateAllCommand.CanExecute(null));

        _doc.History.Undo();
        Assert.Single(Project.Tracks);
    }

    [Fact]
    public void 伴奏_ドラムはドラムトラック()
    {
        AddChords();
        Assert.True(Vm.Generate());
        Assert.True(Project.Tracks[1].IsDrum);
        Assert.Equal(MusicSoftware.Sequencer.Drums.DrumLibrary.DefaultKitPreset, Project.Tracks[1].InstrumentPreset);
    }

    [Fact]
    public void 伴奏_選択中の伴奏トラックを作り直し_範囲外のノートは残す()
    {
        _position = Bar;
        AddChords();
        Vm.Part = SessionPart.Keys;
        Vm.Generate();
        SequencerTrack track = _doc.SelectedTrack!;
        var outside = new NoteEvent(20 * Bar, 100, 90, 100);
        var before0 = new NoteEvent(0, 100, 90, 100);
        track.Notes.Add(outside);
        track.Notes.Add(before0);
        int before = track.Notes.Count;

        Vm.Style = 2;
        Vm.Intensity = 1;
        Assert.True(Vm.Generate());
        Assert.Equal(2, Project.Tracks.Count);
        Assert.Contains(outside, track.Notes);
        Assert.Contains(before0, track.Notes);
        Assert.NotEqual(before, track.Notes.Count);
        Assert.Equal(2, track.Accompaniment!.Style);
        Assert.Contains("作り直しました", _messages[^1]);

        // 1回の元に戻すで、ノートも設定も戻る
        _doc.History.Undo();
        Assert.Equal(before, track.Notes.Count);
        Assert.Equal(0, track.Accompaniment!.Style);
    }

    [Fact]
    public void 伴奏_演奏者が違えば新しいトラック()
    {
        AddChords();
        Vm.Generate();
        Vm.Part = SessionPart.Bass;
        Assert.False(Vm.IsEditingAccompanimentTrack);
        Vm.Generate();
        Assert.Equal(3, Project.Tracks.Count);
    }

    [Fact]
    public void 伴奏_トラックが上限なら作らない()
    {
        AddChords();
        while (Project.Tracks.Count < SequencerProject.MaxTracks)
        {
            Project.Tracks.Add(new SequencerTrack());
        }

        _doc.SelectedTrackIndex = 0;
        Assert.False(Vm.Generate());
        Assert.Equal($"トラックは {SequencerProject.MaxTracks} 個までです。", _messages[^1]);
    }

    [Fact]
    public void 伴奏_別パターンは種を変えて作り直す()
    {
        AddChords();
        Vm.Intensity = 1;
        Vm.Generate();
        SequencerTrack track = _doc.SelectedTrack!;
        Assert.Equal(0, track.Accompaniment!.Seed);
        Assert.True(Vm.NewVariation());
        Assert.Equal(100, Vm.Seed);
        Assert.Equal(100, track.Accompaniment!.Seed);
    }

    [Fact]
    public void 伴奏_伴奏トラックを選ぶと設定を画面に出す()
    {
        AddChords();
        Vm.Part = SessionPart.Synth;
        Vm.Genre = AccompanimentGenre.Edm;
        Vm.Style = 2;
        Vm.Intensity = 0.9;
        Vm.Loudness = 0.2;
        Vm.Generate();

        _doc.SelectedTrackIndex = 0;
        Vm.Part = SessionPart.Drums;
        Vm.Genre = AccompanimentGenre.Pop;
        _doc.SelectedTrackIndex = 1;
        Assert.Equal((SessionPart.Synth, AccompanimentGenre.Edm, 2, 0.9, 0.2), (Vm.Part, Vm.Genre, Vm.Style, Vm.Intensity, Vm.Loudness));
    }

    [Fact]
    public void 伴奏_すべてをコードに合わせて作り直す()
    {
        Assert.False(Vm.RegenerateAll());
        Assert.Equal("伴奏トラックがありません。", _messages[^1]);

        AddChords("C | C");
        Vm.Part = SessionPart.Bass;
        Vm.Generate();
        Vm.Part = SessionPart.Keys;
        Vm.Generate();
        SequencerTrack bass = Project.Tracks[1];
        Assert.All(bass.Notes, n => Assert.Equal(36, n.Note));

        // コードを変えて合わせる
        AddChords("F | F");
        Assert.True(Vm.RegenerateAll());
        Assert.All(bass.Notes, n => Assert.Equal(29, n.Note));
        Assert.Contains("2 個", _messages[^1]);
        _doc.History.Undo();
        Assert.All(bass.Notes, n => Assert.Equal(36, n.Note));

        // コードトラックが空
        Vm.ClearChordTrack();
        Assert.False(Vm.RegenerateAll());
        Assert.Equal("コードトラックが空です。", _messages[^1]);
    }

    [Fact]
    public void コマンドから操作できる()
    {
        Vm.ProgressionToChordTrackCommand.Execute(null);
        Assert.Equal(4, Project.ChordTrack.Count);
        Vm.SelectChordAt(0);
        Vm.SelectedChordText = "Dm";
        Vm.ApplyChordCommand.Execute(null);
        Assert.Equal("Dm", Project.ChordTrack[0].Name);
        Vm.GenerateCommand.Execute(null);
        Vm.VariationCommand.Execute(null);
        Vm.RegenerateAllCommand.Execute(null);
        Vm.DeleteChordCommand.Execute(null);
        Assert.Equal(3, Project.ChordTrack.Count);
        Vm.DetectCommand.Execute(null);
        Vm.ClearChordTrackCommand.Execute(null);
        Assert.Empty(Project.ChordTrack);
    }

    // ───── シーケンサー画面とのつながり ─────

    [Fact]
    public void シーケンサー画面_伴奏トラックに楽器ができて鳴らせる()
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        vm.ProgressionText = "C | G";
        vm.Accompaniment.ProgressionToChordTrack();
        vm.Accompaniment.Part = SessionPart.Bass;
        Assert.True(vm.Accompaniment.Generate());
        Assert.Equal(2, vm.Tracks.Count);
        Assert.Equal(2, vm.Player.Snapshot.Tracks.Count);
        Assert.Same(vm.Tracks[1], vm.SelectedTrack);
        Assert.Contains("伴奏：ベース", env.Status.Messages[^1]);
    }
}
