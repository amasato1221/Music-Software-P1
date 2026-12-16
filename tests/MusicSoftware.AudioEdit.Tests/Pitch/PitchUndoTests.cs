using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pitch;
using MusicSoftware.Core.Editing;

namespace MusicSoftware.AudioEdit.Tests.Pitch;

/// <summary>音程ページの1手ずつの元に戻す（Issue #171）のテスト。</summary>
public sealed class PitchUndoTests
{
    private const int Rate = AudioClip.SampleRate;
    private readonly UndoHistory _history = new() { MergeWindow = TimeSpan.Zero };

    private static Task<PitchAnalysis> Sync(Func<PitchAnalysis> work) => Task.FromResult(work());

    private static AudioClip TwoNotes() => AudioClip.FromInterleaved(
        PitchLogicTests.Tone(1.1, t => t < 0.5 ? 69.35 : t < 0.6 ? double.NaN : 72), 1, Rate);

    private static AudioClip OneNote() => AudioClip.FromInterleaved(PitchLogicTests.Tone(0.6, _ => 64), 1, Rate);

    private async Task<PitchEditPage> LoadedPage(AudioClip? clip = null)
    {
        var page = new PitchEditPage(Sync) { History = _history };
        await page.LoadAsync(clip ?? TwoNotes());
        return page;
    }

