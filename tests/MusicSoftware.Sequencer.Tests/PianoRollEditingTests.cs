using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// ピアノロールの操作の強化（Issue #167）のテスト：複製・右クリックのメニュー・右ボタンの判定・縦の拡大・全体を表示・キー。
/// 既定の表示：1ティック＝0.1px、1段＝12px、いちばん上＝84（ノート60の段は y=288～300）。グリッドは 120。
/// </summary>
public sealed class PianoRollEditingTests : IDisposable
{
    private const double Y60 = 290;

    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose() => _vm?.Dispose();

    private static (PianoRollViewModel Roll, SequencerDocument Doc, SequencerTrack Track) Create(params NoteEvent[] notes)
    {
        var doc = new SequencerDocument();
        doc.Project.Tracks[0].Notes.AddRange(notes);
        return (new PianoRollViewModel(doc), doc, doc.Project.Tracks[0]);
    }

    private static PianoRollViewModel CreateWithoutTrack()
    {
        var doc = new SequencerDocument();
        doc.Load(new SequencerProject(), null);
        return new PianoRollViewModel(doc);
    }

    private static KeyInput Key(string key, bool ctrl = false) => new(key, true, false, ctrl, false, false);

    // ───── 複製（Ctrl+D） ─────

    [Fact]
    public void 複製_トラックがない_選択がないときは何もしない()
    {
        Assert.False(CreateWithoutTrack().Duplicate());
        var (roll, _, track) = Create(new NoteEvent(0, 120, 60, 100));
        Assert.False(roll.Duplicate());
        Assert.Single(track.Notes);
    }

    [Fact]
    public void 複製_選んだ範囲のすぐ後ろへ写して写したものを選ぶ_元に戻せる()
    {
        var a = new NoteEvent(0, 100, 60, 90) { TabString = 2 };
        var b = new NoteEvent(240, 240, 62, 80);
        var (roll, doc, track) = Create(a, b);
        roll.SelectAll();

        Assert.True(roll.Duplicate());

        // 範囲は 0～480（ちょうどグリッドの倍数）なので 480 ずらす
        Assert.Equal(4, track.Notes.Count);
        var copies = track.Notes.Where(n => n.StartTick >= 480).OrderBy(n => n.StartTick).ToList();
        Assert.Equal(new[] { 480L, 720L }, copies.Select(n => n.StartTick));
        Assert.Equal(new[] { 60, 62 }, copies.Select(n => n.Note));
        Assert.Equal(new[] { 90, 80 }, copies.Select(n => n.Velocity));
        Assert.Equal(2, copies[0].TabString);
        Assert.Equal(copies.ToHashSet(), roll.Selection.ToHashSet());

        Assert.True(doc.History.Undo());
        Assert.Equal(2, track.Notes.Count);
    }

    [Fact]
    public void 複製_範囲がグリッドの倍数でなければ切り上げ_グリッド0ならそのまま()
    {
        var (roll, _, track) = Create(new NoteEvent(0, 500, 60, 100));
        roll.SelectAll();
        roll.Duplicate();
        Assert.Equal(600, track.Notes[1].StartTick); // 500 → 600（120 の倍数へ切り上げ）

        var (roll2, _, track2) = Create(new NoteEvent(10, 500, 60, 100));
        roll2.GridTicks = 0;
        roll2.SelectAll();
        roll2.Duplicate();
        Assert.Equal(510, track2.Notes[1].StartTick);
    }

    // ───── 右クリックのメニューの準備 ─────

    [Fact]
    public void メニューの準備_選ばれていない音はその音だけを選ぶ()
    {
        var a = new NoteEvent(480, 480, 60, 100);
        var b = new NoteEvent(0, 120, 64, 100);
        var (roll, _, _) = Create(a, b);
        roll.SelectNote(b, false);
        int invalidated = 0;
        roll.Invalidated += (_, _) => invalidated++;

        long tick = roll.PrepareContextMenu(50, Y60);

        Assert.Equal(500, tick);
        Assert.Equal(new[] { a }, roll.Selection);
        Assert.Equal(1, invalidated);
    }

