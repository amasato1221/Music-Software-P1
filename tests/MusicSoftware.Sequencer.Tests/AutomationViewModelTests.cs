using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>AutomationViewModel（レーンの管理・マウスでの描画・記録）のテスト。複合条件は A-MCC-4～6。</summary>
public class AutomationViewModelTests
{
    // MIDI のトラックで最後に並ぶ、ペダル・ピッチベンド・モジュレーションのレーン（Issue #165）
    private static readonly string[] MidiLanes = { MidiControllerLanes.Sustain, MidiControllerLanes.PitchBend, MidiControllerLanes.Modulation };

    private readonly SequencerDocument _doc = new();
    private int _grid = 120;
    private bool _playing;
    private long _position;

    private AutomationViewModel? _vm;

    private AutomationViewModel Vm => _vm ??= new AutomationViewModel(_doc, () => _grid, () => _playing, () => _position);

    private SequencerTrack Track => _doc.SelectedTrack!;

    private static AutomationPoint P(long tick, double value) => new(tick, value);

    private AutomationLaneItem AddLane(string id = AutomationParameters.Volume)
    {
        Vm.SelectedAddParameter = Vm.AddableParameters.First(p => p.Id == id);
        Assert.True(Vm.AddLane());
        return Vm.Lanes.Single(l => l.Lane.ParameterId == id);
    }

    [Fact]
    public void 作成_引数の確認_初期状態()
    {
        Assert.Throws<ArgumentNullException>(() => new AutomationViewModel(null!, () => 0, () => false, () => 0));
        Assert.Throws<ArgumentNullException>(() => new AutomationViewModel(_doc, null!, () => false, () => 0));
        Assert.Throws<ArgumentNullException>(() => new AutomationViewModel(_doc, () => 0, null!, () => 0));
        Assert.Throws<ArgumentNullException>(() => new AutomationViewModel(_doc, () => 0, () => false, null!));
        Assert.Empty(Vm.Lanes);
        Assert.Empty(Vm.VisibleLanes);
        Assert.Equal(new[] { "track.volume", "track.pan" }.Concat(MidiLanes), Vm.AddableParameters.Select(p => p.Id));
        Assert.Equal("track.volume", Vm.SelectedAddParameter!.Id);
        Assert.True(Vm.IsPanelVisible);
        Assert.False(Vm.IsWriteEnabled);
        Assert.False(Vm.IsEditing);
        Assert.True(Vm.AddLaneCommand.CanExecute(null));
        Assert.False(Vm.RemoveLaneCommand.CanExecute(null));
    }

    [Fact]
    public void パラメーター_ミキサーのものを加える_重複とnullは除く()
    {
        Assert.Throws<ArgumentNullException>(() => Vm.ParametersFor(null!));
        var mix = new AutomationParameterInfo("insert.0.mix", "1: ミックス", 0.5, AutomationParameters.FormatPercent);
        Vm.ExtraParameters = _ => new[] { mix, AutomationParameters.VolumeInfo, null! };
        Assert.Equal(new[] { "track.volume", "track.pan", "insert.0.mix" }.Concat(MidiLanes), Vm.ParametersFor(Track).Select(p => p.Id));
        Assert.Same(mix, Vm.InfoFor(Track, "insert.0.mix"));

        // 見つからない ID はそのまま名前にする
        AutomationParameterInfo unknown = Vm.InfoFor(Track, "send.3.level");
        Assert.Equal("send.3.level", unknown.DisplayName);
        Assert.Equal("50%", unknown.Format(0.5));
    }

    [Fact]
    public void レーンの追加と削除_元に戻せる()
    {
        AutomationLaneItem vol = AddLane();
        Assert.Equal("音量", vol.Name);
        Assert.Equal(0, vol.PointCount);
        Assert.Equal(new[] { "track.pan" }.Concat(MidiLanes), Vm.AddableParameters.Select(p => p.Id));
        Assert.Equal("track.pan", Vm.SelectedAddParameter!.Id);
        AddLane(AutomationParameters.Pan);
        Assert.Equal(MidiLanes, Vm.AddableParameters.Select(p => p.Id));

        // MIDI のトラックはペダル・ピッチベンド・モジュレーションも加えられる（Issue #165）
        foreach (string id in MidiLanes)
        {
            AddLane(id);
        }

        Assert.Empty(Vm.AddableParameters);
        Assert.Null(Vm.SelectedAddParameter);
        Assert.False(Vm.AddLaneCommand.CanExecute(null));
        Assert.Equal(5, Vm.VisibleLanes.Count);

        Assert.True(Vm.RemoveLaneCommand.CanExecute(vol));
        Vm.RemoveLaneCommand.Execute(vol);
        Assert.Equal(4, Vm.Lanes.Count);
        _doc.History.Undo();
        Assert.Equal(new[] { "track.volume", "track.pan" }.Concat(MidiLanes), Vm.Lanes.Select(l => l.Lane.ParameterId));
    }

