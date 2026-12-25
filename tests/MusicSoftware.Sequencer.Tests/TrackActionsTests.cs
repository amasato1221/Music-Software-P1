using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>トラックの色（モデル・保存・色の番号）のテスト（Issue #168）。</summary>
public class TrackColorModelTests
{
    /// <summary>色の番号：位置が範囲内 × 色を選んだか の組み合わせ（範囲外は位置のまま）。</summary>
    [Theory]
    [InlineData(0, 5)]   // 範囲内・色あり → その色
    [InlineData(1, 1)]   // 範囲内・色なし → 位置の色
    [InlineData(-1, -1)] // 負の位置 → そのまま
    [InlineData(2, 2)]   // 数以上の位置 → そのまま
    public void U_Q_TR_01_色の番号は選んだ色_なければ位置(int index, int expected)
    {
        var project = new SequencerProject();
        project.Tracks.Add(new SequencerTrack { Color = 5 });
        project.Tracks.Add(new SequencerTrack());
        Assert.Equal(expected, project.ColorIndexOf(index));
    }

    /// <summary>読み込み：範囲外の色は「自動」に直し、範囲内はそのまま残す。</summary>
    [Theory]
    [InlineData(null, null)]
    [InlineData(-1, null)]
    [InlineData(0, 0)]
    [InlineData(11, 11)]
    [InlineData(12, null)]
    public void U_Q_TR_02_読み込みで範囲外の色を直す(int? color, int? expected)
    {
        var project = SequencerProject.CreateDefault();
        project.Tracks[0].Color = color;
        SequencerProject loaded = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(project));
        Assert.Equal(expected, loaded.Tracks[0].Color);
        Assert.Equal(SequencerProject.VersionWithoutTimeChanges, loaded.Version); // テンポ・拍子の変化点がない曲は版2（Issue #164）
    }

    [Fact]
    public void U_Q_TR_03_旧ファイルは色なし()
    {
        const string json = "{\"version\":2,\"ticksPerQuarter\":480,\"tracks\":[{\"name\":\"A\"}]}";
        Assert.Null(ProjectSerializer.Deserialize(json).Tracks[0].Color);
    }

    [Fact]
    public void U_Q_TR_04_トラックを丸ごと写す_元と中身を共有しない()
    {
        Assert.Throws<ArgumentNullException>(() => ProjectSerializer.CloneTrack(null!));
        var track = new SequencerTrack { Name = "ピアノ", Color = 3, Volume = 0.3f, InstrumentPreset = "ピアノ" };
        track.Notes.Add(new NoteEvent(0, 480, 60, 100));
        track.Inserts.Add(new InsertSlot { TypeId = "eq" });
        SequencerTrack copy = ProjectSerializer.CloneTrack(track);
        Assert.NotSame(track, copy);
        Assert.Equal("ピアノ", copy.Name);
        Assert.Equal(3, copy.Color);
        Assert.Equal(0.3f, copy.Volume);
        Assert.Equal("ピアノ", copy.InstrumentPreset);
        Assert.Single(copy.Notes);
        Assert.NotSame(track.Notes[0], copy.Notes[0]);
        Assert.Equal("eq", Assert.Single(copy.Inserts).TypeId);
        Assert.NotEqual(track.Inserts[0].Id, copy.Inserts[0].Id);     // インサートの ID は新しくする
        copy.Notes.Clear();
        Assert.Single(track.Notes);
    }

    [Fact]
    public void U_Q_TR_05_アレンジの行は色の番号を持つ()
    {
        var project = new SequencerProject();
        project.Tracks.Add(new SequencerTrack { Color = 7 });
        project.Tracks.Add(new SequencerTrack());
        IReadOnlyList<ArrangeRow> rows = ArrangeRows.Build(project);
        Assert.Equal(7, rows[0].ColorIndex);
        Assert.Equal(1, rows[1].ColorIndex);
        Assert.Equal(4, new ArrangeRow(4, "x", false, false, false, Array.Empty<ArrangeRegion>()).ColorIndex);
    }

    [Fact]
    public void U_Q_TR_06_色の名前は色の数と同じ()
    {
        Assert.Equal(TrackColors.Count, TrackMenu.ColorNames.Count);
        Assert.All(TrackMenu.ColorNames, n => Assert.False(string.IsNullOrWhiteSpace(n)));
    }
}

