using MusicSoftware.Audio.Effects;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Tests.Mixing;

/// <summary>MixerViewModel・MixerStripViewModel・InsertSlotViewModel・SendViewModel のテスト。</summary>
public class MixerViewModelTests
{
    private static readonly EffectTypeInfo[] Types = { new("fake", "偽"), new("fake2", "偽2") };
    private readonly FakeEffectFactory _factory = new();
    private readonly SequencerDocument _doc = new();
    private int _changes;

    public MixerViewModelTests()
    {
        _doc.Changed += (_, _) => _changes++;
    }

    private SequencerProject Project => _doc.Project;

    private MixerViewModel Create(int tracks = 1, int buses = 0)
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
        _doc.Changed += (_, _) => vm.Refresh();
        return vm;
    }

    [Fact]
    public void 作成の引数()
    {
        Assert.Throws<ArgumentNullException>(() => new MixerViewModel(null!, _factory.Create, Types));
        Assert.Throws<ArgumentNullException>(() => new MixerViewModel(_doc, null!, Types));
        Assert.Throws<ArgumentNullException>(() => new MixerViewModel(_doc, _factory.Create, null!));
        Assert.Throws<ArgumentNullException>(() => Create().UpdateMeters(null!));
    }

    [Fact]
    public void 帯はトラック_バスの順_マスターは別()
    {
        MixerViewModel vm = Create(2, 1);
        Assert.Equal(new[] { MixerStripKind.Track, MixerStripKind.Track, MixerStripKind.Bus }, vm.Strips.Select(s => s.Kind));
        Assert.Equal(new[] { "1 トラック 1", "2 トラック 2", "バス 1" }, vm.Strips.Select(s => s.Title));
        Assert.Equal("マスター", vm.Master.Title);
        Assert.Equal(9, vm.GroupChoices.Count);
        Assert.Equal("なし", vm.GroupChoices[0].Value);
        Assert.Equal("G8", vm.GroupChoices[8].Value);
        Assert.Same(Types, vm.EffectTypes);
    }

    [Fact]
    public void 帯の種類ごとの表示項目()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel track = vm.Strips[0];
        MixerStripViewModel bus = vm.Strips[1];
        MixerStripViewModel master = vm.Master;
        Assert.Equal((true, false, false, true), (track.IsTrack, track.IsBus, track.IsMaster, track.HasChannelControls));
        Assert.Equal((false, true, false, true), (bus.IsTrack, bus.IsBus, bus.IsMaster, bus.HasChannelControls));
        Assert.Equal((false, false, true, false), (master.IsTrack, master.IsBus, master.IsMaster, master.HasChannelControls));
        Assert.Same(Project.Tracks[0], track.Track);
        Assert.Null(track.Bus);
        Assert.Same(Project.Mixer.Buses[0], bus.Bus);
        Assert.Null(bus.Track);
        Assert.Null(master.Track);
        Assert.Null(master.Bus);
        Assert.Single(track.Sends);
        Assert.Empty(bus.Sends);
        Assert.True(track.CanAddInsert);
        Assert.True(bus.CanAddInsert);
        Assert.False(master.CanAddInsert);
        Assert.True(bus.RemoveBusCommand.CanExecute(null));
        Assert.False(track.RemoveBusCommand.CanExecute(null));
    }

    [Fact]
    public void 音量_フェーダー_表示()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel track = vm.Strips[0];
        track.Volume = 0.5;
        Assert.Equal(0.5f, Project.Tracks[0].Volume);
        Assert.Equal("-6.0 dB", track.VolumeText);
        Assert.Equal(1, _changes);
        track.Volume = 0.5; // 同じ値
        Assert.Equal(1, _changes);
        track.Fader = 1;
        Assert.Equal(1f, Project.Tracks[0].Volume);
        Assert.Equal(1, track.Fader, 5);

        vm.Strips[1].Volume = 2; // 範囲外は 1 に
        Assert.Equal(1f, Project.Mixer.Buses[0].Volume);
        vm.Master.Volume = 0.25;
        Assert.Equal(0.25f, Project.Mixer.MasterVolume);
        Assert.Equal(4, _changes);
    }

    [Fact]
    public void 音量_グループで連動()
    {
        MixerViewModel vm = Create(3);
        Project.Tracks.ForEach(t => t.Volume = 0.5f);
        vm.Strips[0].Group = 1;
        vm.Strips[2].Group = 1;
        vm.Strips[0].Volume = 1;
        Assert.Equal(new[] { 1f, 0.5f, 1f }, Project.Tracks.Select(t => t.Volume));
        Assert.Equal(1, vm.Strips[2].Volume); // 表示も更新
    }

    [Fact]
    public void パン()
    {
        MixerViewModel vm = Create(1, 1);
        vm.Strips[0].Pan = 0;
        Assert.Equal(0f, Project.Tracks[0].Pan);
        Assert.Equal("L100", vm.Strips[0].PanText);
        vm.Strips[0].Pan = 0; // 同じ値
        vm.Strips[1].Pan = 5;
        Assert.Equal(1f, Project.Mixer.Buses[0].Pan);
        vm.Master.Pan = 0; // マスターは変えられない
        Assert.Equal(0.5, vm.Master.Pan);
        Assert.Equal("C", vm.Master.PanText);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void ミュート_ソロ_グループ()
    {
        MixerViewModel vm = Create(2, 1);
        vm.Strips[0].Group = 2;
        vm.Strips[1].Group = 2;
        vm.Strips[0].Mute = true;
        Assert.True(Project.Tracks[1].Mute);
        vm.Strips[0].Mute = true; // 同じ値
        vm.Strips[1].Solo = true;
        Assert.True(Project.Tracks[0].Solo);
        vm.Strips[1].Solo = true; // 同じ値
        vm.Strips[2].Mute = true;
        Assert.True(Project.Mixer.Buses[0].Mute);
        Assert.True(vm.Strips[2].Mute);
        Assert.Equal(5, _changes);

        // マスター・バスに無い項目は変えられない
        vm.Master.Mute = true;
        Assert.False(vm.Master.Mute);
        vm.Strips[2].Solo = true;
        Assert.False(vm.Strips[2].Solo);
        vm.Strips[2].Group = 3;
        Assert.Equal(0, vm.Strips[2].Group);
        vm.Strips[0].Group = 2; // 同じ値
        vm.Strips[0].Group = 100; // 上限に収める
        Assert.Equal(SequencerTrack.MaxGroup, Project.Tracks[0].Group);
        Assert.Equal(6, _changes);
    }

    [Fact]
    public void バスの名前()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel bus = vm.Strips[1];
        bus.BusName = "  リバーブ ";
        Assert.Equal("リバーブ", Project.Mixer.Buses[0].Name);
        Assert.Equal("リバーブ", bus.Title);
        bus.BusName = "リバーブ"; // 同じ
        bus.BusName = " "; // 空にはできない
        bus.BusName = null!;
        Assert.Equal("リバーブ", bus.BusName);
        vm.Strips[0].BusName = "x"; // トラックでは何もしない
        Assert.Equal("", vm.Strips[0].BusName);
        Assert.Equal(1, _changes);
        Assert.Equal("リバーブ", vm.Strips[0].Sends[0].BusName);
    }

    [Fact]
    public void バスの追加と削除()
    {
        MixerViewModel vm = Create(1);
        Assert.Single(vm.Strips);
        vm.AddBusCommand.Execute(null);
        Assert.Equal(2, vm.Strips.Count);
        Assert.Single(vm.Strips[0].Sends);
        for (int i = 1; i < MixerSettings.MaxBuses; i++)
        {
            vm.AddBusCommand.Execute(null);
        }

        Assert.False(vm.AddBusCommand.CanExecute(null));
        int changes = _changes;
        vm.AddBusCommand.Execute(null); // 上限
        Assert.Equal(changes, _changes);

        vm.Strips[0].Sends[3].Level = 0.5;
        vm.Strips[1].RemoveBusCommand.Execute(null);
        Assert.Equal(MixerSettings.MaxBuses - 1, Project.Mixer.Buses.Count);
        Assert.Equal(2, Project.Tracks[0].Sends.Single().Bus);
        Assert.Equal(0.5, vm.Strips[0].Sends[2].Level);
        Assert.True(vm.AddBusCommand.CanExecute(null));

        // 古い帯（もうないバス）で押しても何もしない
        MixerStripViewModel stale = vm.Strips[^1];
        Assert.Equal("バス 4", stale.Title);
        Project.Mixer.Buses.Clear();
        changes = _changes;
        stale.RemoveBusCommand.Execute(null);
        Assert.Equal(changes, _changes);
    }

    [Fact]
    public void 送り()
    {
        MixerViewModel vm = Create(1, 1);
        SendViewModel send = vm.Strips[0].Sends[0];
        Assert.Equal((0, 0.0, false), (send.BusIndex, send.Level, send.PreFader));
        Assert.Equal("-∞ dB", send.LevelText);
        send.Level = 0.5;
        Assert.Equal(0.5f, Project.Tracks[0].Sends[0].Level);
        Assert.Equal("-6.0 dB", send.LevelText);
        send.Level = 0.5; // 同じ値
        send.PreFader = true;
        Assert.True(Project.Tracks[0].Sends[0].PreFader);
        Assert.True(send.PreFader);
        send.PreFader = true; // 同じ値
        Assert.Equal(2, _changes);

        // バスが消えた直後の古い送り（作り直す前）は名前を空にする
        MixerEditing.RemoveBus(Project, 0);
        Assert.Equal("", send.BusName);
    }

    [Fact]
    public void インサート_追加_選択_オンオフ_つまみ()
    {
        MixerViewModel vm = Create(1);
        MixerStripViewModel strip = vm.Strips[0];
        strip.AddInsertCommand.Execute("fake");
        InsertSlotViewModel insert = Assert.Single(strip.Inserts);
        Assert.Same(insert, vm.SelectedInsert); // 追加したものを調整欄に出す
        Assert.True(vm.HasSelectedInsert);
        Assert.Equal("偽", insert.Name);
        Assert.True(insert.IsAvailable);
        Assert.Equal("1 トラック 1 ／ 1. 偽", insert.Header);
        Assert.Equal(0, insert.Position);

        Assert.True(insert.Enabled);
        insert.Enabled = false;
        Assert.False(Project.Tracks[0].Inserts[0].Enabled);
        Assert.False(insert.Enabled);
        insert.Enabled = false; // 同じ値

        InsertParameterViewModel gain = insert.Parameters[0];
        Assert.Equal(("gain", "倍率", 0f, 2f, 1f, "倍"), (gain.Key, gain.Name, gain.Min, gain.Max, gain.Default, gain.Unit));
        Assert.Equal(1, gain.Value);
        Assert.Equal("1 倍", gain.ValueText);
        gain.Value = 5; // 範囲内に収める
        Assert.Equal(2f, Project.Tracks[0].Inserts[0].Parameters["gain"]);
        gain.Value = 2; // 同じ値
        gain.Value = double.NaN; // 初期値
        Assert.Equal(1, gain.Value);
        Assert.Equal("0", insert.Parameters[1].ValueText); // 単位なし
        Assert.Null(gain.Labels);
        Assert.True(gain.AcceptsNumberInput); // 選択肢がないつまみは数値で入力できる（Issue #127）

        // 選択肢のあるつまみ：値は添字に丸め、表示は名前
        InsertParameterViewModel mode = insert.Parameters[2];
        Assert.Equal(new[] { "A", "B", "C" }, mode.Labels);
        Assert.False(mode.AcceptsNumberInput); // 選択肢は名前で表示するので数値入力しない
        Assert.Equal("A", mode.ValueText);
        mode.Value = 1.4;
        Assert.Equal(1, mode.Value);
        Assert.Equal("B", mode.ValueText);
        mode.Value = 1.6;
        Assert.Equal("C", mode.ValueText);
        Assert.Equal(6, _changes); // 追加・オフ・倍率2回・モード2回（同じ値は数えない）

        int changed = 0;
        vm.PropertyChanged += (_, e) => changed += e.PropertyName == nameof(MixerViewModel.SelectedInsert) ? 1 : 0;
        vm.SelectedInsert = insert; // 同じ値は知らせない
        Assert.Equal(0, changed);
        vm.CloseInsertCommand.Execute(null);
        Assert.Null(vm.SelectedInsert);
        Assert.False(vm.HasSelectedInsert);
        insert.SelectCommand.Execute(null);
        Assert.Same(insert, vm.SelectedInsert);
        Assert.Equal(6, _changes); // 選択だけでは保存が必要にならない
    }

    [Fact]
    public void インサート_上限_知らない種類()
    {
        MixerViewModel vm = Create(1);
        MixerStripViewModel strip = vm.Strips[0];
        strip.AddInsertCommand.Execute(null); // 種類なし
        Assert.Empty(strip.Inserts);
        strip.AddInsertCommand.Execute("unknown");
        Assert.False(strip.Inserts[0].IsAvailable);
        Assert.Equal("unknown（使えません）", strip.Inserts[0].Name);
        Assert.Empty(strip.Inserts[0].Parameters);
        for (int i = 2; i < InsertSlot.MaxPerChannel; i++)
        {
            strip.AddInsertCommand.Execute("fake2");
        }

        Assert.Equal("偽2", strip.Inserts[1].Name);
        strip.AddInsertCommand.Execute("fake3"); // 工場は作れるが一覧にない種類は ID で表示
        Assert.Equal("fake3", strip.Inserts[^1].Name);
        Assert.False(strip.CanAddInsert);
        Assert.False(strip.AddInsertCommand.CanExecute("fake"));
        strip.AddInsertCommand.Execute("fake");
        Assert.Equal(InsertSlot.MaxPerChannel, strip.Inserts.Count);

        // マスターには追加できない
        vm.Master.AddInsertCommand.Execute("fake");
        Assert.Empty(vm.Master.Inserts);
    }

    [Fact]
    public void インサート_並べ替えと削除()
    {
        MixerViewModel vm = Create(1, 1);
        MixerStripViewModel bus = vm.Strips[1];
        bus.AddInsertCommand.Execute("fake");
        bus.AddInsertCommand.Execute("fake2");
        InsertSlotViewModel first = bus.Inserts[0];
        InsertSlotViewModel second = bus.Inserts[1];
        Assert.False(first.MoveUpCommand.CanExecute(null));
        Assert.True(first.MoveDownCommand.CanExecute(null));
        Assert.True(second.MoveUpCommand.CanExecute(null));
        Assert.False(second.MoveDownCommand.CanExecute(null));

        second.MoveUpCommand.Execute(null);
        Assert.Equal(new[] { "fake2", "fake" }, Project.Mixer.Buses[0].Inserts.Select(s => s.TypeId));
        Assert.Same(second, bus.Inserts[0]); // 作り直しても同じ設定を指す
        Assert.Equal(1, bus.Inserts[1].Position);
        bus.Inserts[1].MoveDownCommand.Execute(null); // 一番下は動かない
        bus.Inserts[0].MoveDownCommand.Execute(null);
        Assert.Equal(new[] { "fake", "fake2" }, Project.Mixer.Buses[0].Inserts.Select(s => s.TypeId));

        vm.SelectedInsert = bus.Inserts[0];
        InsertSlotViewModel removed = bus.Inserts[0];
        removed.RemoveCommand.Execute(null);
        Assert.Single(bus.Inserts);
        Assert.Null(vm.SelectedInsert); // 消したものは調整欄から外す
        int changes = _changes;
        removed.RemoveCommand.Execute(null); // もう外れている
        Assert.Equal(changes, _changes);
        Assert.Equal(-1, removed.Position);
        Assert.False(removed.MoveDownCommand.CanExecute(null));
        removed.MoveUpCommand.Execute(null);
        Assert.Equal(changes, _changes);
    }

    [Fact]
    public void 選択中のインサートは残っていれば保つ()
    {
        MixerViewModel vm = Create(1);
        vm.Strips[0].AddInsertCommand.Execute("fake");
        InsertSlotViewModel selected = vm.SelectedInsert!;
        vm.Strips[0].Volume = 0.1;
        Assert.Same(selected, vm.SelectedInsert);
    }

    [Fact]
    public void トラックが増えたら帯を作り直す_同じなら作り直さない()
    {
        MixerViewModel vm = Create(1);
        MixerStripViewModel first = vm.Strips[0];
        vm.Refresh();
        Assert.Same(first, vm.Strips[0]);
        Project.Tracks.Add(new SequencerTrack());
        vm.Refresh();
        Assert.Equal(2, vm.Strips.Count);
        Assert.NotSame(first, vm.Strips[0]);

        // トラックの数は同じでも中身が変われば作り直す
        first = vm.Strips[0];
        Project.Tracks[0] = new SequencerTrack();
        vm.Refresh();
        Assert.NotSame(first, vm.Strips[0]);

        // バスが入れ替わった
        Project.Mixer.Buses.Add(new MixerBus());
        vm.Refresh();
        MixerStripViewModel bus = vm.Strips[2];
        Project.Mixer.Buses[0] = new MixerBus();
        vm.Refresh();
        Assert.NotSame(bus, vm.Strips[2]);
    }

    [Fact]
    public void ページの切り替え()
    {
        MixerViewModel vm = Create(5, 2);
        Assert.Equal(8, vm.StripsPerPage);
        Assert.Equal(1, vm.PageCount);
        Assert.False(vm.HasPages);
        Assert.Equal(7, vm.VisibleStrips.Count);
        Assert.False(vm.PreviousPageCommand.CanExecute(null));
        Assert.False(vm.NextPageCommand.CanExecute(null));

        vm.StripsPerPage = 3;
        Assert.Equal(3, vm.PageCount);
        Assert.True(vm.HasPages);
        Assert.Equal("1 / 3", vm.PageText);
        Assert.Equal(new[] { 0, 1, 2 }, vm.VisibleStrips.Select(s => s.Index));
        vm.NextPageCommand.Execute(null);
        vm.NextPageCommand.Execute(null);
        Assert.Equal(2, vm.PageIndex);
        Assert.Equal("3 / 3", vm.PageText);
        Assert.Equal(new[] { MixerStripKind.Bus }, vm.VisibleStrips.Select(s => s.Kind));
        Assert.False(vm.NextPageCommand.CanExecute(null));
        Assert.True(vm.PreviousPageCommand.CanExecute(null));
        vm.PageIndex = 10; // 範囲内に収める
        Assert.Equal(2, vm.PageIndex);
        vm.PreviousPageCommand.Execute(null);
        Assert.Equal(new[] { 3, 4, 0 }, vm.VisibleStrips.Select(s => s.Index));

        // 1ページの数が増えて今のページがなくなったら最後のページへ
        vm.StripsPerPage = 0; // 1 に収める
        Assert.Equal(1, vm.StripsPerPage);
        vm.PageIndex = 6;
        vm.StripsPerPage = 4;
        Assert.Equal(1, vm.PageIndex);
        Assert.Equal(3, vm.VisibleStrips.Count);
        vm.StripsPerPage = 4; // 同じ値
    }

    [Fact]
    public void メーター()
    {
        MixerViewModel vm = Create(2, 1);
        vm.UpdateMeters(new MixerMeters(new[] { 1f, 0f }, new[] { 0.001f }, 1f));
        Assert.Equal(1, vm.Strips[0].Meter);
        Assert.Equal(0, vm.Strips[1].Meter);
        Assert.Equal(0, vm.Strips[2].Meter); // -60dB は下限
        Assert.Equal(1, vm.Master.Meter);

        // 下がるときは少しずつ。数が足りないメーターは 0 扱い
        vm.UpdateMeters(new MixerMeters(Array.Empty<float>(), Array.Empty<float>(), 0f));
        Assert.Equal(0.95, vm.Strips[0].Meter, 5);
        Assert.Equal(0.95, vm.Master.Meter, 5);
    }

    [Theory]
    [InlineData(0.0, 1f, 1.0)]
    [InlineData(1.0, 0f, 0.95)]
    [InlineData(0.02, 0f, 0.0)] // 下げても 0 より下にはしない（ratio 0 が勝つ）
    public void NextMeter(double previous, float peak, double expected) =>
        Assert.Equal(expected, MixerViewModel.NextMeter(previous, peak), 5);
}
