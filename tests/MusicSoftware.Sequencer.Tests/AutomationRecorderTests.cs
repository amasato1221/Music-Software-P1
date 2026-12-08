using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>パラメーターの決まり・記録・元に戻せる操作のテスト。</summary>
public class AutomationRecorderTests
{
    private static AutomationPoint P(long tick, double value) => new(tick, value);

    // ───── AutomationParameters ─────

    [Theory]
    [InlineData(0, "-∞ dB")]
    [InlineData(-1, "-∞ dB")]
    [InlineData(1, "0.0 dB")]
    [InlineData(2, "0.0 dB")]
    [InlineData(0.5, "-6.0 dB")]
    public void 音量の表示(double value, string expected)
    {
        Assert.Equal(expected, AutomationParameters.FormatVolume(value));
    }

    [Theory]
    [InlineData(0.5, "C")]
    [InlineData(0, "L100")]
    [InlineData(0.25, "L50")]
    [InlineData(1, "R100")]
    [InlineData(0.65, "R30")]
    [InlineData(-3, "L100")]
    public void パンの表示(double value, string expected)
    {
        Assert.Equal(expected, AutomationParameters.FormatPan(value));
    }

    [Fact]
    public void ID_表示_自前のパラメーター()
    {
        Assert.Equal("insert.0.mix", AutomationParameters.Insert(0, "mix"));
        Assert.Equal("send.2.level", AutomationParameters.Send(2));
        Assert.True(AutomationParameters.IsBuiltIn("track.volume"));
        Assert.True(AutomationParameters.IsBuiltIn("track.pan"));
        Assert.False(AutomationParameters.IsBuiltIn("insert.0.mix"));
        Assert.Equal("50%", AutomationParameters.FormatPercent(0.5));
        Assert.Equal("100%", AutomationParameters.FormatPercent(3));
        Assert.Equal(new[] { "track.volume", "track.pan" }, AutomationParameters.BuiltIn.Select(p => p.Id));
        Assert.Equal("音量", AutomationParameters.VolumeInfo.DisplayName);
        Assert.Equal("C", AutomationParameters.PanInfo.Format(0.5));
    }

    // ───── AutomationLane・SequencerTrack ─────

    [Fact]
    public void レーン_作成とトラックからの検索()
    {
        Assert.Throws<ArgumentNullException>(() => new AutomationLane(null!));
        var lane = new AutomationLane("track.pan");
        Assert.True(lane.IsVisible);
        Assert.Empty(lane.Points);
        Assert.Equal(string.Empty, new AutomationLane().ParameterId);
        var track = new SequencerTrack();
        Assert.Null(track.FindLane("track.pan"));
        track.Automation.Add(lane);
        Assert.Same(lane, track.FindLane("track.pan"));
    }

    // ───── AutomationRecorder ─────

    [Fact]
    public void 記録_始める前は何もしない()
    {
        var rec = new AutomationRecorder();
        var track = new SequencerTrack();
        Assert.False(rec.Write(track, "track.volume", 0, 0.5));
        Assert.False(rec.IsTouched(track, "track.volume"));
        Assert.Empty(rec.Stop(100));
        Assert.Throws<ArgumentNullException>(() => rec.Write(null!, "x", 0, 0));
        Assert.Throws<ArgumentNullException>(() => rec.Write(track, null!, 0, 0));
    }

    [Fact]
    public void 記録_止めるまで最後の値を保つ()
    {
        var rec = new AutomationRecorder();
        var track = new SequencerTrack();
        rec.Start();
        Assert.True(rec.IsRecording);
        Assert.True(rec.Write(track, "track.volume", 100, 0.2));
        Assert.True(rec.IsTouched(track, "track.volume"));
        Assert.False(rec.IsTouched(track, "track.pan"));
        rec.Write(track, "track.volume", 200, 0.4);
        rec.Write(track, "track.volume", 200, 0.6); // 同じ位置は最後の値
        IReadOnlyList<AutomationTake> takes = rec.Stop(480);
        Assert.False(rec.IsRecording);
        Assert.False(rec.IsTouched(track, "track.volume"));
        AutomationTake take = Assert.Single(takes);
        Assert.Same(track, take.Track);
        Assert.Equal("track.volume", take.ParameterId);
        Assert.Equal(100, take.StartTick);
        Assert.Equal(480, take.EndTick);
        Assert.Equal(new[] { P(100, 0.2), P(200, 0.6), P(480, 0.6) }, take.Points);
    }

    [Fact]
    public void 記録_止めた位置が最後の点より前なら最後の点まで()
    {
        var rec = new AutomationRecorder();
        var track = new SequencerTrack();
        rec.Start();
        rec.Write(track, "track.pan", -30, 3); // 位置は0、値は1に直す
        rec.Write(track, "track.pan", 50, 0.5);
        AutomationTake take = Assert.Single(rec.Stop(10));
        Assert.Equal(50, take.EndTick);
        Assert.Equal(new[] { P(0, 1), P(50, 0.5) }, take.Points);
    }

