using Avalonia.Input;
using Avalonia.Controls;
using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>
/// ピアノロールの描画とマウス操作のテスト。部品は 600×400 で置く。
/// 初めの表示は いちばん上 84、段の高さ 12、0.1 ピクセル/tick なので、ノート 72 の段は y=168～180、tick 480 は x=104。
/// </summary>
public class PianoRollControlTests
{
    private const double Row72 = 174;
    private const double Tick480 = 104;

    private static (SequencerViewModel Vm, TestEnvironment Env) CreateVm()
    {
        var env = new TestEnvironment();
        return (new SequencerViewModel(env.CreateContext()), env);
    }

    private static (PianoRollControl Roll, TestWindow Window) Show(SequencerViewModel vm, OsKind os = OsKind.Windows)
    {
        var roll = new PianoRollControl { DataContext = vm, Os = os };
        return (roll, new TestWindow(roll));
    }

    private static NoteEvent AddNote(SequencerViewModel vm, int note, long start, long length, int velocity = 100)
    {
        var n = new NoteEvent { Note = note, StartTick = start, LengthTicks = length, Velocity = velocity };
        vm.Document.SelectedTrack!.Notes.Add(n);
        return n;
    }

    [Fact]
    public void 読み上げソフトにはピアノロールという名前で見える() => Ui.Run(() =>
    {
        global::Avalonia.Automation.Peers.AutomationPeer peer =
            global::Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(new PianoRollControl());
        Assert.Equal("ピアノロール", peer.GetName());
        Assert.Equal(global::Avalonia.Automation.Peers.AutomationControlType.Custom, peer.GetAutomationControlType());
    });

    [Fact]
    public void ViewModelがなくても小さくても描ける() => Ui.Run(() =>
    {
        var roll = new PianoRollControl();
        using (var w = new TestWindow(roll))
        {
            w.Render();
            w.Down(100, 100);
            w.Move(120, 100);
            w.Up(120, 100);
            w.Wheel(100, 100, 0, 1);
        }

        var (vm, _) = CreateVm();
        var small = new PianoRollControl { DataContext = vm };
        using var w2 = new TestWindow(small, 50, 50);
        w2.Render();
        Assert.Equal(0, small.NotesWidth);
    });

