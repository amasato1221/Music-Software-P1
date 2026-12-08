using MusicSoftware.Audio.Effects;
using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>ミキサーの操作を元に戻す・やり直す（共通の UndoHistory に積む）テスト。</summary>
public class MixerUndoTests
{
    private static readonly EffectTypeInfo[] Types = { new("fake", "偽"), new("fake2", "偽2") };
    private readonly FakeEffectFactory _factory = new();
    private readonly SequencerDocument _doc = new();

    public MixerUndoTests()
    {
        // ドラッグ中の連続変更がテストの速さに左右されずにまとまるよう、まとめる間隔を長くする
        History.MergeWindow = TimeSpan.FromHours(1);
    }

    private UndoHistory History => _doc.History;

    private SequencerProject Project => _doc.Project;

    /// <summary>
    /// ミキサーを作る。<paramref name="refreshOnChange"/> が true ならシーケンサー画面と同じく Document.Changed で表示を合わせる。
    /// false なら元に戻す・やり直しの合わせ直しが History.Applied だけで行われることを確かめられる。
    /// </summary>
    private MixerViewModel Create(int tracks = 1, int buses = 0, bool refreshOnChange = true)
    {
        for (int i = 1; i < tracks; i++)
        {
            Project.Tracks.Add(new SequencerTrack { Name = $"トラック {i + 1}" });
        }

        for (int b = 0; b < buses; b++)
        {
            MixerEditing.AddBus(Project);
        }

        var vm = new MixerViewModel(_doc, _factory.Create, Types);
        if (refreshOnChange)
        {
            _doc.Changed += (_, _) => vm.Refresh();
        }

        return vm;
    }

    private SequencerTrack Track(int i) => Project.Tracks[i];

    [Fact]
    public void 状態の記録_引数()
    {
        Assert.Throws<ArgumentNullException>(() => TrackSendsState.Capture(null!));
        Assert.Throws<ArgumentNullException>(() => MixerRouting.Capture(null!));
    }

    [Fact]
    public void 送りの状態_覚えて戻す()
    {
        var track = new SequencerTrack();
        track.Sends.Add(new TrackSend { Bus = 1, Level = 0.5f, PreFader = true });
        TrackSendsState state = TrackSendsState.Capture(track);
        Assert.Same(track, state.Track);
        Assert.Equal(new[] { new SendValue(1, 0.5f, true) }, state.Sends);

        track.Sends[0].Level = 0.9f;
        track.Sends.Add(new TrackSend { Bus = 0 });
        state.Restore();
        TrackSend restored = Assert.Single(track.Sends);
        Assert.Equal((1, 0.5f, true), (restored.Bus, restored.Level, restored.PreFader));
    }

    [Fact]
    public void バスと送りの状態_覚えて戻す()
    {
        MixerEditing.AddBus(Project);
        MixerEditing.AddBus(Project);
        MixerBus first = Project.Mixer.Buses[0];
        MixerEditing.SetSendLevel(Track(0), 1, 0.3f);
        MixerRouting routing = MixerRouting.Capture(Project);
        Assert.Equal(Project.Mixer.Buses, routing.Buses);

        MixerEditing.RemoveBus(Project, 0);
        Assert.Equal(0, Track(0).Sends[0].Bus);
        routing.Restore();
        Assert.Equal(2, Project.Mixer.Buses.Count);
        Assert.Same(first, Project.Mixer.Buses[0]);
        Assert.Equal(1, Track(0).Sends[0].Bus);
    }

    [Fact]
    public void トラックの音量_元に戻す_やり直す_ドラッグは1つにまとまる()
    {
        MixerViewModel vm = Create();
        MixerStripViewModel strip = vm.Strips[0];
        float original = Track(0).Volume;
        strip.Volume = 0.5;
        strip.Volume = 0.3;
        Assert.Single(History.UndoNames);
        Assert.Equal("音量の変更", History.UndoName);
        Assert.True(_doc.IsDirty);

        Assert.True(History.Undo());
        Assert.Equal(original, Track(0).Volume);
        Assert.Equal(original, strip.Volume, 5);
        Assert.False(_doc.IsDirty);

        Assert.True(History.Redo());
        Assert.Equal(0.3f, Track(0).Volume);
    }