/// <summary>トラック一覧の1行の色・その場の名前の変更のテスト（Issue #168）。</summary>
public class TrackViewModelColorTests
{
    [Fact]
    public void U_Q_TR_10_色の番号は選んだ色_なければ番号の色()
    {
        var model = new SequencerTrack();
        var row = new TrackViewModel(model, 3, new Core.Editing.UndoHistory());
        Assert.Equal(2, row.ColorIndex);
        Assert.Equal(3, row.ColorNumber);
        model.Color = 9;
        Assert.Equal(9, row.ColorIndex);
        Assert.Equal(10, row.ColorNumber);
        var names = new List<string?>();
        row.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        row.Number = 3;                                              // 同じ番号：知らせない
        Assert.Empty(names);
    }

    [Fact]
    public void U_Q_TR_11_その場の名前の変更を始めてやめる()
    {
        var row = new TrackViewModel(new SequencerTrack { Name = "ベース" }, 1, new Core.Editing.UndoHistory());
        Assert.False(row.IsRenaming);
        Assert.Equal(string.Empty, row.EditName);
        row.BeginRename();
        Assert.True(row.IsRenaming);
        Assert.Equal("ベース", row.EditName);
        row.EditName = null!;
        Assert.Equal(string.Empty, row.EditName);
        row.CancelRename();
        Assert.False(row.IsRenaming);
        Assert.Equal("ベース", row.Name);
    }
}