    [Fact]
    public void メニューの準備_選ばれている音なら選択はそのまま_空いた場所でもそのまま()
    {
        var a = new NoteEvent(480, 480, 60, 100);
        var b = new NoteEvent(0, 120, 64, 100);
        var (roll, _, _) = Create(a, b);
        roll.SelectAll();

        roll.PrepareContextMenu(50, Y60);
        Assert.Equal(2, roll.Selection.Count);

        long tick = roll.PrepareContextMenu(300, Y60); // 空いた場所
        Assert.Equal(3000, tick);
        Assert.Equal(2, roll.Selection.Count);
    }

    [Fact]
    public void メニューの準備_左端より左は0()
    {
        var (roll, _, _) = Create();
        Assert.Equal(0, roll.PrepareContextMenu(-10, Y60));
    }

    // ───── 縦の拡大（Alt＋ホイール） ─────

    [Fact]
    public void 縦の拡大_マウスの下の段が動かない()
    {
        var (roll, _, _) = Create();

        // y=120 は ノート 74 の段の上端。2 倍にしても y=120 は 74 の段のまま
        roll.ZoomNotesAt(2, 120);
        Assert.Equal(24, roll.NoteHeight);
        Assert.Equal(79, roll.TopNote);
        Assert.Equal(74, roll.YToNote(120));
    }

    [Fact]
    public void 縦の拡大_大きさは4から40に丸める()
    {
        var (roll, _, _) = Create();
        roll.ZoomNotesAt(100, 0);
        Assert.Equal(40, roll.NoteHeight);
        roll.ZoomNotesAt(0.01, 0);
        Assert.Equal(4, roll.NoteHeight);
    }

    // ───── 全体を表示 ─────

    [Fact]
    public void 全体を表示_幅か高さが0以下なら何もしない()
    {
        var (roll, _, _) = Create(new NoteEvent(0, 480, 60, 100));
        roll.ShowAll(0, 300);
        roll.ShowAll(300, 0);
        Assert.Equal((0.1, 12.0, 84), (roll.PixelsPerTick, roll.NoteHeight, roll.TopNote));
    }

    [Fact]
    public void 全体を表示_音が全部入るように合わせる()
    {
        var (roll, _, _) = Create(new NoteEvent(2400, 480, 60, 100), new NoteEvent(4000, 240, 72, 100));
        roll.ShowAll(600, 340);

        // 始めは小節（1920）に切り捨て。範囲 1920～4240 の 1.1 倍＝2552 tick、段は 60～72 と上下 2 段ずつで 17 段
        Assert.Equal(1920, roll.ScrollTick);
        Assert.Equal(600.0 / 2552, roll.PixelsPerTick, 6);
        Assert.Equal(20, roll.NoteHeight, 6);
        Assert.Equal(74, roll.TopNote);
        Assert.True(roll.TickToX(4240) <= 600);
        Assert.True(roll.NoteToY(60) + roll.NoteHeight <= 340);
    }

    [Fact]
    public void 全体を表示_音がなければ4小節とC3からC5_短い曲でも1小節以上()
    {
        var (roll, _, _) = Create();
        roll.ShowAll(844.8, 290);
        Assert.Equal(0, roll.ScrollTick);
        Assert.Equal(0.1, roll.PixelsPerTick, 6); // 4 小節 7680 の 1.1 倍＝8448 tick
        Assert.Equal(10, roll.NoteHeight, 6);     // 48～72 と上下 2 段ずつで 29 段
        Assert.Equal(74, roll.TopNote);

        var (shortRoll, _, _) = Create(new NoteEvent(0, 10, 60, 100));
        shortRoll.ShowAll(192, 300);
        Assert.Equal(0.1, shortRoll.PixelsPerTick, 6); // 1 小節（1920 tick）より縮めない
    }

    [Fact]
    public void 全体を表示_トラックがなくても音がないときと同じ()
    {
        PianoRollViewModel roll = CreateWithoutTrack();
        roll.ShowAll(844.8, 290);
        Assert.Equal(74, roll.TopNote);
    }

    // ───── 右ボタンの判定 ─────

    [Fact]
    public void 右ボタン_動かさずに離すとメニュー()
    {
        var g = new RightClickGesture();
        g.Press(10, 20);
        Assert.True(g.IsPressed);
        Assert.Equal((10.0, 20.0), (g.DownX, g.DownY));
        Assert.False(g.Move(14, 24)); // ちょうど 4 ピクセルはドラッグではない
        Assert.Equal(RightClickResult.ShowMenu, g.Release());
        Assert.False(g.IsPressed);
    }