    [Fact]
    public void 記録_ループで戻ったら区切る_パラメーターごとに分ける()
    {
        var rec = new AutomationRecorder();
        var a = new SequencerTrack();
        rec.Start();
        rec.Write(a, "track.volume", 1000, 0.1);
        rec.Write(a, "track.volume", 1500, 0.3);
        rec.Write(a, "track.volume", 200, 0.9); // ループの始めへ戻った
        rec.Write(a, "track.pan", 300, 0.5);
        IReadOnlyList<AutomationTake> takes = rec.Stop(400);
        Assert.Equal(3, takes.Count);
        Assert.Equal((1000L, 1500L), (takes[0].StartTick, takes[0].EndTick));
        Assert.Equal(new[] { P(1000, 0.1), P(1500, 0.3) }, takes[0].Points);
        Assert.Contains(takes, t => t.ParameterId == "track.volume" && t.StartTick == 200 && t.EndTick == 400);
        Assert.Contains(takes, t => t.ParameterId == "track.pan" && t.StartTick == 300 && t.EndTick == 400);
    }

    [Fact]
    public void 記録_始め直すと前の記録は捨てる_点は間引く()
    {
        var rec = new AutomationRecorder();
        var track = new SequencerTrack();
        rec.Start();
        rec.Write(track, "track.volume", 0, 0.1);
        rec.Start();
        for (int i = 0; i <= 10; i++)
        {
            rec.Write(track, "track.volume", i * 10, i * 0.05); // 直線
        }

        AutomationTake take = Assert.Single(rec.Stop(100));
        Assert.Equal(new[] { P(0, 0), P(100, 0.5) }, take.Points);
    }

    // ───── 元に戻せる操作 ─────

    [Fact]
    public void 操作_点の入れ替え()
    {
        var lane = new AutomationLane("track.volume") { Points = { P(0, 0.1) } };
        var cmd = new SetAutomationPointsCommand(lane, lane.Points, new[] { P(0, 0.9), P(10, 0.2) }, "名前");
        Assert.Equal("名前", cmd.Name);
        cmd.Execute();
        Assert.Equal(new[] { P(0, 0.9), P(10, 0.2) }, lane.Points);
        cmd.Undo();
        Assert.Equal(new[] { P(0, 0.1) }, lane.Points);
        Assert.Throws<ArgumentNullException>(() => new SetAutomationPointsCommand(null!, lane.Points, lane.Points, "x"));
        Assert.Throws<ArgumentNullException>(() => new SetAutomationPointsCommand(lane, null!, lane.Points, "x"));
        Assert.Throws<ArgumentNullException>(() => new SetAutomationPointsCommand(lane, lane.Points, null!, "x"));
    }

    [Fact]
    public void 操作_レーンの追加と削除_元の場所に戻る()
    {
        var track = new SequencerTrack();
        var vol = new AutomationLane("track.volume");
        var pan = new AutomationLane("track.pan");
        var history = new UndoHistory();
        history.Execute(new AddAutomationLaneCommand(track, vol));
        history.Execute(new AddAutomationLaneCommand(track, pan));
        Assert.Equal("オートメーションの追加", history.UndoName);
        history.Execute(new RemoveAutomationLaneCommand(track, vol));
        Assert.Equal("オートメーションの削除", history.UndoName);
        Assert.Equal(new[] { pan }, track.Automation);
        history.Undo();
        Assert.Equal(new[] { vol, pan }, track.Automation);
        history.Undo();
        Assert.Equal(new[] { vol }, track.Automation);

        Assert.Throws<ArgumentNullException>(() => new AddAutomationLaneCommand(null!, vol));
        Assert.Throws<ArgumentNullException>(() => new AddAutomationLaneCommand(track, null!));
        Assert.Throws<ArgumentNullException>(() => new RemoveAutomationLaneCommand(null!, vol));
        Assert.Throws<ArgumentNullException>(() => new RemoveAutomationLaneCommand(track, null!));
    }

    [Fact]
    public void 操作_実行前に元に戻しても何もしない()
    {
        var track = new SequencerTrack();
        var lane = new AutomationLane("track.volume");
        new RemoveAutomationLaneCommand(track, lane).Undo();
        Assert.Empty(track.Automation);
    }

    [Fact]
    public void 操作_記録はまとめて元に戻す()
    {
        var track = new SequencerTrack();
        var lane = new AutomationLane("track.pan");
        var cmd = new RecordAutomationCommand(new IEditCommand[]
        {
            new AddAutomationLaneCommand(track, lane),
            new SetAutomationPointsCommand(lane, Array.Empty<AutomationPoint>(), new[] { P(0, 0.2) }, "記録"),
        });
        Assert.Equal(2, cmd.Count);
        Assert.Equal("オートメーションの記録", cmd.Name);
        cmd.Execute();
        Assert.Same(lane, track.FindLane("track.pan"));
        Assert.Single(lane.Points);
        cmd.Undo();
        Assert.Empty(track.Automation);
        Assert.Empty(lane.Points);
        Assert.Throws<ArgumentNullException>(() => new RecordAutomationCommand(null!));
    }
}
