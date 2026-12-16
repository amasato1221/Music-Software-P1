using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>小節の操作・マーカーと画面とのつなぎ（SequencerViewModel）のテスト（Issue #163、U-Q-BR-xx）。</summary>
public sealed class SequencerBarsTests : IDisposable
{
    private const long Bar = 1920;

    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    private SequencerProject Project => Vm.Document.Project;

    private string LastStatus => _env.Status.Messages[^1];

    public void Dispose() => _vm?.Dispose();

    /// <summary>1 小節に 1 つずつノートを置き（音の高さ 60, 61, …）、ループ範囲を決める。</summary>
    private void Setup(int bars, long loopStart, long loopEnd)
    {
        for (int i = 0; i < bars; i++)
        {
            Project.Tracks[0].Notes.Add(new NoteEvent(i * Bar, 480, 60 + i, 100));
        }

        Project.Loop = new LoopRange { StartTick = loopStart, EndTick = loopEnd };
        Vm.Document.History.Clear();
    }

    private IEnumerable<(long Tick, int Note)> Notes => Project.Tracks[0].Notes.OrderBy(n => n.StartTick).ThenBy(n => n.Note).Select(n => (n.StartTick, n.Note));

    [Fact]
    public void U_Q_BR_01_区間がなければ何もせず案内する()
    {
        Setup(2, 0, 0);
        Assert.Null(Vm.BarSection);
        Assert.Equal("対象：ループ範囲がありません", Vm.BarSectionText);
        Func<bool>[] actions = { Vm.InsertBars, Vm.DeleteBars, Vm.RepeatBars, Vm.CopyBars, Vm.CutBars };
        foreach (Func<bool> action in actions)
        {
            Assert.False(action());
            Assert.Contains("ループ範囲がありません", LastStatus);
        }

        Assert.False(Vm.Document.History.CanUndo);
        Assert.False(Vm.HasBarClipboard);
        Assert.False(Vm.PasteBars());
        Assert.Contains("先に「区間をコピー」", LastStatus);
    }

    [Fact]
    public void U_Q_BR_02_空の小節を入れて元に戻す()
    {
        Setup(3, Bar, 2 * Bar);
        Assert.Equal("対象：2 小節目（ループ範囲）", Vm.BarSectionText);
        int changed = 0;
        Vm.MarkersChanged += (_, _) => changed++;

        Assert.True(Vm.InsertBars());

        Assert.Equal(new[] { (0L, 60), (2 * Bar, 61), (3 * Bar, 62) }, Notes);
        Assert.Contains("空の小節を 1 小節入れました", LastStatus);
        Assert.Equal(1, changed);
        Assert.Equal("対象：3 小節目（ループ範囲）", Vm.BarSectionText); // ループ範囲も中身と一緒にずれる

        Vm.Undo();
        Assert.Equal(new[] { (0L, 60), (Bar, 61), (2 * Bar, 62) }, Notes);
        Assert.Equal(2, changed);
        Vm.Redo();
        Assert.Equal(new[] { (0L, 60), (2 * Bar, 61), (3 * Bar, 62) }, Notes);
    }

    [Fact]
    public void U_Q_BR_03_消して詰める_くり返す()
    {
        Setup(3, Bar, 2 * Bar);
        Assert.True(Vm.DeleteBars());
        Assert.Equal(new[] { (0L, 60), (Bar, 62) }, Notes);
        Assert.Contains("2 小節目を消して詰めました", LastStatus);

        Assert.True(Vm.RepeatBars()); // 今の 2 小節目（62）をくり返す
        Assert.Equal(new[] { (0L, 60), (Bar, 62), (2 * Bar, 62) }, Notes);
        Assert.Contains("後ろにくり返しました", LastStatus);

        Vm.Undo();
        Vm.Undo();
        Assert.Equal(new[] { (0L, 60), (Bar, 61), (2 * Bar, 62) }, Notes);
    }