    // MCC：選択中のトラックがある && 追加するパラメーターがある && まだレーンがない（A-MCC-4）
    [Fact]
    public void レーンの追加_できない場合()
    {
        // パラメーターなし
        Vm.SelectedAddParameter = null;
        Assert.False(Vm.AddLane());

        // すでにレーンがある
        Vm.SelectedAddParameter = AutomationParameters.VolumeInfo;
        Assert.True(Vm.AddLane());
        Vm.SelectedAddParameter = AutomationParameters.VolumeInfo;
        Assert.False(Vm.AddLane());

        // トラックなし
        _doc.Project.Tracks.Clear();
        _doc.SelectedTrackIndex = 0;
        Assert.Null(_doc.SelectedTrack);
        Assert.False(Vm.AddLane());
        Assert.Empty(Vm.AddableParameters);
    }

    [Fact]
    public void レーンの削除_できない場合()
    {
        AutomationLaneItem item = AddLane();
        Assert.False(Vm.RemoveLane(null));

        // 別のトラックのレーン
        var other = new AutomationLaneItem(Vm, new AutomationLane("track.pan"), AutomationParameters.PanInfo);
        Assert.False(Vm.RemoveLane(other));

        // トラックなし
        _doc.Project.Tracks.Clear();
        _doc.SelectedTrackIndex = 0;
        Assert.False(Vm.RemoveLane(item));
        Assert.Throws<ArgumentNullException>(() => new AutomationLaneItem(null!, item.Lane, item.Info));
        Assert.Throws<ArgumentNullException>(() => new AutomationLaneItem(Vm, null!, item.Info));
        Assert.Throws<ArgumentNullException>(() => new AutomationLaneItem(Vm, item.Lane, null!));
    }

    [Fact]
    public void 表示の切り替え_保存が必要になる_同じ値なら何もしない()
    {
        AutomationLaneItem item = AddLane();
        _doc.MarkSaved("a.msproj");
        item.IsVisible = true;
        Assert.False(_doc.IsDirty);
        item.IsVisible = false;
        Assert.True(_doc.IsDirty);
        Assert.False(item.Lane.IsVisible);
        Assert.Empty(Vm.VisibleLanes);
        Assert.Equal("-6.0 dB", item.Format(0.5));

        int count = 0;
        Vm.Invalidated += (_, _) => count++;
        Vm.IsPanelVisible = false;
        Vm.IsPanelVisible = false;
        Assert.Equal(1, count);
    }

    [Fact]
    public void トラックを切り替えるとレーンも切り替わる()
    {
        AddLane();
        _doc.History.Execute(new AddTrackCommand(_doc.Project, new SequencerTrack { Name = "2" }, 1));
        _doc.SelectedTrackIndex = 1;
        Assert.Empty(Vm.Lanes);
        _doc.SelectedTrackIndex = 0;
        Assert.Single(Vm.Lanes);
    }

    // ───── マウス ─────

    [Fact]
    public void クリックで点を置く_グリッドに合わせる()
    {
        AutomationLaneItem item = AddLane();
        Assert.Throws<ArgumentNullException>(() => Vm.MouseDown(null!, 0, 0, 1, 1));
        Assert.True(Vm.MouseDown(item, 130, 0.7, 10, 0.1));
        Assert.True(Vm.IsEditing);
        Assert.True(Vm.MouseUp());
        Assert.False(Vm.IsEditing);
        Assert.Equal(new[] { P(120, 0.7) }, item.Lane.Points);
        Assert.Equal("オートメーションの点の追加", _doc.History.UndoName);
        _doc.History.Undo();
        Assert.Empty(item.Lane.Points);
    }

    [Fact]
    public void グリッドなしならそのままの位置()
    {
        _grid = 0;
        AutomationLaneItem item = AddLane();
        Vm.MouseDown(item, 130.4, 0.7, 10, 0.1);
        Vm.MouseUp();
        Assert.Equal(new[] { P(130, 0.7) }, item.Lane.Points);
    }

