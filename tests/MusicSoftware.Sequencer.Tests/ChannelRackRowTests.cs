using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>チャンネルラックの行（強さ・並べ替え・選択の印・ミキサーの行き先）のテスト。</summary>
public sealed class ChannelRackRowTests
{
    private readonly SequencerDocument _doc = new();
    private readonly List<TrackViewModel> _tracks = new();
    private readonly StepSequencerViewModel _steps;

    public ChannelRackRowTests()
    {
        _doc.Project.Tracks[0].StepNote = 36;
        _doc.Project.Tracks[0].Name = "キック";
        _doc.Project.Tracks.Add(new SequencerTrack { Name = "ピアノ" });
        _doc.Project.Tracks.Add(new SequencerTrack { Name = "ハイハット", StepNote = 42 });
        _doc.History.Changed += (_, _) => Sync();
        Sync();
        _steps = new StepSequencerViewModel(_doc, () => _tracks);
        _steps.Refresh();
    }

    private StepRowViewModel Row(string name) => _steps.Rows.Single(r => r.Track.Name == name);

    private string[] Names => _doc.Project.Tracks.Select(t => t.Name).ToArray();

    private void Sync()
    {
        if (_tracks.Select(t => t.Model).SequenceEqual(_doc.Project.Tracks))
        {
            return;
        }

        _tracks.Clear();
        for (int i = 0; i < _doc.Project.Tracks.Count; i++)
        {
            _tracks.Add(new TrackViewModel(_doc.Project.Tracks[i], i + 1, _doc.History));
        }

        _steps?.Refresh();
    }

    // ───── 強さ ─────

    [Fact]
    public void 強さ_オンのステップは強さで濃くなり_オフは0()
    {
        StepCellViewModel cell = Row("キック").Cells[0];
        Assert.False(cell.IsOn);
        Assert.Equal(0, cell.Velocity);
        Assert.Equal(0, cell.Level);
        Assert.Equal("クリックで置く", cell.ToolTip);
        Assert.False(cell.ChangeVelocity(8)); // オフは変えられない

        var changed = new List<string?>();
        cell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        cell.ToggleCommand.Execute(null);
        _steps.Refresh();
        Assert.True(cell.IsOn);
        Assert.Equal(StepSequencerViewModel.DefaultVelocity, cell.Velocity);
        Assert.Equal(0.35 + (0.65 * 100 / 127), cell.Level, 6);
        Assert.Equal("強さ 100（ホイールで変える。クリックで消す）", cell.ToolTip);
        Assert.Contains(nameof(cell.IsOn), changed);
        Assert.Contains(nameof(cell.Level), changed);

        // 同じ値で更新しても知らせない
        changed.Clear();
        _steps.Refresh();
        Assert.DoesNotContain(nameof(cell.Velocity), changed);
    }

    [Fact]
    public void 強さ_変えると元に戻せて_続けた分は1つにまとまる()
    {
        StepRowViewModel kick = Row("キック");
        _steps.Toggle(kick, 2);
        _steps.Refresh();
        int undoCount = _doc.History.UndoNames.Count;

        Assert.True(kick.Cells[2].ChangeVelocity(8));
        Assert.True(_steps.ChangeVelocity(kick, 2, 8));
        _steps.Refresh();
        Assert.Equal(116, kick.Cells[2].Velocity);
        Assert.Equal("ステップの強さ", _doc.History.UndoName);
        Assert.Equal(undoCount + 1, _doc.History.UndoNames.Count); // まとまる

        _doc.History.Undo();
        _steps.Refresh();
        Assert.Equal(100, kick.Cells[2].Velocity);
        _doc.History.Redo();
        _steps.Refresh();
        Assert.Equal(116, kick.Cells[2].Velocity);
    }

    [Theory]
    [InlineData(100, 50, 127)]
    [InlineData(100, -200, 1)]
    public void 強さ_1から127に丸める(int start, int delta, int expected)
    {
        StepRowViewModel kick = Row("キック");
        kick.Track.Model.Notes.Add(new NoteEvent(0, 120, 36, start));
        Assert.True(_steps.ChangeVelocity(kick, 0, delta));
        Assert.Equal(expected, kick.Track.Model.Notes[0].Velocity);

        // 上限・下限のままなら変わらない
        Assert.False(_steps.ChangeVelocity(kick, 0, delta));
    }

    [Fact]
    public void 強さ_同じステップの複数のノートを一緒に変え_表示は最大()
    {
        StepRowViewModel kick = Row("キック");
        kick.Track.Model.Notes.Add(new NoteEvent(0, 60, 36, 40));
        kick.Track.Model.Notes.Add(new NoteEvent(60, 60, 36, 90));
        _steps.Refresh();
        Assert.Equal(90, kick.Cells[0].Velocity);
        Assert.True(_steps.ChangeVelocity(kick, 0, 10));
        Assert.Equal(new[] { 50, 100 }, kick.Track.Model.Notes.Select(n => n.Velocity));
        _doc.History.Undo();
        Assert.Equal(new[] { 40, 90 }, kick.Track.Model.Notes.Select(n => n.Velocity));
    }