    [Fact]
    public void U_Q_BR_04_コピー_切り取り_貼り付け()
    {
        Setup(3, 0, Bar);
        var raised = new List<string?>();
        Vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Assert.True(Vm.CopyBars());
        Assert.True(Vm.HasBarClipboard);
        Assert.Contains(nameof(Vm.HasBarClipboard), raised);
        Assert.False(Vm.Document.History.CanUndo); // コピーは曲を変えない
        Assert.Contains("1 小節目をコピーしました", LastStatus);

        Vm.Seek(2 * Bar + 100); // 3 小節目の途中 → 3 小節目の頭へ入れる
        Assert.True(Vm.PasteBars());
        Assert.Equal(new[] { (0L, 60), (Bar, 61), (2 * Bar, 60), (3 * Bar, 62) }, Notes);
        Assert.Contains("3 小節目に 1 小節を貼り付けました", LastStatus);

        raised.Clear();
        Assert.True(Vm.CutBars()); // 1 小節目（60）を切り取る
        Assert.Equal(new[] { (0L, 61), (Bar, 60), (2 * Bar, 62) }, Notes);
        Assert.Contains("切り取りました", LastStatus);
        Assert.Contains(nameof(Vm.HasBarClipboard), raised);

        Vm.Undo();
        Assert.Equal(new[] { (0L, 60), (Bar, 61), (2 * Bar, 60), (3 * Bar, 62) }, Notes);
    }

    [Fact]
    public void U_Q_BR_05_コマンドから呼ぶ()
    {
        Setup(2, 0, Bar);
        Vm.CopyBarsCommand.Execute(null);
        Vm.InsertBarsCommand.Execute(null);
        Assert.Equal(new[] { (Bar, 60), (2 * Bar, 61) }, Notes);
        Vm.RepeatBarsCommand.Execute(null);  // ループは 2 小節目（60）に移っている
        Assert.Equal(new[] { (Bar, 60), (2 * Bar, 60), (3 * Bar, 61) }, Notes);
        Vm.DeleteBarsCommand.Execute(null);
        Assert.Equal(new[] { (Bar, 60), (2 * Bar, 61) }, Notes);
        Vm.Seek(0);
        Vm.PasteBarsCommand.Execute(null);
        Assert.Equal(new[] { (0L, 60), (2 * Bar, 60), (3 * Bar, 61) }, Notes);
        Vm.CutBarsCommand.Execute(null); // ループ（3 小節目）を切り取る
        Assert.Equal(new[] { (0L, 60), (2 * Bar, 61) }, Notes);
        Assert.Same(Vm.InsertBarsCommand, Vm.InsertBarsCommand);
        Assert.Same(Vm.DeleteBarsCommand, Vm.DeleteBarsCommand);
        Assert.Same(Vm.RepeatBarsCommand, Vm.RepeatBarsCommand);
        Assert.Same(Vm.CutBarsCommand, Vm.CutBarsCommand);
        Assert.Same(Vm.CopyBarsCommand, Vm.CopyBarsCommand);
        Assert.Same(Vm.PasteBarsCommand, Vm.PasteBarsCommand);
    }

    [Fact]
    public void U_Q_BR_06_操作で選択を外す()
    {
        Setup(2, 0, Bar);
        Vm.PianoRoll.SelectAll();
        Assert.NotEmpty(Vm.PianoRoll.Selection);
        Vm.InsertBars();
        Assert.Empty(Vm.PianoRoll.Selection);
    }

    // ───────── マーカー ─────────

    [Fact]
    public void U_Q_BR_10_マーカーを置く_名前を聞かないときは最初の名前()
    {
        Setup(1, 0, 0);
        Assert.Empty(Vm.Markers);
        Assert.True(Vm.AddMarkerAt(Bar + 300)); // 小節の頭に置く
        SongMarker marker = Assert.Single(Vm.Markers);
        Assert.Equal((Bar, "マーカー 1"), (marker.Tick, marker.Name));
        Assert.Contains("マーカー「マーカー 1」を置きました", LastStatus);
        Assert.Same(marker, Vm.MarkerAt(Bar + 1919));
        Assert.Null(Vm.MarkerAt(2 * Bar));
        Assert.Null(Vm.MarkerAt(-5));

        Vm.Undo();
        Assert.Empty(Vm.Markers);
    }