    [Theory]
    [InlineData(15, 20)] // 横だけ 4 より大きい
    [InlineData(10, 15)] // 縦だけ 4 より大きい（上へ）
    [InlineData(5, 25)]  // 両方
    public void 右ボタン_4ピクセルより動くとドラッグ_初めの1回だけ合図(double x, double y)
    {
        var g = new RightClickGesture();
        g.Press(10, 20);
        Assert.True(g.Move(x, y));
        Assert.True(g.IsDragging);
        Assert.False(g.Move(x + 10, y)); // もうドラッグ中
        Assert.Equal(RightClickResult.EndErase, g.Release());
        Assert.False(g.IsDragging);
    }

    [Fact]
    public void 右ボタン_押していなければ何もしない()
    {
        var g = new RightClickGesture();
        Assert.False(g.Move(100, 100));
        Assert.Equal(RightClickResult.None, g.Release());
        Assert.False(g.Cancel());
    }

    [Fact]
    public void 右ボタン_取り消し_ドラッグ中だけtrue()
    {
        var g = new RightClickGesture();
        g.Press(0, 0);
        Assert.False(g.Cancel());
        Assert.False(g.IsPressed);

        g.Press(0, 0);
        g.Move(10, 0);
        Assert.True(g.Cancel());
        Assert.False(g.IsDragging);
        Assert.Equal(RightClickResult.None, g.Release());
    }

    // ───── 右クリックのメニュー ─────