    [Fact]
    public void トラックの音量_グループで動いたトラックも一緒に戻る()
    {
        MixerViewModel vm = Create(3);
        Track(0).Group = 1;
        Track(1).Group = 1;
        Track(0).Volume = 0.8f;
        Track(1).Volume = 0.4f;
        Track(2).Volume = 0.6f;

        vm.Strips[0].Volume = 0.4;
        Assert.Equal(0.2f, Track(1).Volume, 5);
        History.Undo();
        Assert.Equal(new[] { 0.8f, 0.4f, 0.6f }, Project.Tracks.Select(t => t.Volume));
        History.Redo();
        Assert.Equal(0.4f, Track(0).Volume, 5);
        Assert.Equal(0.2f, Track(1).Volume, 5);
        Assert.Equal(0.6f, Track(2).Volume);
    }

    [Fact]
    public void 別のトラックの音量はまとめない()
    {
        MixerViewModel vm = Create(2);
        vm.Strips[0].Volume = 0.5;
        vm.Strips[1].Volume = 0.5;
        Assert.Equal(2, History.UndoNames.Count);
    }

    [Fact]
    public void バス_マスターの音量_元に戻す()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel bus = vm.Strips[1];
        bus.Volume = 0.2;
        bus.Volume = 0.1;
        vm.Master.Fader = 0;
        Assert.Equal(new[] { "マスター音量の変更", "バスの音量の変更" }, History.UndoNames);

