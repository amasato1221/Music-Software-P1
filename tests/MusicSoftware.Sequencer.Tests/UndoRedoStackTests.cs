using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>UndoHistory と各操作のテスト。</summary>
public class UndoHistoryTests
{
    private sealed class Counter : IEditCommand
    {
        public int Value;

        public string Name => "数える";

        public void Execute() => Value++;

        public void Undo() => Value--;
    }

    [Fact]
    public void 作成_上限が0_例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UndoHistory(0));
        Assert.Equal(UndoHistory.DefaultLimit, new UndoHistory().Limit);
    }

    [Fact]
    public void 実行_元に戻す_やり直し()
    {
        var s = new UndoHistory();
        var c = new Counter();
        int changed = 0;
        s.Changed += (_, _) => changed++;
        Assert.False(s.CanUndo);
        Assert.Null(s.UndoName);
        Assert.False(s.Undo());
        Assert.False(s.Redo());

        s.Execute(c);
        Assert.Equal(1, c.Value);
        Assert.True(s.CanUndo);
        Assert.Equal("数える", s.UndoName);
        Assert.True(s.Undo());
        Assert.Equal(0, c.Value);
        Assert.True(s.CanRedo);
        Assert.Equal("数える", s.RedoName);
        Assert.True(s.Redo());
        Assert.Equal(1, c.Value);
        Assert.Null(s.RedoName);
        Assert.Equal(3, changed);
    }

    [Fact]
    public void 新しい操作でやり直しは消える()
    {
        var s = new UndoHistory();
        s.Execute(new Counter());
        s.Undo();
        s.Record(new Counter());
        Assert.False(s.CanRedo);
    }

    [Fact]
    public void Nullは例外()
    {
        var s = new UndoHistory();
        Assert.Throws<ArgumentNullException>(() => s.Execute(null!));
        Assert.Throws<ArgumentNullException>(() => s.Record(null!));
    }

    [Fact]
    public void 変更の有無_保存時点との比較()
    {
        var s = new UndoHistory();
        Assert.False(s.IsDirty);
        s.Execute(new Counter());
        Assert.True(s.IsDirty);
        s.MarkSaved();
        Assert.False(s.IsDirty);
        s.Undo();
        Assert.True(s.IsDirty);
        s.Redo();
        Assert.False(s.IsDirty);
        s.Clear();
        Assert.False(s.IsDirty);
        Assert.False(s.CanUndo);
    }

    [Fact]
    public void 上限を超えると古い操作を捨てる_何もない状態で保存していたら戻れない()
    {
        var s = new UndoHistory(2);
        var c = new Counter();
        s.Execute(c);
        s.Execute(c);
        s.Execute(c);
        Assert.True(s.Undo());
        Assert.True(s.Undo());
        Assert.False(s.Undo());
        Assert.Equal(1, c.Value);

        // 保存した時点（何もない状態）が捨てられたので、変更ありのまま
        Assert.True(s.IsDirty);
    }

    [Fact]
    public void 上限を超えると古い操作を捨てる_捨てた操作の直後で保存していたら一番下が保存時点()
    {
        var s = new UndoHistory(2);
        var c = new Counter();
        s.Execute(c);
        s.MarkSaved();
        s.Execute(c);
        s.Execute(c);
        Assert.True(s.IsDirty);
        s.Undo();
        s.Undo();
        Assert.False(s.IsDirty);
    }

    [Fact]
    public void 上限を超えると古い操作を捨てる_保存時点が別の操作なら影響なし()
    {
        var s = new UndoHistory(2);
        var c = new Counter();
        s.Execute(c);
        s.Execute(c);
        var saved = new Counter();
        s.Execute(saved);
        s.MarkSaved();
        s.Execute(c);
        Assert.True(s.IsDirty);
        s.Undo();
        Assert.False(s.IsDirty);
    }

    [Fact]
    public void ノートの追加と削除()
    {
        var t = new SequencerTrack();
        var n = new NoteEvent(0, 10, 60, 100);
        var add = new AddNotesCommand(t, new[] { n });
        Assert.Equal("ノートの追加", add.Name);
        Assert.Single(add.Notes);
        add.Execute();
        Assert.Contains(n, t.Notes);
        add.Undo();
        Assert.Empty(t.Notes);

        t.Notes.Add(n);
        var remove = new RemoveNotesCommand(t, new[] { n }, "消す");
        Assert.Equal("消す", remove.Name);
        remove.Execute();
        Assert.Empty(t.Notes);
        remove.Undo();
        Assert.Contains(n, t.Notes);
        Assert.Throws<ArgumentNullException>(() => new AddNotesCommand(null!, Array.Empty<NoteEvent>()));
        Assert.Throws<ArgumentNullException>(() => new RemoveNotesCommand(null!, Array.Empty<NoteEvent>()));
        Assert.Equal("ノートの削除", new RemoveNotesCommand(t, Array.Empty<NoteEvent>()).Name);
    }

    [Fact]
    public void ノートの変更()
    {
        var n = new NoteEvent(0, 10, 60, 100);
        var cmd = new ChangeNotesCommand(new[] { (n, n.Clone(), new NoteEvent(5, 20, 62, 90)) }, "移動");
        Assert.Equal("移動", cmd.Name);
        Assert.Equal(1, cmd.Count);
        cmd.Execute();
        Assert.Equal((5L, 20L, 62, 90), (n.StartTick, n.LengthTicks, n.Note, n.Velocity));
        cmd.Undo();
        Assert.Equal((0L, 10L, 60, 100), (n.StartTick, n.LengthTicks, n.Note, n.Velocity));
    }

    [Fact]
    public void トラックの追加と削除()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        var t = new SequencerTrack { Name = "新" };
        var add = new AddTrackCommand(p, t, 99);
        Assert.Equal("トラックの追加", add.Name);
        add.Execute();
        Assert.Same(t, p.Tracks[1]);
        add.Undo();
        Assert.Single(p.Tracks);

        p.Tracks.Insert(0, t);
        var remove = new RemoveTrackCommand(p, t);
        Assert.Equal("トラックの削除", remove.Name);
        remove.Execute();
        Assert.Single(p.Tracks);
        remove.Undo();
        Assert.Same(t, p.Tracks[0]);

        Assert.Throws<ArgumentNullException>(() => new AddTrackCommand(null!, t, 0));
        Assert.Throws<ArgumentNullException>(() => new AddTrackCommand(p, null!, 0));
        Assert.Throws<ArgumentNullException>(() => new RemoveTrackCommand(null!, t));
        Assert.Throws<ArgumentNullException>(() => new RemoveTrackCommand(p, null!));
    }

    [Fact]
    public void トラックの削除_見つからないトラックを戻すと先頭へ()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        var t = new SequencerTrack();
        var remove = new RemoveTrackCommand(p, t);
        remove.Execute();
        remove.Undo();
        Assert.Same(t, p.Tracks[0]);
    }
}