    [Fact]
    public async Task 読み込みと解析は積まない()
    {
        PitchEditPage page = await LoadedPage();
        Assert.Same(_history, page.History);
        Assert.Equal(2, page.Notes.Count);
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public async Task 上下_寄せる_ビブラート_を1手ずつ戻す()
    {
        PitchEditPage page = await LoadedPage();
        PitchNoteViewModel note = page.Notes[0];
        page.SelectedNote = note;
        page.ShiftUpCommand.Execute(null);
        Assert.Equal("音程を上下", _history.UndoName);
        note.CorrectionPercent = 50;
        Assert.Equal("正しい音へ寄せる", _history.UndoName);
        note.VibratoPercent = 150;
        Assert.Equal("ビブラートの変更", _history.UndoName);

        _history.Undo();
        Assert.Equal(100, note.VibratoPercent, 6);
        _history.Undo();
        Assert.Equal(0, note.CorrectionPercent, 6);
        _history.Undo();
        Assert.Equal(0, note.Shift);
        Assert.False(page.HasPendingEdits);
        Assert.Same(note, page.SelectedNote);   // 同じ帯なら選んだまま

        _history.Redo();
        Assert.Equal(1, note.Shift);
        Assert.True(page.HasPendingEdits);
    }

    [Fact]
    public async Task 同じ音の同じ値は続けて変えると1手()
    {
        PitchEditPage page = await LoadedPage();
        _history.MergeWindow = TimeSpan.FromMinutes(1);
        PitchNoteViewModel note = page.Notes[0];
        note.CorrectionPercent = 10;
        note.CorrectionPercent = 20;
        note.CorrectionPercent = 30;
        Assert.Single(_history.UndoNames);
        note.VibratoPercent = 50;          // 値がちがえば別の手
        page.Notes[1].VibratoPercent = 50; // 音がちがえば別の手
        Assert.Equal(3, _history.UndoNames.Count);
    }

    [Fact]
    public async Task 範囲外で変わらなければ積まない()
    {
        PitchEditPage page = await LoadedPage();
        page.Notes[0].VibratoPercent = 100;   // 元のまま
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public async Task 選んだ帯を戻すはまとめない()
    {
        PitchEditPage page = await LoadedPage();
        _history.MergeWindow = TimeSpan.FromMinutes(1);
        page.SelectedNote = page.Notes[1];
        page.Notes[1].Shift = 2;
        page.ResetSelectedCommand.Execute(null);
        Assert.Equal(new[] { "音の編集を元に戻す", "音程を上下" }, _history.UndoNames);
        _history.Undo();
        Assert.Equal(2, page.Notes[1].Shift);
    }

    [Fact]
    public async Task ドラッグは離したときに1手()
    {
        PitchEditPage page = await LoadedPage();
        PitchNoteViewModel note = page.Notes[0];
        page.BeginNoteDrag();
        note.Shift = 1;
        note.Shift = 2;
        note.Shift = 3;
        Assert.False(_history.CanUndo);
        page.EndNoteDrag();
        Assert.Equal(new[] { "音程を上下" }, _history.UndoNames);
        _history.Undo();
        Assert.Equal(0, note.Shift);
    }

    [Fact]
    public async Task 全部補正と全部戻すは1手()
    {
        PitchEditPage page = await LoadedPage();
        page.CorrectAllCommand.Execute(null);
        Assert.Equal(new[] { "すべて正しい音へ寄せる" }, _history.UndoNames);
        Assert.All(page.Notes, n => Assert.Equal(100, n.CorrectionPercent, 6));

        page.ResetAllCommand.Execute(null);
        Assert.Equal("音程をすべて元に戻す", _history.UndoName);
        _history.Undo();
        Assert.All(page.Notes, n => Assert.Equal(100, n.CorrectionPercent, 6));
        _history.Undo();
        Assert.False(page.HasPendingEdits);
    }

    [Fact]
    public async Task 写しに戻す_別の音なら帯を作り直す()
    {
        PitchEditPage page = await LoadedPage();
        page.Notes[1].Shift = -3;
        object snapshot = page.CaptureSnapshot();
        page.SelectedNote = page.Notes[0];

        await page.LoadAsync(OneNote());
        Assert.Single(page.Notes);
        page.SelectedNote = page.Notes[0];

        page.RestoreSnapshot(snapshot);
        Assert.Equal(2, page.Notes.Count);
        Assert.Equal(-3, page.Notes[1].Shift);
        Assert.Null(page.SelectedNote);
        Assert.Equal(1.1, page.DurationSeconds, 3);
        Assert.False(page.IsAnalyzing);
        Assert.StartsWith("2 個の音", page.StatusText);
        Assert.True(page.HasPendingEdits);
    }

    [Fact]
    public async Task 写しに戻す_帯の数がちがう同じ線()
    {
        // 帯の数だけがちがう写し（ありえない組み合わせだが、作り直す側へ行くことを確かめる）
        PitchEditPage page = await LoadedPage();
        var state = (PitchState)page.CaptureSnapshot();
        page.RestoreSnapshot(state with { Edits = state.Edits.Take(1).ToArray() });
        Assert.Single(page.Notes);
    }

    [Fact]
    public async Task 写しに戻す_帯の数が同じでも区間がちがえば作り直す()
    {
        PitchEditPage page = await LoadedPage();
        PitchNoteViewModel first = page.Notes[0];
        var state = (PitchState)page.CaptureSnapshot();
        PitchNoteEdit[] moved = state.Edits.Select(e => new PitchNoteEdit(e.Segment with { EndFrame = e.Segment.EndFrame - 1 })).ToArray();
        page.RestoreSnapshot(state with { Edits = moved });
        Assert.Equal(2, page.Notes.Count);
        Assert.NotSame(first, page.Notes[0]);
        Assert.Equal(moved[0].Segment, page.Notes[0].Edit.Segment);
    }

    [Fact]
    public async Task 写しに戻す_閉じた状態と解析の途中()
    {
        var empty = (PitchState)new PitchEditPage(Sync).CaptureSnapshot();
        PitchEditPage page = await LoadedPage();
        page.RestoreSnapshot(empty);
        Assert.Empty(page.Notes);
        Assert.Null(page.Track);
        Assert.Equal(0, page.DurationSeconds);
        Assert.StartsWith("音声ファイルを開くと", page.StatusText);

        // 解析の途中の写し（音はあるが線がない）なら調べ直す
        AudioClip clip = TwoNotes();
        page.RestoreSnapshot(new PitchState(clip, null, Array.Empty<PitchNoteEdit>()));
        Assert.Equal(2, page.Notes.Count);
        Assert.NotNull(page.Track);
    }

    [Fact]
    public async Task 写しでないものは無視する()
    {
        PitchEditPage page = await LoadedPage();
        page.Notes[0].Shift = 1;
        page.RestoreSnapshot(42);
        Assert.Equal(1, page.Notes[0].Shift);
    }

    [Fact]
    public void 写しの比べ方()
    {
        AudioClip clip = OneNote();
        var a = new PitchState(clip, null, new[] { new PitchNoteEdit(new PitchSegment(0, 10, 60)) });
        Assert.True(a.Equals(a with { Edits = new[] { new PitchNoteEdit(new PitchSegment(0, 10, 60)) } }));
        Assert.Equal(a.GetHashCode(), (a with { Edits = a.Edits.ToArray() }).GetHashCode());
        Assert.False(a.Equals(null));
        Assert.False(a.Equals(a with { Clip = null }));
        Assert.False(a.Equals(a with { Track = new PitchTrack(new float[1], Rate) }));
        Assert.False(a.Equals(a with { Edits = new[] { new PitchNoteEdit(new PitchSegment(0, 10, 60), Shift: 1) } }));
    }
}