        History.Undo();
        Assert.Equal(1f, Project.Mixer.MasterVolume);
        History.Undo();
        Assert.Equal(0.8f, Project.Mixer.Buses[0].Volume);
        History.Redo();
        History.Redo();
        Assert.Equal(0.1f, Project.Mixer.Buses[0].Volume);
        Assert.Equal(0f, Project.Mixer.MasterVolume);
    }

    [Fact]
    public void 同じ値なら履歴に積まない()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel track = vm.Strips[0];
        MixerStripViewModel bus = vm.Strips[1];
        track.Volume = track.Volume;
        track.Pan = track.Pan;
        track.Mute = false;
        track.Solo = false;
        track.Group = 0;
        bus.BusName = bus.BusName;
        bus.BusName = "  ";
        bus.Solo = true;
        bus.Group = 3;
        vm.Master.Pan = 0;
        vm.Master.Mute = true;
        Assert.False(History.CanUndo);
    }

    [Fact]
    public void パン_元に戻す()
    {
        MixerViewModel vm = Create(1, 1);
        vm.Strips[0].Pan = 0.1;
        vm.Strips[0].Pan = 0;
        vm.Strips[1].Pan = 1;
        Assert.Equal(new[] { "バスのパンの変更", "パンの変更" }, History.UndoNames);
        History.Undo();
        Assert.Equal(0.5f, Project.Mixer.Buses[0].Pan);
        History.Undo();
        Assert.Equal(0.5f, Track(0).Pan);
        History.Redo();
        Assert.Equal(0f, Track(0).Pan);
    }

    [Fact]
    public void トラック一覧とミキサーのパンは同じ操作としてまとまる()
    {
        MixerViewModel vm = Create();
        var row = new TrackViewModel(Track(0), 1, History);
        row.Pan = 0.2;
        vm.Strips[0].Pan = 0.1;
        Assert.Single(History.UndoNames);
        History.Undo();
        Assert.Equal(0.5f, Track(0).Pan);
    }

    [Fact]
    public void ミュート_ソロ_グループで揃えたものも一緒に戻る()
    {
        MixerViewModel vm = Create(2);
        Track(0).Group = 2;
        Track(1).Group = 2;
        MixerStripViewModel strip = vm.Strips[0];

        strip.Mute = true;
        Assert.Equal("ミュートをオン", History.UndoName);
        strip.Solo = true;
        Assert.Equal("ソロをオン", History.UndoName);
        Assert.True(Track(1).Mute && Track(1).Solo);

        History.Undo();
        Assert.False(Track(0).Solo || Track(1).Solo);
        History.Undo();
        Assert.False(Track(0).Mute || Track(1).Mute);
        History.Redo();
        History.Redo();
        Assert.True(Track(0).Mute && Track(1).Mute && Track(0).Solo && Track(1).Solo);

        strip.Mute = false;
        strip.Solo = false;
        Assert.Equal(new[] { "ソロをオフ", "ミュートをオフ" }, History.UndoNames.Take(2));
    }

    [Fact]
    public void バスのミュート_元に戻す()
    {
        MixerViewModel vm = Create(1, 1);
        vm.Strips[1].Mute = true;
        Assert.Equal("ミュートをオン", History.UndoName);
        History.Undo();
        Assert.False(Project.Mixer.Buses[0].Mute);
        History.Redo();
        Assert.True(Project.Mixer.Buses[0].Mute);
        vm.Strips[1].Mute = false;
        Assert.Equal("ミュートをオフ", History.UndoName);
    }

    [Fact]
    public void グループ_バス名_元に戻す()
    {
        MixerViewModel vm = Create(1, 1);
        vm.Strips[0].Group = 3;
        vm.Strips[1].BusName = " 残響 ";
        Assert.Equal(new[] { "バス名の変更", "グループの変更" }, History.UndoNames);
        History.Undo();
        Assert.Equal("バス 1", Project.Mixer.Buses[0].Name);
        Assert.Equal("バス 1", vm.Strips[1].Title);
        History.Undo();
        Assert.Equal(0, Track(0).Group);
        History.Redo();
        History.Redo();
        Assert.Equal(3, Track(0).Group);
        Assert.Equal("残響", Project.Mixer.Buses[0].Name);
    }

    [Fact]
    public void エフェクトの追加_元に戻すと調整欄も閉じる()
    {
        MixerViewModel vm = Create();
        MixerStripViewModel strip = vm.Strips[0];
        strip.AddInsertCommand.Execute("fake");
        Assert.Equal("エフェクトの追加", History.UndoName);
        InsertSlot slot = Track(0).Inserts[0];
        Assert.NotNull(vm.SelectedInsert);

        History.Undo();
        Assert.Empty(Track(0).Inserts);
        Assert.Empty(strip.Inserts);
        Assert.Null(vm.SelectedInsert);

        History.Redo();
        Assert.Same(slot, Assert.Single(Track(0).Inserts));
        Assert.Single(strip.Inserts);
    }

    [Fact]
    public void エフェクトの追加_種類が空なら積まない()
    {
        MixerViewModel vm = Create();
        vm.Strips[0].AddInsertCommand.Execute(null);
        Assert.False(History.CanUndo);
    }

    [Fact]
    public void エフェクトの削除_並べ替え_元に戻す()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel bus = vm.Strips[1];
        bus.AddInsertCommand.Execute("fake");
        bus.AddInsertCommand.Execute("fake2");
        InsertSlot a = Project.Mixer.Buses[0].Inserts[0];
        InsertSlot b = Project.Mixer.Buses[0].Inserts[1];

        bus.Inserts[0].MoveDownCommand.Execute(null);
        Assert.Equal("エフェクトの並べ替え", History.UndoName);
        Assert.Equal(new[] { b, a }, Project.Mixer.Buses[0].Inserts);
        bus.Inserts[1].MoveUpCommand.Execute(null);
        Assert.Equal(new[] { a, b }, Project.Mixer.Buses[0].Inserts);

        bus.Inserts[1].RemoveCommand.Execute(null);
        Assert.Equal("エフェクトの削除", History.UndoName);
        Assert.Equal(new[] { a }, Project.Mixer.Buses[0].Inserts);

        History.Undo();
        Assert.Equal(new[] { a, b }, Project.Mixer.Buses[0].Inserts);
        History.Undo();
        Assert.Equal(new[] { b, a }, Project.Mixer.Buses[0].Inserts);
        History.Undo();
        Assert.Equal(new[] { a, b }, Project.Mixer.Buses[0].Inserts);
        Assert.Equal(new[] { a, b }, bus.Inserts.Select(i => i.Slot));
    }

    [Fact]
    public void 外れたエフェクトをもう一度外しても積まない()
    {
        MixerViewModel vm = Create();
        vm.Strips[0].AddInsertCommand.Execute("fake");
        InsertSlotViewModel insert = vm.Strips[0].Inserts[0];
        Track(0).Inserts.Clear();
        int count = History.UndoNames.Count;
        insert.RemoveCommand.Execute(null);
        Assert.Equal(count, History.UndoNames.Count);
    }

    [Fact]
    public void エフェクトのオンオフ_元に戻す()
    {
        MixerViewModel vm = Create();
        vm.Strips[0].AddInsertCommand.Execute("fake");
        InsertSlotViewModel insert = vm.Strips[0].Inserts[0];
        insert.Enabled = true;
        Assert.Equal("エフェクトの追加", History.UndoName);

        insert.Enabled = false;
        Assert.Equal("エフェクトをオフ", History.UndoName);
        History.Undo();
        Assert.True(Track(0).Inserts[0].Enabled);
        Assert.True(insert.Enabled);
        History.Redo();
        Assert.False(Track(0).Inserts[0].Enabled);
        insert.Enabled = true;
        Assert.Equal("エフェクトをオン", History.UndoName);
    }

    [Fact]
    public void エフェクトのつまみ_ドラッグは1つにまとまり_元の値に戻る()
    {
        var knobs = new List<MixerKnobChangedEventArgs>();
        MixerViewModel vm = Create(1, 1);
        vm.KnobChanged += (_, e) => knobs.Add(e);
        vm.Strips[0].AddInsertCommand.Execute("fake");
        InsertParameterViewModel gain = vm.Strips[0].Inserts[0].Parameters[0];
        InsertParameterViewModel offset = vm.Strips[0].Inserts[0].Parameters[1];

        gain.Value = 1.5;
        gain.Value = 2;
        Assert.Equal("偽：倍率の変更", History.UndoName);
        Assert.Equal(2, History.UndoNames.Count);
        offset.Value = 0.5;
        Assert.Equal(3, History.UndoNames.Count);
        Assert.Equal(3, knobs.Count);

        History.Undo();
        History.Undo();
        Assert.Equal(1f, Track(0).Inserts[0].Parameters["gain"]);
        Assert.Equal(1, gain.Value);
        History.Redo();
        Assert.Equal(2f, Track(0).Inserts[0].Parameters["gain"]);

        // バスのインサートのつまみも元に戻せる（オートメーションには知らせない）
        vm.Strips[1].AddInsertCommand.Execute("fake");
        vm.Strips[1].Inserts[0].Parameters[2].Value = 2;
        Assert.Equal("偽：モードの変更", History.UndoName);
        Assert.Equal(3, knobs.Count);
        History.Undo();
        Assert.Equal(0f, Project.Mixer.Buses[0].Inserts[0].Parameters["mode"]);
    }

    [Fact]
    public void 送り量_新しく作った送りは元に戻すと消える()
    {
        MixerViewModel vm = Create(1, 1);
        SendViewModel send = vm.Strips[0].Sends[0];
        send.Level = 0.4;
        send.Level = 0.6;
        Assert.Single(History.UndoNames);
        Assert.Equal("送り量の変更", History.UndoName);

        History.Undo();
        Assert.Empty(Track(0).Sends);
        Assert.Equal(0, send.Level);
        History.Redo();
        Assert.Equal(0.6f, Assert.Single(Track(0).Sends).Level);

        send.Level = 0.6;
        Assert.Single(History.UndoNames);
    }

    [Fact]
    public void 送りのプリポスト_元に戻す()
    {
        MixerViewModel vm = Create(1, 1);
        SendViewModel send = vm.Strips[0].Sends[0];
        send.PreFader = true;
        Assert.Equal("送りをプリフェーダーに", History.UndoName);
        send.PreFader = true;
        Assert.Single(History.UndoNames);
        send.PreFader = false;
        Assert.Equal("送りをポストフェーダーに", History.UndoName);

        History.Undo();
        Assert.True(send.PreFader);
        History.Undo();
        Assert.Empty(Track(0).Sends);
    }

    [Fact]
    public void バスの追加_元に戻す_やり直す()
    {
        MixerViewModel vm = Create();
        vm.AddBusCommand.Execute(null);
        Assert.Equal("バスの追加", History.UndoName);
        MixerBus bus = Project.Mixer.Buses[0];
        Assert.Equal(2, vm.Strips.Count);

        History.Undo();
        Assert.Empty(Project.Mixer.Buses);
        Assert.Single(vm.Strips);
        Assert.Empty(vm.Strips[0].Sends);
        History.Redo();
        Assert.Same(bus, Assert.Single(Project.Mixer.Buses));
        Assert.Equal(2, vm.Strips.Count);
    }

    [Fact]
    public void バスの削除_元に戻すと送りと番号も戻る()
    {
        MixerViewModel vm = Create(1, 2);
        MixerBus first = Project.Mixer.Buses[0];
        first.Inserts.Add(new InsertSlot { TypeId = "fake" });
        vm.Strips[0].Sends[0].Level = 0.5;
        vm.Strips[0].Sends[1].Level = 0.7;

        vm.Strips[1].RemoveBusCommand.Execute(null);
        Assert.Equal("バスの削除", History.UndoName);
        Assert.Equal(new SendValue(0, 0.7f, false), TrackSendsState.Capture(Track(0)).Sends.Single());

        History.Undo();
        Assert.Same(first, Project.Mixer.Buses[0]);
        Assert.Single(first.Inserts);
        Assert.Equal(new[] { new SendValue(0, 0.5f, false), new SendValue(1, 0.7f, false) }, TrackSendsState.Capture(Track(0)).Sends);
        Assert.Equal(3, vm.Strips.Count);
        Assert.Equal(0.5, vm.Strips[0].Sends[0].Level, 5);

        History.Redo();
        Assert.Single(Project.Mixer.Buses);
    }

    [Fact]
    public void 消えたバスの帯から削除しても積まない()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel bus = vm.Strips[1];
        Project.Mixer.Buses.Clear();
        bus.RemoveBusCommand.Execute(null);
        Assert.False(History.CanUndo);
    }

    [Fact]
    public void 変更すると再生用のデータ変更が知らされる()
    {
        int changes = 0;
        MixerViewModel vm = Create();
        _doc.Changed += (_, _) => changes++;
        vm.Strips[0].Volume = 0.5;
        Assert.Equal(1, changes);
        History.Undo();
        Assert.Equal(2, changes);
    }

    [Fact]
    public void 元に戻すと表示はHistoryAppliedで合わせ直される()
    {
        MixerViewModel vm = Create(1, 0, refreshOnChange: false);
        vm.AddBusCommand.Execute(null);
        Assert.Single(vm.Strips);
        History.Undo();
        Assert.Single(vm.Strips);
        History.Redo();
        Assert.Equal(2, vm.Strips.Count);
        Assert.Single(vm.Strips[0].Sends);
    }
}