/// <summary>トラック1つに対する操作（複製・並べ替え・色・名前・削除・設定）のテスト（Issue #168）。</summary>
public sealed class TrackActionsTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    private List<SequencerTrack> Tracks => Vm.Document.Project.Tracks;

    /// <summary>トラックを n 本にする（名前は A, B, C…）。</summary>
    private void MakeTracks(int count)
    {
        while (Tracks.Count < count)
        {
            Vm.AddTrack();
        }

        for (int i = 0; i < count; i++)
        {
            Tracks[i].Name = ((char)('A' + i)).ToString();
        }

        Vm.Document.History.Clear();
        Vm.SelectedTrack = Vm.Tracks[0];
    }

    private string Names() => string.Join(",", Tracks.Select(t => t.Name));

    [Fact]
    public void U_Q_TR_20_複製_すぐ下に入れて選ぶ_中身を写して元に戻せる()
    {
        MakeTracks(2);
        Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        Assert.True(Vm.DuplicateTrack(Vm.Tracks[0]));
        Assert.Equal("A,A のコピー,B", Names());
        Assert.Equal(1, Vm.Document.SelectedTrackIndex);
        Assert.Same(Vm.Tracks[1], Vm.SelectedTrack);
        Assert.Single(Tracks[1].Notes);
        Assert.NotSame(Tracks[0].Notes[0], Tracks[1].Notes[0]);
        Assert.Equal(0, Tracks[1].Color);                         // 色なし → 元の位置の色を引き継ぐ
        Assert.Null(Tracks[0].Color);
        Assert.True(Vm.Undo());
        Assert.Equal("A,B", Names());
        Assert.True(Vm.Redo());
        Assert.Equal("A,A のコピー,B", Names());
    }

    [Fact]
    public void U_Q_TR_21_複製_色を選んだトラックはその色()
    {
        MakeTracks(1);
        Tracks[0].Color = 4;
        Assert.True(Vm.DuplicateTrack(Vm.Tracks[0]));
        Assert.Equal(4, Tracks[1].Color);
    }

    [Fact]
    public void U_Q_TR_22_複製_上限なら知らせて増やさない_一覧にないトラックは何もしない()
    {
        Assert.Throws<ArgumentNullException>(() => Vm.DuplicateTrack(null!));
        var outside = new TrackViewModel(new SequencerTrack(), 1, Vm.Document.History);
        Assert.False(Vm.DuplicateTrack(outside));
        MakeTracks(SequencerProject.MaxTracks);
        Assert.False(Vm.DuplicateTrack(Vm.Tracks[0]));
        Assert.Equal(SequencerProject.MaxTracks, Tracks.Count);
        Assert.Contains($"トラックは {SequencerProject.MaxTracks} 個までです。", _env.Status.Messages);
    }

    /// <summary>上下に動かす：動かす量 × 行き先が範囲内か。</summary>
    [Theory]
    [InlineData(0, 1, true, "B,A,C")]   // 下へ
    [InlineData(1, -1, true, "B,A,C")]  // 上へ
    [InlineData(0, -1, false, "A,B,C")] // 先頭より上
    [InlineData(2, 1, false, "A,B,C")]  // 最後より下
    [InlineData(1, 0, false, "A,B,C")]  // 動かす量 0
    public void U_Q_TR_23_上下に動かす(int index, int offset, bool expected, string names)
    {
        MakeTracks(3);
        Assert.Equal(expected, Vm.CanMoveTrack(Vm.Tracks[index], offset));
        Assert.Equal(expected, Vm.MoveTrack(Vm.Tracks[index], offset));
        Assert.Equal(names, Names());
    }

    [Fact]
    public void U_Q_TR_24_上下に動かす_一覧にないトラックは動かせない()
    {
        MakeTracks(2);
        Assert.Throws<ArgumentNullException>(() => Vm.MoveTrack(null!, 1));
        Assert.Throws<ArgumentNullException>(() => Vm.CanMoveTrack(null!, 1));
        var outside = new TrackViewModel(new SequencerTrack(), 1, Vm.Document.History);
        Assert.False(Vm.CanMoveTrack(outside, 1));
        Assert.False(Vm.MoveTrack(outside, 1));
    }

    /// <summary>位置を指定して動かす（ドラッグ）：行き先 × 今の位置。</summary>
    [Theory]
    [InlineData(0, 2, true, "B,C,A")]
    [InlineData(2, 0, true, "C,A,B")]
    [InlineData(1, 1, false, "A,B,C")]  // 同じ位置
    [InlineData(1, -1, false, "A,B,C")] // 負
    [InlineData(1, 3, false, "A,B,C")]  // 数以上
    public void U_Q_TR_25_位置を指定して動かす(int index, int to, bool expected, string names)
    {
        MakeTracks(3);
        Assert.Equal(expected, Vm.MoveTrackTo(Vm.Tracks[index], to));
        Assert.Equal(names, Names());
    }

    [Fact]
    public void U_Q_TR_26_動かしても選んだトラックは選んだまま_元に戻せる()
    {
        MakeTracks(3);
        Vm.SelectedTrack = Vm.Tracks[1];                             // B を選ぶ
        Assert.True(Vm.MoveTrackTo(Vm.Tracks[0], 2));                // A を最後へ
        Assert.Equal("B,C,A", Names());
        Assert.Equal("B", Vm.SelectedTrack!.Name);
        Assert.Equal(new[] { 1, 2, 3 }, Vm.Tracks.Select(t => t.Number));
        Assert.True(Vm.Undo());
        Assert.Equal("A,B,C", Names());
        Assert.Throws<ArgumentNullException>(() => Vm.MoveTrackTo(null!, 0));
        Assert.False(Vm.MoveTrackTo(new TrackViewModel(new SequencerTrack(), 1, Vm.Document.History), 0));
    }

    /// <summary>色を変える：範囲外・同じ色・変える・自動に戻す。</summary>
    [Theory]
    [InlineData(null, -1, false)]
    [InlineData(null, 12, false)]
    [InlineData(null, null, false)]
    [InlineData(3, 3, false)]
    [InlineData(null, 0, true)]
    [InlineData(null, 11, true)]
    [InlineData(3, null, true)]
    public void U_Q_TR_27_色を変える(int? before, int? color, bool expected)
    {
        MakeTracks(1);
        Tracks[0].Color = before;
        Assert.Equal(expected, Vm.SetTrackColor(Vm.Tracks[0], color));
        Assert.Equal(expected ? color : before, Tracks[0].Color);
    }

    [Fact]
    public void U_Q_TR_28_色の変更は元に戻せて表示も変わる()
    {
        MakeTracks(2);
        Assert.Throws<ArgumentNullException>(() => Vm.SetTrackColor(null!, 1));
        var names = new List<string?>();
        Vm.Tracks[1].PropertyChanged += (_, e) => names.Add(e.PropertyName);
        Assert.True(Vm.SetTrackColor(Vm.Tracks[1], 6));
        Assert.Equal(6, Vm.Tracks[1].ColorIndex);
        Assert.Contains(string.Empty, names);                         // 表示を更新した
        Assert.Equal(6, Vm.Mixer.Strips[1].ColorIndex);
        Assert.Equal("トラックの色の変更", Vm.Document.History.UndoName);
        Assert.True(Vm.Undo());
        Assert.Null(Tracks[1].Color);
        Assert.Equal(1, Vm.Tracks[1].ColorIndex);
        Assert.True(Vm.Redo());
        Assert.Equal(6, Tracks[1].Color);
    }

    /// <summary>名前を変える：null・空白だけ・同じ名前・前後の空白を除く。</summary>
    [Theory]
    [InlineData(null, false, "A")]
    [InlineData("   ", false, "A")]
    [InlineData(" A ", false, "A")]
    [InlineData(" ドラム ", true, "ドラム")]
    public void U_Q_TR_29_名前を変える(string? name, bool expected, string result)
    {
        MakeTracks(1);
        Assert.Equal(expected, Vm.RenameTrack(Vm.Tracks[0], name));
        Assert.Equal(result, Tracks[0].Name);
        Assert.Equal(result, Vm.Tracks[0].Name);
    }

    [Fact]
    public void U_Q_TR_30_名前の変更は元に戻せる()
    {
        MakeTracks(1);
        Assert.Throws<ArgumentNullException>(() => Vm.RenameTrack(null!, "x"));
        Assert.True(Vm.RenameTrack(Vm.Tracks[0], "ベース"));
        Assert.Equal("トラック名の変更", Vm.Document.History.UndoName);
        Assert.True(Vm.Undo());
        Assert.Equal("A", Tracks[0].Name);
        Assert.True(Vm.Redo());
        Assert.Equal("ベース", Tracks[0].Name);
    }

    [Fact]
    public void U_Q_TR_31_その場の名前の変更_始めるとほかはやめて選ぶ_決めると変わる()
    {
        MakeTracks(2);
        Assert.Throws<ArgumentNullException>(() => Vm.BeginRenameTrack(null!));
        Assert.Throws<ArgumentNullException>(() => Vm.CommitRenameTrack(null!));
        Assert.False(Vm.CommitRenameTrack(Vm.Tracks[0]));             // 始めていない
        Vm.BeginRenameTrack(Vm.Tracks[0]);
        Vm.BeginRenameTrack(Vm.Tracks[1]);
        Assert.False(Vm.Tracks[0].IsRenaming);
        Assert.True(Vm.Tracks[1].IsRenaming);
        Assert.Same(Vm.Tracks[1], Vm.SelectedTrack);
        Vm.Tracks[1].EditName = "ギター";
        Assert.True(Vm.CommitRenameTrack(Vm.Tracks[1]));
        Assert.False(Vm.Tracks[1].IsRenaming);
        Assert.Equal("ギター", Tracks[1].Name);
        Vm.BeginRenameTrack(Vm.Tracks[1]);
        Assert.False(Vm.CommitRenameTrack(Vm.Tracks[1]));             // 変えずに決めた
        Assert.False(Vm.Tracks[1].IsRenaming);
    }

    [Fact]
    public void U_Q_TR_32_削除_そのトラックを消す_最後の1つは知らせる_一覧にないものは何もしない()
    {
        MakeTracks(2);
        Assert.Throws<ArgumentNullException>(() => Vm.RemoveTrack(null!));
        Assert.False(Vm.RemoveTrack(new TrackViewModel(new SequencerTrack(), 1, Vm.Document.History)));
        Vm.SelectedTrack = Vm.Tracks[0];
        Assert.True(Vm.RemoveTrack(Vm.Tracks[1]));                    // 選んでいないトラックも消せる
        Assert.Equal("A", Names());
        Assert.False(Vm.RemoveTrack(Vm.Tracks[0]));
        Assert.Contains("最後の1つのトラックは削除できません。", _env.Status.Messages);
        Assert.True(Vm.Undo());
        Assert.Equal("A,B", Names());
    }

    [Fact]
    public void U_Q_TR_33_設定を開くよう頼む_選んでから知らせる()
    {
        MakeTracks(2);
        Assert.Throws<ArgumentNullException>(() => Vm.RequestTrackSettings(null!));
        Vm.RequestTrackSettings(Vm.Tracks[1]);                        // 受け取り手なし：何も起きない
        TrackViewModel? requested = null;
        Vm.TrackSettingsRequested += (_, t) => requested = t;
        Vm.SelectedTrack = Vm.Tracks[0];
        Vm.RequestTrackSettings(Vm.Tracks[1]);
        Assert.Same(Vm.Tracks[1], requested);
        Assert.Same(Vm.Tracks[1], Vm.SelectedTrack);
    }
}