    [Fact]
    public void 点をドラッグで動かす()
    {
        AutomationLaneItem item = AddLane();
        item.Lane.Points = new List<AutomationPoint> { P(0, 0.2), P(480, 0.5), P(960, 0.8) };
        Vm.MouseDown(item, 482, 0.52, 10, 0.05);
        Vm.MouseMove(700, 0.9);
        Assert.Equal(P(720, 0.9), item.Lane.Points[1]);
        Vm.MouseMove(5000, 0.1); // 次の点を越えない
        Assert.Equal(P(960, 0.1), item.Lane.Points[1]);
        Assert.True(Vm.MouseUp());
        Assert.Equal("オートメーションの点の移動", _doc.History.UndoName);
        _doc.History.Undo();
        Assert.Equal(P(480, 0.5), item.Lane.Points[1]);
    }

    [Fact]
    public void 動かさずに離すと変更なし_履歴に残さない()
    {
        AutomationLaneItem item = AddLane();
        item.Lane.Points = new List<AutomationPoint> { P(480, 0.5) };
        Vm.MouseDown(item, 480, 0.5, 10, 0.05);
        Assert.False(Vm.MouseUp());
        Assert.Equal("オートメーションの追加", _doc.History.UndoName);

        // 同じ値の点を置いても変わらない
        Vm.MouseDown(item, 485, 0.5, 1, 0.01);
        Assert.False(Vm.MouseUp());
    }

    [Fact]
    public void ドラッグで線を描く_範囲の点を置き換えて間引く()
    {
        AutomationLaneItem item = AddLane();
        item.Lane.Points = new List<AutomationPoint> { P(0, 0.1), P(300, 0.9), P(2000, 0.3) };
        Vm.MouseDown(item, 240, 0.0, 1, 0.01);
        for (int t = 250; t <= 1000; t += 50)
        {
            Vm.MouseMove(t, (t - 240) / 760.0);
        }

        Vm.MouseMove(-20, 0.0); // 左へはみ出しても位置は0から
        Assert.True(Vm.MouseUp());
        Assert.Equal("オートメーションの線の描画", _doc.History.UndoName);

        // 0～1000 の点は描いた線に置き換わり、直線上の点は間引かれる
        Assert.Equal(P(0, 0.0), item.Lane.Points[0]);
        Assert.DoesNotContain(P(300, 0.9), item.Lane.Points);
        Assert.Equal(P(2000, 0.3), item.Lane.Points[^1]);
        Assert.True(item.Lane.Points.Count <= 5);
        _doc.History.Undo();
        Assert.Equal(new[] { P(0, 0.1), P(300, 0.9), P(2000, 0.3) }, item.Lane.Points);
    }

    // MCC：編集中のレーンがある && 変更前の点がある（両方が同時に決まるため、実際は 編集中／編集中でない の2通り）（A-MCC-5）
    [Fact]
    public void 編集中でなければ動かす_離す_取りやめは何もしない()
    {
        AutomationLaneItem item = AddLane();
        Vm.MouseMove(100, 0.5);
        Assert.False(Vm.MouseUp());
        Vm.CancelEdit();
        Assert.Empty(item.Lane.Points);
    }

    [Fact]
    public void 取りやめると元に戻る()
    {
        AutomationLaneItem item = AddLane();
        Vm.MouseDown(item, 100, 0.5, 1, 0.01);
        Vm.MouseMove(400, 0.9);
        Assert.NotEmpty(item.Lane.Points);
        Vm.CancelEdit();
        Assert.Empty(item.Lane.Points);
        Assert.False(Vm.IsEditing);
    }

    [Fact]
    public void 編集中にレーンが消えたら編集をやめる()
    {
        AutomationLaneItem item = AddLane();
        Vm.MouseDown(item, 100, 0.5, 1, 0.01);
        _doc.History.Execute(new RemoveAutomationLaneCommand(Track, item.Lane));
        Assert.False(Vm.IsEditing);
        Assert.False(Vm.MouseUp());
    }

    // MCC：編集中のレーンがある && (トラックがない || レーンがトラックにない) → 編集をやめる（A-MCC-5）
    [Fact]
    public void 編集中にほかの変更があっても編集を続ける_トラックがなくなったらやめる()
    {
        AutomationLaneItem item = AddLane();
        Vm.MouseDown(item, 100, 0.5, 1, 0.01);
        _doc.MarkSettingsChanged(); // 編集中のレーンはトラックにある
        Assert.True(Vm.IsEditing);

        _doc.Project.Tracks.Clear();
        _doc.SelectedTrackIndex = 0; // トラックがない
        Assert.False(Vm.IsEditing);
        Assert.Empty(Vm.Lanes);
    }

