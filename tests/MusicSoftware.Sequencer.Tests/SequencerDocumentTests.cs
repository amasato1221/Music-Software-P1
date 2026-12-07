using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>SequencerDocument のテスト。</summary>
public class SequencerDocumentTests
{
    [Fact]
    public void 作成_トラック1つを選択_変更なし()
    {
        var d = new SequencerDocument();
        Assert.Single(d.Project.Tracks);
        Assert.Equal(0, d.SelectedTrackIndex);
        Assert.Same(d.Project.Tracks[0], d.SelectedTrack);
        Assert.False(d.IsDirty);
        Assert.Null(d.FilePath);
    }

    [Fact]
    public void 選択_範囲内に丸める_変わったときだけ通知()
    {
        var d = new SequencerDocument();
        d.Project.Tracks.Add(new SequencerTrack());
        int count = 0;
        d.SelectedTrackChanged += (_, _) => count++;
        d.SelectedTrackIndex = 5;
        Assert.Equal(1, d.SelectedTrackIndex);
        d.SelectedTrackIndex = 1;
        d.SelectedTrackIndex = -3;
        Assert.Equal(0, d.SelectedTrackIndex);
        Assert.Equal(2, count);
    }

    [Fact]
    public void 選択_トラックがなければマイナス1()
    {
        var d = new SequencerDocument();
        d.Load(new SequencerProject(), null);
        Assert.Equal(-1, d.SelectedTrackIndex);
        Assert.Null(d.SelectedTrack);
        d.SelectedTrackIndex = 0;
        Assert.Equal(-1, d.SelectedTrackIndex);
    }

    [Fact]
    public void 読み込み_履歴を消して変更なし_通知()
    {
        var d = new SequencerDocument();
        d.History.Execute(new AddNotesCommand(d.SelectedTrack!, new[] { new NoteEvent(0, 1, 60, 1) }));
        Assert.True(d.IsDirty);
        int replaced = 0;
        int changed = 0;
        d.ProjectReplaced += (_, _) => replaced++;
        d.Changed += (_, _) => changed++;
        var p = SequencerProject.CreateDefault();
        d.Load(p, "a.msproj");
        Assert.Same(p, d.Project);
        Assert.Equal("a.msproj", d.FilePath);
        Assert.False(d.IsDirty);
        Assert.False(d.History.CanUndo);
        Assert.Equal(1, replaced);
        Assert.True(changed >= 1);
        Assert.Throws<ArgumentNullException>(() => d.Load(null!, null));
    }

    [Fact]
    public void 設定の変更と保存()
    {
        var d = new SequencerDocument();
        d.MarkSettingsChanged();
        Assert.True(d.IsDirty);
        d.MarkSaved("b.msproj");
        Assert.False(d.IsDirty);
        Assert.Equal("b.msproj", d.FilePath);
    }

    [Fact]
    public void 元に戻すでトラックが減ったら選択を直す()
    {
        var d = new SequencerDocument();
        var t = new SequencerTrack();
        d.History.Execute(new AddTrackCommand(d.Project, t, 1));
        d.SelectedTrackIndex = 1;
        int count = 0;
        d.SelectedTrackChanged += (_, _) => count++;
        d.History.Undo();
        Assert.Equal(0, d.SelectedTrackIndex);
        Assert.Equal(1, count);

        // すべてのトラックが消えたら -1
        d.History.Execute(new RemoveTrackCommand(d.Project, d.Project.Tracks[0]));
        Assert.Equal(-1, d.SelectedTrackIndex);
    }

    [Fact]
    public void 選択_履歴を通さずにトラックが消えたら選択中はなし()
    {
        var d = new SequencerDocument();
        d.Project.Tracks.Clear();
        Assert.Null(d.SelectedTrack);
    }

    [Fact]
    public void 元に戻すで選択を直す_通知先がなくてもよい()
    {
        var d = new SequencerDocument();
        d.History.Execute(new AddTrackCommand(d.Project, new SequencerTrack(), 1));
        d.SelectedTrackIndex = 1;
        d.History.Undo();
        Assert.Equal(0, d.SelectedTrackIndex);
    }
}