    [Theory]
    [InlineData(null, false)]      // キャンセル
    [InlineData("  ", false)]      // 空
    [InlineData(" サビ ", true)]   // 前後の空白を取る
    public void U_Q_BR_11_マーカーの名前を聞く(string? answer, bool added)
    {
        Setup(1, 0, 0);
        string? asked = null;
        Vm.MarkerNameHandler = name =>
        {
            asked = name;
            return answer;
        };
        Assert.Equal(added, Vm.AddMarkerAt(0));
        Assert.Equal("マーカー 1", asked);
        Assert.Equal(added ? new[] { "サビ" } : Array.Empty<string>(), Vm.Markers.Select(m => m.Name));
    }

    [Fact]
    public void U_Q_BR_12_名前の変更と削除()
    {
        Setup(1, 0, 0);
        Vm.AddMarkerAt(0);
        SongMarker marker = Vm.Markers[0];

        Vm.MarkerNameHandler = _ => "マーカー 1";
        Assert.False(Vm.RenameMarkerAt(0));              // 同じ名前
        Vm.MarkerNameHandler = _ => null;
        Assert.False(Vm.RenameMarkerAt(0));              // キャンセル
        Assert.False(Vm.RenameMarkerAt(Bar));            // その小節にない
        Vm.MarkerNameHandler = _ => "A";
        Assert.True(Vm.AddMarkerAt(10));                 // もうある小節に置く → 名前を変える
        Assert.Equal("A", marker.Name);
        Assert.Contains("名前を「A」にしました", LastStatus);
        Vm.Undo();
        Assert.Equal("マーカー 1", marker.Name);
        Assert.Same(marker, Vm.Markers[0]);

        Assert.False(Vm.RemoveMarkerAt(Bar));
        Assert.True(Vm.RemoveMarkerAt(0));
        Assert.Empty(Vm.Markers);
        Assert.Contains("マーカー「マーカー 1」を消しました", LastStatus);
        Vm.Undo();
        Assert.Same(marker, Assert.Single(Vm.Markers));
    }

    [Fact]
    public void U_Q_BR_13_マーカーへ移動と一覧のメニュー()
    {
        Setup(1, 0, 0);
        IReadOnlyList<PianoRollMenuItem> empty = Vm.MarkerMenu();
        PianoRollMenuItem none = Assert.Single(empty);
        Assert.False(none.IsEnabled);
        Assert.Null(none.Click);

        Project.Markers.Add(new SongMarker(0, "イントロ"));
        Project.Markers.Add(new SongMarker(4 * Bar, "サビ"));
        IReadOnlyList<PianoRollMenuItem> menu = Vm.MarkerMenu();
        Assert.Equal(new[] { "イントロ（1 小節目）", "サビ（5 小節目）" }, menu.Select(m => m.Header));
        menu[1].Click!();
        Assert.Equal(4 * Bar, Vm.PositionTick);
        Assert.Contains("マーカー「サビ」へ移動しました", LastStatus);
        Assert.Throws<ArgumentNullException>(() => Vm.JumpToMarker(null!));
    }

    [Fact]
    public void U_Q_BR_14_マーカーの間をループ範囲にする()
    {
        Setup(3, 0, 0);
        Project.Markers.Add(new SongMarker(2 * Bar, "A"));
        Project.Markers.Add(new SongMarker(4 * Bar, "B"));
        int changed = 0;
        Vm.MarkersChanged += (_, _) => changed++;

        Assert.True(Vm.SelectSectionAt(3 * Bar));
        Assert.Equal((2 * Bar, 4 * Bar, true), (Project.Loop.StartTick, Project.Loop.EndTick, Project.Loop.Enabled));
        Assert.True(Vm.LoopEnabled);
        Assert.Equal(1, changed);
        Assert.Contains("3～4 小節目をループ範囲にしました", LastStatus);
        Vm.Undo();
        Assert.Equal((0L, 0L, false), (Project.Loop.StartTick, Project.Loop.EndTick, Project.Loop.Enabled));

        Assert.False(Vm.SelectSectionAt(20 * Bar)); // 曲の終わりより後で後ろにマーカーもない
    }