    [Fact]
    public void 右クリックで点を消す()
    {
        AutomationLaneItem item = AddLane();
        item.Lane.Points = new List<AutomationPoint> { P(0, 0.2), P(480, 0.5) };
        Assert.Throws<ArgumentNullException>(() => Vm.RemovePointAt(null!, 0, 0, 1, 1));
        Assert.False(Vm.RemovePointAt(item, 240, 0.5, 10, 0.05));
        Assert.True(Vm.RemovePointAt(item, 478, 0.49, 10, 0.05));
        Assert.Equal(new[] { P(0, 0.2) }, item.Lane.Points);
        Assert.Equal("オートメーションの点の削除", _doc.History.UndoName);
    }

    // ───── 記録 ─────

    // MCC：!記録ON || !再生中 → 記録しない（A-MCC-6）
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void つまみの記録_記録ONかつ再生中だけ(bool write, bool playing, bool expected)
    {
        Vm.IsWriteEnabled = write;
        _playing = playing;
        _position = 480;
        Assert.Equal(expected, Vm.OnKnobChanged(Track, AutomationParameters.Volume, 0.3));
        Assert.Equal(expected, Vm.IsTouched(Track, AutomationParameters.Volume));
        Assert.Throws<ArgumentNullException>(() => Vm.OnKnobChanged(null!, AutomationParameters.Volume, 0));
    }

    [Fact]
    public void 記録を止めるとレーンを作って書き込む_1回で元に戻せる()
    {
        Vm.IsWriteEnabled = true;
        _playing = true;
        _position = 480;
        Vm.OnKnobChanged(Track, AutomationParameters.Volume, 0.3);
        _position = 960;
        Vm.OnKnobChanged(Track, AutomationParameters.Volume, 0.6);
        Assert.Equal(1, Vm.FinishRecording(1440));
        AutomationLane lane = Track.FindLane(AutomationParameters.Volume)!;
        Assert.Equal(new[] { P(480, 0.3), P(960, 0.6), P(1440, 0.6) }, lane.Points);
        Assert.Single(Vm.Lanes);
        Assert.Equal("オートメーションの記録", _doc.History.UndoName);
        _doc.History.Undo();
        Assert.Empty(Track.Automation);
    }

    [Fact]
    public void 記録_既存のレーンは範囲だけ置き換える_ループの2回分も反映()
    {
        AutomationLaneItem item = AddLane();
        item.Lane.Points = new List<AutomationPoint> { P(0, 0.1), P(3000, 0.1) };
        Vm.IsWriteEnabled = true;
        _playing = true;
        _position = 1000;
        Vm.OnKnobChanged(Track, AutomationParameters.Volume, 0.5);
        _position = 500; // ループで戻った
        Vm.OnKnobChanged(Track, AutomationParameters.Volume, 0.7);
        Assert.Equal(1, Vm.FinishRecording(800));
        Assert.Equal(new[] { P(0, 0.1), P(500, 0.7), P(800, 0.7), P(1000, 0.5), P(3000, 0.1) }, item.Lane.Points);
    }

    [Fact]
    public void 記録_何もなければ何もしない_消えたトラックは捨てる()
    {
        Assert.Equal(0, Vm.FinishRecording(100));
        Vm.IsWriteEnabled = true;
        _playing = true;
        var gone = new SequencerTrack();
        Vm.OnKnobChanged(gone, AutomationParameters.Pan, 0.2);
        Assert.Equal(0, Vm.FinishRecording(100));
        Assert.Empty(gone.Automation);
        Assert.False(_doc.History.CanUndo);
    }

    [Fact]
    public void 読み込みで記録と編集を捨てる()
    {
        AutomationLaneItem item = AddLane();
        Vm.IsWriteEnabled = true;
        _playing = true;
        Vm.OnKnobChanged(Track, AutomationParameters.Volume, 0.2);
        Vm.MouseDown(item, 0, 0.5, 1, 0.01);
        _doc.Load(SequencerProject.CreateDefault(), null);
        Assert.False(Vm.Recorder.IsRecording);
        Assert.False(Vm.IsEditing);
        Assert.Empty(Vm.Lanes);
    }
}