    [Fact]
    public void ノート選択ループ番号つきで全部の欄を描ける() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        vm.AddTrack();
        vm.SelectedTrack = vm.Tracks[0];
        NoteEvent a = AddNote(vm, 72, 480, 480);
        AddNote(vm, 61, 960, 240, 30);
        AddNote(vm, 60, 1440, 10); // 番号が入りきらない短い音
        AddNote(vm, 20, 0, 480); // 見えない段
        vm.Tracks[1].Model.Notes.Add(new NoteEvent { Note = 70, StartTick = 0, LengthTicks = 480, Velocity = 90 });
        vm.Document.Project.Loop.StartTick = 0;
        vm.Document.Project.Loop.EndTick = 1920;
        vm.Document.Project.Loop.Enabled = true;
        vm.ShowNoteNumbers = true;
        vm.PianoRoll.SelectNote(a, false);
        var (roll, w) = Show(vm);
        using (w)
        {
            w.Render();

            // ループ無効・番号なし・範囲選択の四角
            vm.Document.Project.Loop.Enabled = false;
            vm.ShowNoteNumbers = false;
            vm.PianoRoll.Tool = EditTool.Select;
            w.Down(400, 300);
            w.Move(450, 310);
            w.Render();
            w.Up(450, 310);

            // 置けない段を暗くする（スケールの音だけ）
            vm.PlacementLimit = PlacementLimit.Scale;
            w.Render();

            // 見えない位置の音（左・右・上・下）と、小節番号を間引く縮尺
            vm.ShowNoteNumbers = true;
            AddNote(vm, 127, 1000, 480);
            AddNote(vm, 0, 1000, 480);
            AddNote(vm, 72, 100000, 480);
            vm.PianoRoll.ScrollTick = 960;
            w.Render();
            vm.PianoRoll.PixelsPerTick = 0.01;
            w.Render();

            // 段が低いと文字を書かない
            vm.PianoRoll.NoteHeight = 6;
            w.Render();
            vm.ShowNoteNumbers = false;

            // トラックがひとつもない
            vm.Document.Project.Tracks.Clear();
            vm.Document.SelectedTrackIndex = 0;
            Assert.Null(vm.Document.SelectedTrack);
            w.Render();
            Assert.Equal(544, roll.NotesWidth);
            Assert.Equal(304, roll.NotesHeight);
        }
    });

    [Fact]
    public void ルーラーを押すと再生位置を移しShiftドラッグでループ範囲を決める() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        var (_, w) = Show(vm);
        using (w)
        {
            w.Down(Tick480, 10);
            Assert.Equal(480, vm.PositionTick);
            w.Move(56 + 96, 10);
            Assert.Equal(960, vm.PositionTick);
            w.Up(56 + 96, 10);

            // Shift のときは再生位置を変えずにループ範囲にする
            w.Down(56 + 192, 10, MouseButton.Left, RawInputModifiers.Shift);
            w.Move(56 + 384, 10, RawInputModifiers.Shift);
            Assert.Equal(960, vm.PositionTick);
            w.Up(56 + 384, 10, MouseButton.Left, RawInputModifiers.Shift);
            Assert.Equal((1920L, 3840L), (vm.Document.Project.Loop.StartTick, vm.Document.Project.Loop.EndTick));

            // 右ボタンではルーラーは反応しない
            w.Down(Tick480, 10, MouseButton.Right);
            w.Up(Tick480, 10, MouseButton.Right);
            Assert.Equal(960, vm.PositionTick);
        }
    });

    [Fact]
    public void 鍵盤を押すと音を出しなぞると切り替わる() => Ui.Run(() =>
    {
        var (vm, env) = CreateVm();
        var (_, w) = Show(vm);
        using (w)
        {
            w.Down(10, Row72);
            w.Move(10, Row72); // 同じ段では切り替えない
            w.Move(10, Row72 - 12);
            w.Up(10, Row72 - 12);
        }

        List<string> log = env.Factory.Created.SelectMany(s => s.Log).ToList();
        Assert.Equal(new[] { "on 72 0.79", "off 72", "on 73 0.79", "off 73" }, log);
    });

    [Fact]
    public void 鉛筆でノートを置き右ドラッグで消して道具を戻す() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        vm.PianoRoll.Tool = EditTool.Pencil;
        var (_, w) = Show(vm);
        using (w)
        {
            w.Down(Tick480 + 2, Row72);
            w.Move(Tick480 + 20, Row72);
            w.Up(Tick480 + 20, Row72);
            NoteEvent n = Assert.Single(vm.Document.SelectedTrack!.Notes);
            Assert.Equal(72, n.Note);

            // 右ボタンは押しただけでは消さない。4 ピクセルより動かしたら、押した位置から消しゴムになる（Issue #167）
            w.Down(Tick480 + 5, Row72, MouseButton.Right);
            Assert.Equal(EditTool.Pencil, vm.PianoRoll.Tool);
            Assert.Single(vm.Document.SelectedTrack!.Notes);
            w.Move(Tick480 + 10, Row72, RawInputModifiers.RightMouseButton);
            Assert.Equal(EditTool.Eraser, vm.PianoRoll.Tool);
            w.Up(Tick480 + 10, Row72, MouseButton.Right);
            Assert.Empty(vm.Document.SelectedTrack!.Notes);
            Assert.Equal(EditTool.Pencil, vm.PianoRoll.Tool);
        }
    });

    [Fact]
    public void ベロシティ欄をドラッグして強さを変える() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        NoteEvent n = AddNote(vm, 72, 480, 480, 100);
        var (_, w) = Show(vm);
        using (w)
        {
            // 欄の上端は y=328。上へ行くほど強い
            w.Down(Tick480 + 1, 330);
            w.Move(Tick480 + 1, 390);
            w.Up(Tick480 + 1, 390);
        }

        Assert.True(n.Velocity < 100);
    });

    [Fact]
    public void つかみが外れたらドラッグを終える() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        vm.PianoRoll.Tool = EditTool.Pencil;
        var (roll, w) = Show(vm);
        using (w)
        {
            w.Down(Tick480 + 2, Row72, MouseButton.Right);
            w.Move(Tick480 + 12, Row72, RawInputModifiers.RightMouseButton);
            Assert.Equal(EditTool.Eraser, vm.PianoRoll.Tool);

            // 部品を外すとつかみが外れる（ウィンドウの切り替えなどと同じ）
            w.Window.Content = null;
            TestWindow.Flush();
            Assert.Equal(EditTool.Pencil, vm.PianoRoll.Tool);
            Assert.Null(roll.Parent);
        }
    });

    [Fact]
    public void カーソルの形が下にあるもので変わる() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        AddNote(vm, 72, 480, 480);
        var (roll, w) = Show(vm);
        using (w)
        {
            w.Move(Tick480 + 20, Row72);
            Assert.Equal(RollCursor.SizeAll, roll.CurrentCursor);
            w.Move(Tick480 + 21, Row72); // 同じ形のまま
            Assert.Equal(RollCursor.SizeAll, roll.CurrentCursor);
            w.Move(Tick480 + 47, Row72);
            Assert.Equal(RollCursor.SizeWestEast, roll.CurrentCursor);
            w.Move(10, 10);
            Assert.Equal(RollCursor.Arrow, roll.CurrentCursor);
            vm.PianoRoll.Tool = EditTool.Eraser;
            w.Move(300, 300);
            Assert.Equal(RollCursor.Cross, roll.CurrentCursor);
            vm.PianoRoll.Tool = EditTool.Pencil;
            w.Move(300, 301);
            Assert.Equal(RollCursor.Hand, roll.CurrentCursor);
        }
    });

    [Fact]
    public void ホイールで拡大と横縦のスクロールをする() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        var (_, w) = Show(vm);
        using (w)
        {
            PianoRollViewModel roll = vm.PianoRoll;
            double ppt = roll.PixelsPerTick;
            w.Wheel(200, 100, 0, 1, RawInputModifiers.Control);
            Assert.True(roll.PixelsPerTick > ppt);
            ppt = roll.PixelsPerTick;
            w.Wheel(200, 100, 0, -1, RawInputModifiers.Control);
            Assert.True(roll.PixelsPerTick < ppt);

            roll.ScrollTick = 2000;
            w.Wheel(200, 100, 0, 1, RawInputModifiers.Shift);
            Assert.True(roll.ScrollTick < 2000);
            double tick = roll.ScrollTick;
            w.Wheel(200, 100, -2, 0);
            Assert.True(roll.ScrollTick > tick);

            int top = roll.TopNote;
            w.Wheel(200, 100, 0, 1);
            Assert.Equal(top + 3, roll.TopNote);
            w.Wheel(200, 100, 0, -1);
            Assert.Equal(top, roll.TopNote);

            // 動きがないときは何もしない
            w.Wheel(200, 100, 0, 0);
            Assert.Equal(top, roll.TopNote);
        }
    });

    [Fact]
    public void MacではCommandで拡大しCtrlでは拡大しない() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        var (_, w) = Show(vm, OsKind.MacOS);
        using (w)
        {
            double ppt = vm.PianoRoll.PixelsPerTick;
            int top = vm.PianoRoll.TopNote;
            w.Wheel(200, 100, 0, 1, RawInputModifiers.Control);
            Assert.Equal(ppt, vm.PianoRoll.PixelsPerTick);
            Assert.Equal(top + 3, vm.PianoRoll.TopNote);
            w.Wheel(200, 100, 0, 1, RawInputModifiers.Meta);
            Assert.True(vm.PianoRoll.PixelsPerTick > ppt);
        }
    });

    [Fact]
    public void 再生位置が見えないときだけスクロールする() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        var (roll, w) = Show(vm);
        using (w)
        {
            roll.FollowPlayhead(480);
            Assert.Equal(0, vm.PianoRoll.ScrollTick);
            roll.FollowPlayhead(100000);
            Assert.Equal(100000, vm.PianoRoll.ScrollTick);
            vm.PianoRoll.ScrollTick = 1000;
            roll.FollowPlayhead(0);
            Assert.Equal(0, vm.PianoRoll.ScrollTick);
        }

        // ViewModel がなければ何もしない
        new PianoRollControl().FollowPlayhead(10);
    });

    [Fact]
    public void ViewModelを替えると前の通知を外す() => Ui.Run(() =>
    {
        var (vm1, _) = CreateVm();
        var (vm2, _) = CreateVm();
        var (roll, w) = Show(vm1);
        using (w)
        {
            int changed = 0;
            roll.ViewChanged += (_, _) => changed++;
            roll.DataContext = vm2;
            vm1.PianoRoll.Invalidate();
            Assert.Equal(0, changed);
            vm2.PianoRoll.Invalidate();
            Assert.Equal(1, changed);
            roll.DataContext = null;
            vm2.PianoRoll.Invalidate();
            Assert.Equal(1, changed);
        }
    });
    // ───── Issue #167：右クリックのメニュー・縦の拡大・拡大のボタン ─────

    [Fact]
    public void 右クリックで音を選んでメニューを開き音は消さない() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        NoteEvent n = AddNote(vm, 72, 480, 480);
        var (roll, w) = Show(vm);
        using (w)
        {
            w.Down(Tick480 + 5, Row72, MouseButton.Right);
            w.Move(Tick480 + 7, Row72, RawInputModifiers.RightMouseButton); // 4 ピクセル以内はドラッグにしない
            w.Up(Tick480 + 7, Row72, MouseButton.Right);

            Assert.Single(vm.Document.SelectedTrack!.Notes);
            Assert.Equal(new[] { n }, vm.PianoRoll.Selection);
            Assert.Equal(EditTool.Select, vm.PianoRoll.Tool);
            ContextMenu menu = Assert.IsType<ContextMenu>(roll.LastContextMenu);
            var items = Assert.IsAssignableFrom<IReadOnlyList<Control>>(menu.ItemsSource);
            Assert.Equal("切り取り", Assert.IsType<MenuItem>(items[0]).Header);
            Assert.IsType<Separator>(items[5]);
            menu.Close();
        }
    });

    [Fact]
    public void 右ボタンをドラッグしたらメニューは開かない() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        AddNote(vm, 72, 480, 480);
        var (roll, w) = Show(vm);
        using (w)
        {
            w.Down(Tick480 + 5, Row72, MouseButton.Right);
            w.Move(Tick480 + 30, Row72, RawInputModifiers.RightMouseButton);
            w.Up(Tick480 + 30, Row72, MouseButton.Right);
            Assert.Empty(vm.Document.SelectedTrack!.Notes);
            Assert.Null(roll.LastContextMenu);
        }
    });

    [Fact]
    public void Altホイールで縦を拡大縮小する() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        var (_, w) = Show(vm);
        using (w)
        {
            PianoRollViewModel roll = vm.PianoRoll;
            w.Wheel(200, 100, 0, 1, RawInputModifiers.Alt);
            Assert.True(roll.NoteHeight > 12);
            w.Wheel(200, 100, 0, -1, RawInputModifiers.Alt);
            Assert.Equal(12, roll.NoteHeight, 6);
        }
    });

    [Fact]
    public void 拡大縮小と全体を表示のボタンの処理() => Ui.Run(() =>
    {
        var (vm, _) = CreateVm();
        AddNote(vm, 60, 0, 1920);
        var (roll, w) = Show(vm);
        using (w)
        {
            PianoRollViewModel r = vm.PianoRoll;
            double ppt = r.PixelsPerTick;
            roll.ZoomIn();
            Assert.Equal(ppt * 1.25, r.PixelsPerTick, 6);
            roll.ZoomOut();
            Assert.Equal(ppt, r.PixelsPerTick, 6);
            roll.ShowAll();
            Assert.True(r.TickToX(1920) <= roll.NotesWidth);
            Assert.Equal(62, r.TopNote);
        }
    });

    [Fact]
    public void ViewModelがなければボタンの処理は何もしない() => Ui.Run(() =>
    {
        var roll = new PianoRollControl();
        roll.ZoomIn();
        roll.ZoomOut();
        roll.ShowAll();
        roll.OpenContextMenu(new global::Avalonia.Point(100, 100));
        Assert.Null(roll.LastContextMenu);
    });

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("Ctrl+D", "Ctrl+D")]
    [InlineData("Shift+↑", "Shift+Up")]
    [InlineData("Shift+↓", "Shift+Down")]
    [InlineData("Delete", "Delete")]
    [InlineData("Ctrl+Ctrl+", null)] // 読めない
    public void メニューのキーの表示をAvaloniaの形にする(string? text, string? expected)
    {
        KeyGesture? g = PianoRollControl.ToGesture(text);
        Assert.Equal(expected is null ? null : KeyGesture.Parse(expected), g);
    }

    [Fact]
    public void メニューの形から項目を作る_子_区切り_選べない_押したとき() => Ui.Run(() =>
    {
        int clicked = 0;
        var child = new PianoRollMenuItem("子", null, () => clicked++, Array.Empty<PianoRollMenuItem>());
        var entries = new[]
        {
            new PianoRollMenuItem("親", null, null, new[] { child }),
            PianoRollMenuItem.Separator,
            new PianoRollMenuItem("だめ", "Q", () => clicked += 10, Array.Empty<PianoRollMenuItem>(), IsEnabled: false),
        };
        IReadOnlyList<Control> items = PianoRollControl.ToMenuItems(entries);
        var parent = Assert.IsType<MenuItem>(items[0]);
        Assert.IsType<Separator>(items[1]);
        var disabled = Assert.IsType<MenuItem>(items[2]);
        Assert.False(disabled.IsEnabled);
        Assert.Equal(KeyGesture.Parse("Q"), disabled.InputGesture);
        var childItem = Assert.IsType<MenuItem>(Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<Control>>(parent.ItemsSource)!));
        childItem.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(1, clicked);
        Assert.Null(parent.InputGesture);
    });
}