    [Fact]
    public void U_Q_BR_15_小節のメニュー()
    {
        Setup(2, 0, 0);
        IReadOnlyList<PianoRollMenuItem> menu = Vm.BarMenu();
        Assert.Equal(
            new[] { "対象：ループ範囲がありません", "", "空の小節を入れる", "区間を消して詰める", "区間を後ろへくり返す", "", "区間を切り取り", "区間をコピー", "区間を貼り付け（再生位置の小節へ）" },
            menu.Select(m => m.Header));
        Assert.Equal(new[] { false, true, false, false, false, true, false, false, false }, menu.Select(m => m.IsEnabled));

        Project.Loop = new LoopRange { StartTick = 0, EndTick = Bar };
        menu = Vm.BarMenu();
        Assert.Equal(new[] { true, true, true, true, true, false }, menu.Where(m => !m.IsSeparator).Skip(1).Select(m => m.IsEnabled));
        menu[7].Click!(); // コピー
        Assert.True(Vm.HasBarClipboard);
        menu = Vm.BarMenu();
        Assert.True(menu[8].IsEnabled);
        menu[8].Click!(); // 貼り付け（再生位置 0）
        Assert.Equal(new[] { (0L, 60), (Bar, 60), (2 * Bar, 61) }, Notes);
        menu[2].Click!(); // 空の小節（ループは 2 小節目へ移っている）
        Assert.Equal(new[] { (0L, 60), (2 * Bar, 60), (3 * Bar, 61) }, Notes);
        menu[4].Click!(); // くり返す（ループは 3 小節目へ移っている）
        Assert.Equal(new[] { (0L, 60), (2 * Bar, 60), (3 * Bar, 60), (4 * Bar, 61) }, Notes);
        menu[3].Click!(); // 消して詰める
        Assert.Equal(new[] { (0L, 60), (2 * Bar, 60), (3 * Bar, 61) }, Notes);
        menu[6].Click!(); // 切り取り
        Assert.Equal(new[] { (0L, 60), (2 * Bar, 61) }, Notes);
    }

    [Fact]
    public void U_Q_BR_16_ルーラーの右クリックにマーカーと小節の項目()
    {
        Setup(1, 0, 0);
        IReadOnlyList<PianoRollMenuItem> menu = Vm.RulerMenu(Bar);
        Assert.Equal(new[] { "この小節のテンポ・拍子を変える…", "この小節の変化をなくす", "", "この小節にマーカーを置く…", "", "小節" }, menu.Select(m => m.Header));
        Assert.Equal(Vm.BarMenu().Select(m => m.Header), menu[5].Children.Select(m => m.Header));
        menu[3].Click!();
        Assert.Equal(Bar, Assert.Single(Vm.Markers).Tick);

        menu = Vm.RulerMenu(Bar + 5);
        Assert.Equal(new[] { "マーカー「マーカー 1」の名前を変える…", "マーカー「マーカー 1」を消す" }, menu.Skip(3).Take(2).Select(m => m.Header));
        Vm.MarkerNameHandler = _ => "B";
        menu[3].Click!();
        Assert.Equal("B", Vm.Markers[0].Name);
        menu[4].Click!();
        Assert.Empty(Vm.Markers);
    }

    [Fact]
    public void U_Q_BR_17_区間の表示は元に戻すなどで更新する()
    {
        Setup(2, 0, Bar);
        var raised = new List<string?>();
        Vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        Vm.SetLoopRange(Bar, 2 * Bar);
        Assert.Contains(nameof(Vm.BarSectionText), raised);
        Assert.Equal(new BarSection(1, 2), Vm.BarSection);
    }
}
