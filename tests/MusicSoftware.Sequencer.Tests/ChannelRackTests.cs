using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// チャンネルラック（スイング・ピアノロールに重ねるトラックの範囲・行の並べ替え）のテスト。
/// 複合条件は各条件の真偽の組み合わせ（複数条件網羅）を InlineData で並べる。
/// </summary>
public sealed class ChannelRackTests
{
    // ───── StepSwing ─────

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(50, 50)]
    [InlineData(100, 100)]
    [InlineData(101, 100)]
    public void スイング_範囲に丸める(int input, int expected) => Assert.Equal(expected, StepSwing.Clamp(input));

    [Fact]
    public void スイング_ステップのティック数()
    {
        Assert.Throws<ArgumentNullException>(() => StepSwing.StepTicks(null!));
        Assert.Equal(120, StepSwing.StepTicks(new SequencerProject()));
        Assert.Equal(1, StepSwing.StepTicks(new SequencerProject { TicksPerQuarter = 2 }));
    }

    // 遅らせる条件：スイング≠0 ∧ ステップ入力の行 ∧ ステップ幅＞0 ∧ 裏のステップちょうど（4条件の真偽の組み合わせ）
    [Theory]
    [InlineData(50, true, 120, 120, 30)] // すべて真
    [InlineData(0, true, 120, 120, 0)] // スイング 0
    [InlineData(50, false, 120, 120, 0)] // ステップ入力の行でない
    [InlineData(50, true, 0, 120, 0)] // ステップ幅 0
    [InlineData(50, true, -5, 120, 0)] // ステップ幅が負
    [InlineData(50, true, 120, 0, 0)] // 表のステップ
    [InlineData(50, true, 120, 60, 0)] // 格子の間
    [InlineData(50, true, 120, 360, 30)] // 2 拍目の裏
    [InlineData(100, true, 120, 120, 60)] // 付点
    [InlineData(67, true, 120, 120, 40)] // ほぼ 3 連（切り捨て）
    [InlineData(150, true, 120, 120, 60)] // 範囲外は丸める
    [InlineData(0, false, 0, 0, 0)] // すべて偽
    public void スイング_遅らせる量(int percent, bool stepRow, long stepTicks, long start, long expected)
    {
        var track = new SequencerTrack { StepNote = stepRow ? 36 : null };
        Assert.Equal(expected, StepSwing.Delay(track, start, stepTicks, percent));
    }

    [Fact]
    public void スイング_トラックがnullは例外() =>
        Assert.Throws<ArgumentNullException>(() => StepSwing.Delay(null!, 0, 120, 50));

    [Fact]
    public void スイング_再生データでステップ入力の行の裏だけ遅らせる()
    {
        var project = new SequencerProject { Swing = 50 };
        var drum = new SequencerTrack { StepNote = 36 };
        drum.Notes.Add(new NoteEvent(0, 120, 36, 100));
        drum.Notes.Add(new NoteEvent(120, 120, 36, 100));
        var piano = new SequencerTrack();
        piano.Notes.Add(new NoteEvent(120, 120, 60, 100));
        project.Tracks.Add(drum);
        project.Tracks.Add(piano);

        PlaybackSnapshot snapshot = PlaybackSnapshot.Build(project, new[] { new FakeSynth(), new FakeSynth() });
        long[] drumOn = snapshot.Events.Where(e => e.Track == 0 && e.IsOn).Select(e => e.Tick).ToArray();
        long[] drumOff = snapshot.Events.Where(e => e.Track == 0 && !e.IsOn).Select(e => e.Tick).ToArray();
        Assert.Equal(new long[] { 0, 150 }, drumOn);
        Assert.Equal(new long[] { 120, 270 }, drumOff); // 長さは保つ
        Assert.Equal(120, snapshot.Events.Single(e => e.Track == 1 && e.IsOn).Tick); // ピアノはそのまま

        // 遅らせたノートが曲の終わりを越えるので、曲の長さを延ばす
        Assert.Equal(240, project.EndTick);
        Assert.Equal(270, snapshot.EndTick);
    }

    [Fact]
    public void スイング_0なら再生データは変わらずノートが無ければ曲の長さは0()
    {
        var project = new SequencerProject();
        var drum = new SequencerTrack { StepNote = 36 };
        drum.Notes.Add(new NoteEvent(120, 120, 36, 100));
        project.Tracks.Add(drum);
        PlaybackSnapshot snapshot = PlaybackSnapshot.Build(project, new[] { new FakeSynth() });
        Assert.Equal(120, snapshot.Events[0].Tick);
        Assert.Equal(240, snapshot.EndTick);

        PlaybackSnapshot empty = PlaybackSnapshot.Build(new SequencerProject { Swing = 50 }, Array.Empty<FakeSynth>());
        Assert.Equal(0, empty.EndTick);
    }

    // ───── GhostTracks ─────

    // ドラムの判定：StepNote あり ∨ IsDrum
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void 重ねる範囲_ドラムの判定(bool stepRow, bool isDrum, bool expected)
    {
        var track = new SequencerTrack { StepNote = stepRow ? 36 : null, IsDrum = isDrum };
        Assert.Equal(expected, GhostTracks.IsDrumTrack(track));
    }

    // 選択中か × 表示の範囲 × ドラムか
    [Theory]
    [InlineData(true, GhostTrackMode.All, false, false)]
    [InlineData(true, GhostTrackMode.ExceptDrums, false, false)]
    [InlineData(true, GhostTrackMode.None, true, false)]
    [InlineData(false, GhostTrackMode.All, true, true)]
    [InlineData(false, GhostTrackMode.All, false, true)]
    [InlineData(false, GhostTrackMode.ExceptDrums, true, false)]
    [InlineData(false, GhostTrackMode.ExceptDrums, false, true)]
    [InlineData(false, GhostTrackMode.None, true, false)]
    [InlineData(false, GhostTrackMode.None, false, false)]
    public void 重ねる範囲_判定(bool isSelected, GhostTrackMode mode, bool drum, bool expected)
    {
        var track = new SequencerTrack { IsDrum = drum };
        SequencerTrack? selected = isSelected ? track : new SequencerTrack();
        Assert.Equal(expected, GhostTracks.ShouldShow(track, selected, mode));
    }

    [Fact]
    public void 重ねる範囲_選択なし_nullは例外()
    {
        Assert.True(GhostTracks.ShouldShow(new SequencerTrack(), null, GhostTrackMode.ExceptDrums));
        Assert.False(GhostTracks.ShouldShow(new SequencerTrack(), null, (GhostTrackMode)99));
        Assert.Throws<ArgumentNullException>(() => GhostTracks.ShouldShow(null!, null, GhostTrackMode.All));
        Assert.Throws<ArgumentNullException>(() => GhostTracks.IsDrumTrack(null!));
    }

    [Theory]
    [InlineData(null, GhostTrackMode.ExceptDrums)]
    [InlineData("", GhostTrackMode.ExceptDrums)]
    [InlineData("All", GhostTrackMode.All)]
    [InlineData("None", GhostTrackMode.None)]
    [InlineData("ExceptDrums", GhostTrackMode.ExceptDrums)]
    [InlineData("xyz", GhostTrackMode.ExceptDrums)] // 読めない
    [InlineData("99", GhostTrackMode.ExceptDrums)] // 読めるが定義に無い
    public void 重ねる範囲_設定の文字列から読む(string? text, GhostTrackMode expected) => Assert.Equal(expected, GhostTracks.Parse(text));

    [Fact]
    public void 重ねる範囲_選択肢()
    {
        Assert.Equal(new[] { "ドラム以外", "すべて", "なし" }, GhostTracks.Choices.Select(c => c.Value));
        Assert.Equal(GhostTrackMode.ExceptDrums, GhostTracks.Choices[0].Key);
    }

    // ───── MoveTrackCommand ─────

    private static (SequencerProject Project, SequencerTrack[] Tracks) ThreeTracks()
    {
        var project = new SequencerProject();
        SequencerTrack[] tracks = Enumerable.Range(1, 3).Select(i => new SequencerTrack { Name = $"T{i}" }).ToArray();
        project.Tracks.AddRange(tracks);
        return (project, tracks);
    }

    [Fact]
    public void 並べ替え_実行と元に戻す()
    {
        (SequencerProject project, SequencerTrack[] t) = ThreeTracks();
        var command = new MoveTrackCommand(project, t[0], 2);
        Assert.Equal("トラックの並べ替え", command.Name);
        command.Execute();
        Assert.Equal(new[] { t[1], t[2], t[0] }, project.Tracks);
        command.Undo();
        Assert.Equal(t, project.Tracks);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(9, 2)]
    public void 並べ替え_移動先は端に丸める(int to, int expected)
    {
        (SequencerProject project, SequencerTrack[] t) = ThreeTracks();
        new MoveTrackCommand(project, t[1], to).Execute();
        Assert.Equal(expected, project.Tracks.IndexOf(t[1]));
    }

    [Fact]
    public void 並べ替え_同じ位置や無いトラックは何もしない()
    {
        (SequencerProject project, SequencerTrack[] t) = ThreeTracks();
        var same = new MoveTrackCommand(project, t[1], 1);
        same.Execute();
        same.Undo();
        Assert.Equal(t, project.Tracks);

        var missing = new MoveTrackCommand(project, new SequencerTrack(), 0);
        missing.Execute();
        missing.Undo();
        Assert.Equal(t, project.Tracks);

        // トラックが無いプロジェクトでも作れる
        _ = new MoveTrackCommand(new SequencerProject(), t[0], 3);
        Assert.Throws<ArgumentNullException>(() => new MoveTrackCommand(null!, t[0], 0));
        Assert.Throws<ArgumentNullException>(() => new MoveTrackCommand(project, null!, 0));
    }

    // ───── SequencerViewModel の設定 ─────

    [Fact]
    public void 画面の設定_重ねる範囲とラックの表示と高さを設定に保存する()
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        Assert.Equal(GhostTrackMode.ExceptDrums, vm.GhostTrackMode);
        Assert.Same(GhostTracks.Choices, vm.GhostTrackChoices);
        vm.GhostTrackMode = GhostTrackMode.ExceptDrums; // 同じなら通知しない
        Assert.DoesNotContain(nameof(vm.GhostTrackMode), names);
        vm.GhostTrackMode = GhostTrackMode.All;
        Assert.Equal(GhostTrackMode.All, vm.GhostTrackMode);
        Assert.Contains(nameof(vm.GhostTrackMode), names);

        Assert.True(vm.ShowRackBelowRoll);
        vm.ShowRackBelowRoll = true;
        Assert.DoesNotContain(nameof(vm.ShowRackBelowRoll), names);
        vm.ShowRackBelowRoll = false;
        Assert.False(vm.ShowRackBelowRoll);
        Assert.Contains(nameof(vm.ShowRackBelowRoll), names);

        Assert.Equal(180, vm.RackHeight);
        vm.RackHeight = 180.2; // 丸めると同じ
        Assert.DoesNotContain(nameof(vm.RackHeight), names);
        vm.RackHeight = 10;
        Assert.Equal(SequencerViewModel.MinRackHeight, vm.RackHeight);
        vm.RackHeight = 99999;
        Assert.Equal(SequencerViewModel.MaxRackHeight, vm.RackHeight);
        vm.RackHeight = double.NaN; // 数でなければ変えない
        Assert.Equal(SequencerViewModel.MaxRackHeight, vm.RackHeight);
        vm.RackHeight = 250.4;
        Assert.Equal(250, vm.RackHeight);

        vm.SaveSettings();
        var saved = (SequencerSettings)env.Settings.Values[ModeIds.Sequencer];
        Assert.Equal("All", saved.GhostTracks);
        Assert.False(saved.ShowRackBelowRoll);
        Assert.Equal(250, saved.RackHeight);
    }

    [Fact]
    public void スイング_画面から変えると丸めて元に戻せる()
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        Assert.Equal(0, vm.Swing);
        vm.Swing = 0; // 変わらない：履歴に積まない
        Assert.False(vm.Document.History.CanUndo);
        Assert.Contains(nameof(vm.Swing), names);

        vm.Swing = 150;
        Assert.Equal(100, vm.Swing);
        Assert.Equal(100, vm.Document.Project.Swing);
        Assert.Equal("スイングの変更", vm.Document.History.UndoName);

        names.Clear();
        vm.Document.History.Undo();
        Assert.Equal(0, vm.Swing);
        Assert.Contains(nameof(vm.Swing), names); // 元に戻したら画面へ知らせる
    }
}