    // 変えられる条件：ステップ入力の行 ∧ 0≦番号 ∧ 番号＜ステップ数（∧ オン ∧ 変わる）
    [Theory]
    [InlineData("ピアノ", 0)] // ステップ入力の行でない
    [InlineData("キック", -1)] // 番号が負
    [InlineData("キック", 16)] // 番号がステップ数以上
    [InlineData("キック", 5)] // オフのステップ
    public void 強さ_変えられないときはfalse(string row, int index)
    {
        Row("ピアノ").Track.Model.Notes.Add(new NoteEvent(0, 120, 60, 100));
        Assert.False(_steps.ChangeVelocity(Row(row), index, 8));
        Assert.False(_doc.History.CanUndo);
    }

    [Fact]
    public void 強さ_nullは例外() => Assert.Throws<ArgumentNullException>(() => _steps.ChangeVelocity(null!, 0, 1));

    // ───── 並べ替え ─────

    [Fact]
    public void 並べ替え_上下に動かし元に戻せて_選択中のトラックはそのまま()
    {
        _doc.SelectedTrackIndex = 0; // キック
        Row("キック").MoveDownCommand.Execute(null);
        Assert.Equal(new[] { "ピアノ", "キック", "ハイハット" }, Names);
        Assert.Equal(1, _doc.SelectedTrackIndex);
        Assert.Equal("トラックの並べ替え", _doc.History.UndoName);
        Assert.Equal(new[] { "ピアノ", "キック", "ハイハット" }, _steps.Rows.Select(r => r.Track.Name)); // 行も作り直す

        Row("ハイハット").MoveUpCommand.Execute(null);
        Assert.Equal(new[] { "ピアノ", "ハイハット", "キック" }, Names);
        Assert.Equal(2, _doc.SelectedTrackIndex);

        _doc.History.Undo();
        _doc.History.Undo();
        Assert.Equal(new[] { "キック", "ピアノ", "ハイハット" }, Names);
    }

    // 動かせる条件：行がある ∧ 量≠0 ∧ 0≦移動先 ∧ 移動先＜行数
    [Theory]
    [InlineData("キック", -1)] // 先頭より上
    [InlineData("ハイハット", 1)] // 末尾より下
    [InlineData("ピアノ", 0)] // 動かさない
    public void 並べ替え_端を越えるときはfalse(string row, int offset)
    {
        Assert.False(_steps.MoveRow(Row(row), offset));
        Assert.False(_doc.History.CanUndo);
    }

    [Fact]
    public void 並べ替え_無い行やnull()
    {
        StepRowViewModel removed = Row("ピアノ");
        _doc.Project.Tracks.Remove(removed.Track.Model);
        Assert.False(_steps.MoveRow(removed, 1));
        Assert.Throws<ArgumentNullException>(() => _steps.MoveRow(null!, 1));
    }

    [Fact]
    public void 並べ替え_トラックが無い選択でも動かせる()
    {
        // 選択中のトラックが無い（範囲外の番号を入れても丸められるため、全部消してから足す）
        var doc = new SequencerDocument();
        doc.Project.Tracks.Clear();
        doc.SelectedTrackIndex = -1;
        doc.Project.Tracks.Add(new SequencerTrack { Name = "A" });
        doc.Project.Tracks.Add(new SequencerTrack { Name = "B" });
        var tracks = doc.Project.Tracks.Select((t, i) => new TrackViewModel(t, i + 1, doc.History)).ToList();
        var steps = new StepSequencerViewModel(doc, () => tracks);
        steps.Refresh();
        Assert.Null(doc.SelectedTrack);
        Assert.True(steps.MoveRow(steps.Rows[0], 1));
        Assert.Equal(new[] { "B", "A" }, doc.Project.Tracks.Select(t => t.Name));
    }

    // ───── 選択の印 ─────

    [Fact]
    public void 選択の印_選択中のトラックの行だけ()
    {
        Assert.True(Row("キック").IsSelected);
        Assert.False(Row("ピアノ").IsSelected);
        _doc.SelectedTrackIndex = 1;
        _steps.UpdateSelection();
        Assert.False(Row("キック").IsSelected);
        Assert.True(Row("ピアノ").IsSelected);
    }

    // ───── ミキサーの行き先 ─────

    [Fact]
    public void 行き先_送りが無ければマスターだけ()
    {
        StepRowViewModel kick = Row("キック");
        Assert.Equal("―", kick.RouteText);
        Assert.Equal("ミキサー：マスターへ出す（バスへの送りなし）", kick.RouteToolTip);

        // 送り量が 0 の送りは数えない
        kick.Track.Model.Sends.Add(new TrackSend { Bus = 1, Level = 0 });
        Assert.Equal("―", kick.RouteText);
    }

    [Fact]
    public void 行き先_送り量のあるバスを小さい順に重複なしで出す()
    {
        StepRowViewModel kick = Row("キック");
        kick.Track.Model.Sends.Add(new TrackSend { Bus = 2, Level = 0.5f });
        kick.Track.Model.Sends.Add(new TrackSend { Bus = 0, Level = 0.2f });
        kick.Track.Model.Sends.Add(new TrackSend { Bus = 2, Level = 0.1f, PreFader = true });
        var changed = new List<string?>();
        kick.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _steps.Refresh();
        Assert.Equal("B1+3", kick.RouteText);
        Assert.Equal("ミキサー：マスターへ出し、バス1・バス3へも送る", kick.RouteToolTip);
        Assert.Contains(nameof(kick.RouteText), changed);
    }
}