    [Fact]
    public void メニュー_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => PianoRollMenu.Build(null!, 0));
    }

    [Fact]
    public void メニュー_並びとキーの表示()
    {
        IReadOnlyList<PianoRollMenuItem> items = PianoRollMenu.Build(Vm, 0, "⌘");
        Assert.Equal(
            new[] { "切り取り", "コピー", "ここに貼り付け", "複製（すぐ後ろへ）", "削除", string.Empty, "クオンタイズ", "強さ", "長さ", string.Empty, "1オクターブ上げる", "1オクターブ下げる" },
            items.Select(i => i.Header));
        Assert.Equal("⌘+D", items[3].Gesture);
        Assert.Equal("Ctrl+X", PianoRollMenu.Build(Vm, 0)[0].Gesture);
        Assert.True(items[5].IsSeparator);
        Assert.Same(PianoRollMenuItem.Separator, items[9]);
        Assert.Equal(new[] { "127", "100", "80", "64", "40", "20" }, items[7].Children.Select(c => c.Header));
        Assert.Equal(6, items[8].Children.Count);
        Assert.Null(items[7].Click);
    }

    // キーの表示を今の割り当てにする（Issue #182）。判定：表記元が null／割り当て未設定／割り当てあり × キーあり・なし・Ctrl つき
    [Fact]
    public void メニュー_キーの表示は今の割り当てに追従する()
    {
        var bindings = new ShortcutBindings(ShortcutCatalog.Create(new[] { ("sequencer", "シーケンサー") }));
        var hints = new ShortcutHints();

        // 割り当て未設定の表記元は初期値の表示
        Assert.Equal("Ctrl+X", PianoRollMenu.Build(Vm, 0, hints: hints)[0].Gesture);

        hints.Update(bindings);
        bindings.SetKeys("Sequencer.Cut", new[] { new KeyChord("X", Ctrl: true, Shift: true) });
        bindings.SetKeys("Sequencer.Quantize", new[] { new KeyChord("F7") });
        bindings.SetKeys("Sequencer.Delete", Array.Empty<KeyChord>());
        IReadOnlyList<PianoRollMenuItem> items = PianoRollMenu.Build(Vm, 0, "⌘", hints);

        Assert.Equal("⌘+Shift+X", items[0].Gesture);   // Ctrl つきは ctrlLabel に置き換える
        Assert.Equal("⌘+C", items[1].Gesture);          // 変えていないものは初期値
        Assert.Null(items[4].Gesture);                  // キーなし
        Assert.Equal("F7", items[6].Gesture);           // Ctrl なしはそのまま
        Assert.Equal("Shift+↑", items[10].Gesture);
        Assert.Equal("Shift+↓", items[11].Gesture);
        Assert.Equal("Ctrl+V", PianoRollMenu.Build(Vm, 0, hints: hints)[2].Gesture);
        Assert.Equal("Ctrl+D", PianoRollMenu.Build(Vm, 0, hints: null)[3].Gesture);
    }

    [Fact]
    public void メニュー_音を選んでいないとき_コピーした音もないときは選べない()
    {
        IReadOnlyList<PianoRollMenuItem> items = PianoRollMenu.Build(Vm, 0);
        Assert.All(items.Where(i => !i.IsSeparator), i => Assert.False(i.IsEnabled));
        Assert.All(items[7].Children.Concat(items[8].Children), i => Assert.False(i.IsEnabled));
    }

    [Fact]
    public void メニュー_選んだ音への操作がすべて効く()
    {
        SequencerTrack track = Vm.Document.SelectedNoteTrack!;
        var n = new NoteEvent(0, 480, 60, 100);
        track.Notes.Add(n);
        Vm.PianoRoll.SelectAll();
        PianoRollMenuItem Find(string header) => PianoRollMenu.Build(Vm, 960).Single(i => i.Header == header);

        Assert.All(PianoRollMenu.Build(Vm, 0).Where(i => !i.IsSeparator && i.Header != "ここに貼り付け"), i => Assert.True(i.IsEnabled));
        Assert.False(Find("ここに貼り付け").IsEnabled);

        Find("強さ").Children[3].Click!();
        Assert.Equal(64, track.Notes.Single().Velocity);
        Find("長さ").Children[2].Click!();
        Assert.Equal(240, track.Notes.Single().LengthTicks);
        Find("1オクターブ上げる").Click!();
        Assert.Equal(72, track.Notes.Single().Note);
        Find("1オクターブ下げる").Click!();
        Assert.Equal(60, track.Notes.Single().Note);
        track.Notes.Single().StartTick = 7; // ずらしてからクオンタイズ
        Find("クオンタイズ").Click!();
        Assert.Equal(0, track.Notes.Single().StartTick);

        Find("コピー").Click!();
        Assert.True(Find("ここに貼り付け").IsEnabled);
        Find("ここに貼り付け").Click!();
        Assert.Contains(track.Notes, x => x.StartTick == 960);
        Find("複製（すぐ後ろへ）").Click!();
        Assert.Contains(track.Notes, x => x.StartTick == 1200); // 960 の 240 の音を 240 後ろへ
        Find("削除").Click!();
        Assert.Equal(2, track.Notes.Count);
        Vm.PianoRoll.SelectAll();
        Find("切り取り").Click!();
        Assert.Empty(track.Notes);
    }

    // ───── キー ─────

    [Fact]
    public void キー_Ctrl_Dで複製_複製のコマンドも同じ()
    {
        SequencerTrack track = Vm.Document.SelectedNoteTrack!;
        track.Notes.Add(new NoteEvent(0, 480, 60, 100));
        Vm.PianoRoll.SelectAll();

        Assert.True(Vm.HandleKey(Key("D", ctrl: true)));
        Assert.Equal(2, track.Notes.Count);
        Vm.DuplicateCommand.Execute(null);
        Assert.Equal(3, track.Notes.Count);
        Assert.Equal(960, track.Notes[2].StartTick);
    }

    [Theory]
    [InlineData("D1", EditTool.Select)]
    [InlineData("D2", EditTool.Pencil)]
    [InlineData("D3", EditTool.Eraser)]
    [InlineData("D4", EditTool.Chord)]
    public void キー_数字の1から4でツールを切り替える(string key, EditTool tool)
    {
        Vm.Tool = tool == EditTool.Select ? EditTool.Chord : EditTool.Select;
        var changed = new List<string?>();
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.True(Vm.HandleKey(Key(key)));

        Assert.Equal(tool, Vm.Tool);
        Assert.Equal(tool, Vm.PianoRoll.Tool);
        Assert.Contains(nameof(SequencerViewModel.IsSelectTool), changed);
    }

    [Fact]
    public void キー_数字の5は使わない()
    {
        Assert.False(Vm.HandleKey(Key("D5")));
    }
}
