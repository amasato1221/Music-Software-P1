using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>StepSequencerViewModel（ステップ入力）のテスト。</summary>
public sealed class StepSequencerViewModelTests
{
    private readonly SequencerDocument _doc = new();
    private readonly List<TrackViewModel> _tracks = new();
    private readonly StepSequencerViewModel _steps;

    public StepSequencerViewModelTests()
    {
        _doc.Project.Tracks[0].StepNote = 36;
        _doc.Project.Tracks.Add(new SequencerTrack { Name = "ピアノ" });
        SyncTracks();
        _steps = new StepSequencerViewModel(_doc, () => _tracks);
        _steps.Refresh();
    }

    private StepRowViewModel DrumRow => _steps.Rows[0];

    private StepRowViewModel PianoRow => _steps.Rows[1];

    private void SyncTracks()
    {
        _tracks.Clear();
        for (int i = 0; i < _doc.Project.Tracks.Count; i++)
        {
            _tracks.Add(new TrackViewModel(_doc.Project.Tracks[i], i + 1, _doc.History));
        }
    }

    [Fact]
    public void 作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new StepSequencerViewModel(null!, () => _tracks));
        Assert.Throws<ArgumentNullException>(() => new StepSequencerViewModel(_doc, null!));
        Assert.Throws<ArgumentNullException>(() => new StepRowViewModel(null!, _tracks[0]));
        Assert.Throws<ArgumentNullException>(() => new StepRowViewModel(_steps, null!));
        Assert.Throws<ArgumentNullException>(() => new StepCellViewModel(null!, 0));
        Assert.Throws<ArgumentNullException>(() => _steps.Toggle(null!, 0));
    }

    [Fact]
    public void 初期_4分の4拍子で1小節16ステップ()
    {
        Assert.Equal(120, _steps.StepTicks);
        Assert.Equal(16, _steps.StepsPerBar);
        Assert.Equal(4, _steps.StepsPerBeat);
        Assert.Equal(16, _steps.StepCount);
        Assert.Equal("1 小節", _steps.PageText);
        Assert.Equal(2, _steps.Rows.Count);
        Assert.True(DrumRow.IsStepRow);
        Assert.False(PianoRow.IsStepRow);
        Assert.Equal(16, DrumRow.Cells.Count);
        Assert.Empty(PianoRow.Cells);
        Assert.Equal("キック・（既定）", DrumRow.SoundText);
        Assert.Equal("（既定）", PianoRow.SoundText);
    }

    [Theory]
    [InlineData(3, 4, 12, 4)]
    [InlineData(6, 8, 12, 2)]
    [InlineData(2, 2, 16, 8)]
    public void 拍子に合わせたステップ数(int numerator, int denominator, int perBar, int perBeat)
    {
        _doc.Project.Numerator = numerator;
        _doc.Project.Denominator = denominator;
        Assert.Equal(perBar, _steps.StepsPerBar);
        Assert.Equal(perBeat, _steps.StepsPerBeat);
    }

    [Fact]
    public void ステップ数は最低1()
    {
        _doc.Project.TicksPerQuarter = 2; // 16分音符が 0 ティックになる極端な値
        Assert.Equal(1, _steps.StepTicks);
        _doc.Project.Numerator = 1;
        _doc.Project.Denominator = 16;
        _doc.Project.TicksPerQuarter = 1;
        Assert.Equal(1, _steps.StepsPerBar);
        Assert.Equal(1, _steps.StepsPerBeat);
    }

    [Fact]
    public void 表示小節数_選べない値は1_変えるとステップが増える()
    {
        _steps.BarsShown = 4;
        Assert.Equal(64, _steps.StepCount);
        Assert.Equal(64, DrumRow.Cells.Count);
        Assert.Equal("1～4 小節", _steps.PageText);
        _steps.BarsShown = 3;
        Assert.Equal(1, _steps.BarsShown);
        Assert.Equal(16, DrumRow.Cells.Count);

        // 同じ値なら作り直さない
        var changed = new List<string?>();
        _steps.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _steps.BarsShown = 1;
        Assert.Empty(changed);
    }

    [Fact]
    public void ページ送り_前へは先頭で押せない()
    {
        Assert.False(_steps.PreviousPageCommand.CanExecute(null));
        _steps.BarsShown = 2;
        _steps.NextPageCommand.Execute(null);
        Assert.Equal(2, _steps.PageStartBar);
        Assert.Equal("3～4 小節", _steps.PageText);
        Assert.Equal(3840, _steps.RangeStartTick);
        Assert.Equal(7680, _steps.RangeEndTick);
        Assert.True(_steps.PreviousPageCommand.CanExecute(null));
        _steps.PreviousPageCommand.Execute(null);
        Assert.Equal(0, _steps.PageStartBar);
        _steps.PageStartBar = -3;
        Assert.Equal(0, _steps.PageStartBar);
    }

    [Fact]
    public void ステップのオンとオフは元に戻せる()
    {
        (SequencerTrack Track, int Note)? turnedOn = null;
        _steps.StepTurnedOn += (_, e) => turnedOn = e;

        DrumRow.Cells[4].ToggleCommand.Execute(null);
        _steps.Refresh();
        NoteEvent note = Assert.Single(_doc.Project.Tracks[0].Notes);
        Assert.Equal((480, 120, 36, 100), (note.StartTick, note.LengthTicks, note.Note, note.Velocity));
        Assert.True(DrumRow.Cells[4].IsOn);
        Assert.Equal((_doc.Project.Tracks[0], 36), turnedOn);

        turnedOn = null;
        Assert.True(_steps.Toggle(DrumRow, 4));
        _steps.Refresh();
        Assert.Empty(_doc.Project.Tracks[0].Notes);
        Assert.False(DrumRow.Cells[4].IsOn);
        Assert.Null(turnedOn); // オフにしたときは鳴らさない

        _doc.History.Undo();
        _steps.Refresh();
        Assert.True(DrumRow.Cells[4].IsOn);
    }

    [Fact]
    public void ステップのオフ_その16分音符の間に始まる同じ高さのノートだけ消す()
    {
        List<NoteEvent> notes = _doc.Project.Tracks[0].Notes;
        notes.Add(new NoteEvent(250, 10, 36, 90)); // ステップ2の間
        notes.Add(new NoteEvent(240, 10, 38, 90)); // 高さが違う
        notes.Add(new NoteEvent(360, 10, 36, 90)); // 次のステップ
        _steps.Refresh();
        Assert.True(DrumRow.Cells[2].IsOn);
        _steps.Toggle(DrumRow, 2);
        Assert.Equal(new long[] { 240, 360 }, notes.Select(n => n.StartTick).OrderBy(t => t));
    }

    [Fact]
    public void ステップ入力の行でない_範囲外は何もしない()
    {
        Assert.False(_steps.Toggle(PianoRow, 0));
        Assert.False(_steps.Toggle(DrumRow, -1));
        Assert.False(_steps.Toggle(DrumRow, 16));
        Assert.Empty(_doc.Project.Tracks.SelectMany(t => t.Notes));
    }

    [Fact]
    public void 拍ごとに色を変える()
    {
        Assert.False(DrumRow.Cells[0].IsShaded);
        Assert.False(DrumRow.Cells[3].IsShaded);
        Assert.True(DrumRow.Cells[4].IsShaded);
        Assert.False(DrumRow.Cells[8].IsShaded);
        Assert.Equal(15, DrumRow.Cells[15].Index);

        // 試し弾きの受け手がいなくてもオンにできる
        Assert.True(_steps.Toggle(DrumRow, 0));
        Assert.Single(_doc.Project.Tracks[0].Notes);
    }

    [Fact]
    public void トラックが変わったら行を作り直し_ステップの有無を切り替える()
    {
        StepRowViewModel before = DrumRow;
        _steps.Refresh();
        Assert.Same(before, DrumRow); // 同じトラックなら作り直さない

        _doc.Project.Tracks.Add(new SequencerTrack { Name = "3", StepNote = 38 });
        SyncTracks();
        _steps.Refresh();
        Assert.Equal(3, _steps.Rows.Count);

        // ステップ入力をやめると縮小表示になる
        _doc.Project.Tracks[0].StepNote = null;
        _doc.Project.Tracks[0].Notes.Add(new NoteEvent(0, 120, 36, 100));
        _steps.Refresh();
        Assert.Empty(_steps.Rows[0].Cells);
        Assert.Single(_steps.Rows[0].MiniNotes);

        // ステップ入力に戻すと縮小表示を消す
        _doc.Project.Tracks[0].StepNote = 36;
        _steps.Refresh();
        Assert.Empty(_steps.Rows[0].MiniNotes);
        Assert.True(_steps.Rows[0].Cells[0].IsOn);
    }

    [Fact]
    public void 縮小表示_範囲内のノートだけ_はみ出しは切り_高さは範囲内の最高最低で割り付け()
    {
        var notes = new[]
        {
            new NoteEvent(-1 + 1, 960, 72, 100), // 0～960
            new NoteEvent(1440, 960, 60, 100),   // 終わりがはみ出す（1920 で切る）
            new NoteEvent(3840, 120, 30, 100),   // 範囲より後
            new NoteEvent(0, 0 + 1, 20, 100),    // 範囲より前（下の 100～ の範囲で使う）
        };
        IReadOnlyList<MiniNote> mini = MiniNote.Build(notes.Take(3), 0, 1920);
        Assert.Equal(2, mini.Count);
        Assert.Equal(new MiniNote(0, 0.5, 0), mini[0]);
        Assert.Equal(new MiniNote(0.75, 0.25, 1), mini[1]);

        // 1つの高さだけなら真ん中
        Assert.Equal(0.5, MiniNote.Build(new[] { new NoteEvent(0, 10, 60, 1) }, 0, 100).Single().Y);

        // 始まりが範囲より前のノートは範囲の頭から
        Assert.Equal(0, MiniNote.Build(new[] { new NoteEvent(0, 200, 60, 1) }, 100, 300).Single().X);

        Assert.Empty(MiniNote.Build(notes, 100, 100));
        Assert.Empty(MiniNote.Build(notes.Skip(3), 100, 200)); // 終わりが範囲の前
        Assert.Empty(MiniNote.Build(Array.Empty<NoteEvent>(), 0, 100));
        Assert.Throws<ArgumentNullException>(() => MiniNote.Build(null!, 0, 1));
    }
}