/// <summary>トラックの右クリックメニュー（トラック一覧・チャンネルラック・ミキサー共通）のテスト（Issue #168）。</summary>
public sealed class TrackMenuTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    private static PianoRollMenuItem Find(IReadOnlyList<PianoRollMenuItem> items, string header) => items.Single(i => i.Header == header);

    [Fact]
    public void U_Q_TR_40_並び_ピアノロールで開くはチャンネルラックだけ()
    {
        Assert.Throws<ArgumentNullException>(() => TrackMenu.Build(null!, Vm.Tracks[0]));
        Assert.Throws<ArgumentNullException>(() => TrackMenu.Build(Vm, null!));
        IReadOnlyList<PianoRollMenuItem> list = TrackMenu.Build(Vm, Vm.Tracks[0]);
        Assert.Equal(
            new[] { "名前を変える", "複製", "", "上へ移動", "下へ移動", "色", "", "設定…", "削除" },
            list.Select(i => i.Header));
        Assert.Equal("F2", list[0].Gesture);
        IReadOnlyList<PianoRollMenuItem> rack = TrackMenu.Build(Vm, Vm.Tracks[0], openInPianoRoll: true);
        Assert.Equal("ピアノロールで開く", rack[0].Header);
        Assert.True(rack[1].IsSeparator);
        Assert.Equal(list.Count + 2, rack.Count);
    }

    [Fact]
    public void U_Q_TR_41_トラック1つ_動かせず消せない()
    {
        IReadOnlyList<PianoRollMenuItem> list = TrackMenu.Build(Vm, Vm.Tracks[0]);
        Assert.False(Find(list, "上へ移動").IsEnabled);
        Assert.False(Find(list, "下へ移動").IsEnabled);
        Assert.False(Find(list, "削除").IsEnabled);
        Assert.True(Find(list, "複製").IsEnabled);
        Assert.True(Find(list, "名前を変える").IsEnabled);
        Assert.True(Find(list, "設定…").IsEnabled);
    }

    [Fact]
    public void U_Q_TR_42_上限ならば複製できない()
    {
        while (Vm.Document.Project.Tracks.Count < SequencerProject.MaxTracks)
        {
            Vm.AddTrack();
        }

        IReadOnlyList<PianoRollMenuItem> list = TrackMenu.Build(Vm, Vm.Tracks[^1]);
        Assert.False(Find(list, "複製").IsEnabled);
        Assert.True(Find(list, "上へ移動").IsEnabled);
        Assert.False(Find(list, "下へ移動").IsEnabled);
        Assert.True(Find(list, "削除").IsEnabled);
    }

    [Fact]
    public void U_Q_TR_43_色_自動と12色_今の色に印()
    {
        PianoRollMenuItem colors = Find(TrackMenu.Build(Vm, Vm.Tracks[0]), "色");
        Assert.Null(colors.Click);
        Assert.Equal(TrackColors.Count + 2, colors.Children.Count);
        Assert.StartsWith("✓", colors.Children[0].Header, StringComparison.Ordinal);
        Assert.EndsWith(TrackMenu.AutoColorName, colors.Children[0].Header, StringComparison.Ordinal);
        Assert.True(colors.Children[1].IsSeparator);
        Assert.DoesNotContain(colors.Children.Skip(2), c => c.Header.StartsWith("✓", StringComparison.Ordinal));

        Vm.Document.Project.Tracks[0].Color = 2;
        colors = Find(TrackMenu.Build(Vm, Vm.Tracks[0]), "色");
        Assert.False(colors.Children[0].Header.StartsWith("✓", StringComparison.Ordinal));
        Assert.Equal("✓ " + TrackMenu.ColorNames[2], colors.Children[4].Header);
    }

    [Fact]
    public void U_Q_TR_44_選ぶと操作する()
    {
        Vm.AddTrack();
        Vm.AddTrack();
        List<SequencerTrack> tracks = Vm.Document.Project.Tracks;
        tracks[0].Name = "A";
        tracks[1].Name = "B";
        tracks[2].Name = "C";
        string Names() => string.Join(",", tracks.Select(t => t.Name));
        void Click(int track, string header, bool rack = false) => TrackMenu.Build(Vm, Vm.Tracks[track], rack).Single(i => i.Header == header).Click!();

        Click(1, "名前を変える");
        Assert.True(Vm.Tracks[1].IsRenaming);
        Vm.Tracks[1].CancelRename();
        Click(1, "下へ移動");
        Assert.Equal("A,C,B", Names());
        Click(2, "上へ移動");
        Assert.Equal("A,B,C", Names());
        Click(0, "複製");
        Assert.Equal("A,A のコピー,B,C", Names());
        Click(1, "削除");
        Assert.Equal("A,B,C", Names());

        Find(TrackMenu.Build(Vm, Vm.Tracks[2]), "色").Children[2 + 5].Click!();
        Assert.Equal(5, tracks[2].Color);
        Find(TrackMenu.Build(Vm, Vm.Tracks[2]), "色").Children[0].Click!();
        Assert.Null(tracks[2].Color);

        TrackViewModel? requested = null;
        Vm.TrackSettingsRequested += (_, t) => requested = t;
        Click(2, "設定…");
        Assert.Same(Vm.Tracks[2], requested);

        Vm.IsStepView = true;
        Click(1, "ピアノロールで開く", rack: true);
        Assert.True(Vm.IsPianoRollView);
        Assert.Same(Vm.Tracks[1], Vm.SelectedTrack);
    }

    [Fact]
    public void U_Q_TR_45_ミキサーの帯_トラックだけメニュー_色の番号()
    {
        Vm.AddTrack();
        MixerEditing.AddBus(Vm.Document.Project);
        Vm.Document.Project.Tracks[1].Color = 8;
        Vm.Mixer.Refresh();
        MixerStripViewModel track0 = Vm.Mixer.Strips[0];
        MixerStripViewModel track1 = Vm.Mixer.Strips[1];
        MixerStripViewModel bus = Vm.Mixer.Strips[2];
        Assert.True(bus.IsBus);
        Assert.Equal(0, track0.ColorIndex);
        Assert.Equal(8, track1.ColorIndex);
        Assert.Equal(0, bus.ColorIndex);
        Assert.Equal("名前を変える", track1.BuildTrackMenu()[0].Header);
        Assert.Empty(bus.BuildTrackMenu());
        Assert.Empty(Vm.Mixer.Master.BuildTrackMenu());

        // 番号が一覧の外（作り直しの途中など）：空
        Assert.Empty(Vm.Mixer.TrackMenuProvider!(-1));
        Assert.Empty(Vm.Mixer.TrackMenuProvider!(5));

        // つながっていないミキサー：空
        Vm.Mixer.TrackMenuProvider = null;
        Assert.Empty(track0.BuildTrackMenu());
    }
}
