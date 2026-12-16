using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using static MusicSoftware.Sequencer.ViewModels.ArrangeViewModel;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>小節の操作とマーカー（Issue #163）の Mac 版の画面のテスト。</summary>
public class BarsMarkersViewTests
{
    private const long Bar = 1920;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public void アレンジのマーカーの帯_描く_クリックで区間_右クリックでメニュー() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        SequencerProject project = vm.Document.Project;
        project.Markers.Add(new SongMarker(0, "イントロ"));
        project.Markers.Add(new SongMarker(2 * Bar, "Aメロ"));
        project.Markers.Add(new SongMarker(40 * Bar, "遠く"));
        project.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));
        var control = new ArrangeControl { DataContext = vm };
        using (var w = new TestWindow(control))
        {
            w.Render();

            // 拡大して後ろへ動かし、左に外れたマーカー・右に外れたマーカーも描く
            vm.Arrange.ZoomAt(8, 0);
            vm.Arrange.ScrollTick = 20 * Bar;
            w.Render();
            vm.Arrange.FitToWidth();
            w.Render();

            // マーカーの帯のクリック：マーカーの間（1～2 小節目）をループ範囲にする
            double x = HeaderWidth + vm.Arrange.TickToX(Bar + 10);
            w.Down(x, RulerHeight + 5);
            w.Up(x, RulerHeight + 5);
            Assert.Equal((0L, 2 * Bar, true), (project.Loop.StartTick, project.Loop.EndTick, project.Loop.Enabled));

            // 右クリック：ルーラーと同じメニュー（1 小節目のマーカー「イントロ」の項目）
            x = HeaderWidth + vm.Arrange.TickToX(10);
            w.Down(x, RulerHeight + 5, MouseButton.Right);
            w.Up(x, RulerHeight + 5, MouseButton.Right);
            ContextMenu menu = Assert.IsType<ContextMenu>(control.LastContextMenu);
            var items = Assert.IsAssignableFrom<IReadOnlyList<Control>>(menu.ItemsSource);
            Assert.Contains(items.OfType<MenuItem>(), m => (string?)m.Header == "マーカー「イントロ」を消す");
            menu.Close();
        }

        vm.Dispose();
    });

    [Fact]
    public void ピアノロールと音声トラックのルーラーにマーカーの名前() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.Document.Project.Markers.Add(new SongMarker(0, "頭"));
        vm.Document.Project.Markers.Add(new SongMarker(8 * Bar, "サビ"));
        vm.Document.Project.Markers.Add(new SongMarker(200 * Bar, "遠く"));
        using (var w = new TestWindow(new PianoRollControl { DataContext = vm }))
        {
            w.Render();
            vm.PianoRoll.ScrollTick = 30 * Bar; // 頭は左へ大きく外れる
            w.Render();
        }

        using (var w = new TestWindow(new AudioClipLaneControl { DataContext = vm }))
        {
            w.Render();
        }

        vm.Dispose();
    });

    [Fact]
    public void マーカーの一覧ボタンと名前の入力() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        var loose = new SequencerView(vm);
        Assert.False(loose.ShowMarkerName(new MarkerNameWindow("x")).Result); // 窓に置いていなければ出さない

        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);

        // 既定の出し方（親の窓の上に出す）
        var dialog = new MarkerNameWindow("a");
        Task<bool> result = view.ShowMarkerName(dialog);
        TestWindow.Flush();
        dialog.Close(true);
        TestWindow.Flush();
        Assert.True(result.Result);

        // 名前の入力：OK なら入れた名前、キャンセルなら置かない
        view.ShowMarkerName = d =>
        {
            d.NameBox.Text = "サビ";
            return Task.FromResult(true);
        };
        Assert.True(vm.AddMarkerAt(Bar));
        Assert.Equal("サビ", vm.Markers[0].Name);
        view.ShowMarkerName = _ => Task.FromResult(false);
        Assert.False(vm.AddMarkerAt(0));

        // 「マーカー ▾」：一覧から選ぶと再生位置を移す
        Button button = view.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "MarkerMenuButton");
        Click(button);
        ContextMenu menu = Assert.IsType<ContextMenu>(view.LastMarkerMenu);
        var items = Assert.IsAssignableFrom<IReadOnlyList<Control>>(menu.ItemsSource);
        MenuItem item = Assert.IsType<MenuItem>(Assert.Single(items));
        Assert.Equal("サビ（2 小節目）", item.Header);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(Bar, vm.PositionTick);
        menu.Close();

        // 編集 ▾ の「小節」と、アレンジのボタン
        Button editButton = view.FindControl<Button>("EditMenuButton")!;
        var edit = (MenuFlyout)editButton.Flyout!;
        edit.ShowAt(editButton);
        w.Render();
        MenuItem bars = edit.Items.OfType<MenuItem>().Single(m => (string?)m.Header == "小節");
        bars.IsSubMenuOpen = true;
        w.Render();
        Assert.Equal(9, bars.Items.Count);
        Assert.Equal(
            new object?[] { vm.InsertBarsCommand, vm.DeleteBarsCommand, vm.RepeatBarsCommand, vm.CutBarsCommand, vm.CopyBarsCommand, vm.PasteBarsCommand },
            bars.Items.OfType<MenuItem>().Skip(1).Select(m => (object?)m.Command));
        Assert.StartsWith("対象：", (string?)((MenuItem)bars.Items[0]!).Header, StringComparison.Ordinal);
        edit.Hide();
        w.Render();
        StackPanel buttons = view.GetLogicalDescendants().OfType<StackPanel>().Single(p => p.Name == "ArrangeBarButtons");
        Assert.Equal(7, buttons.Children.Count);
        vm.Dispose();
    });

    [Fact]
    public void 名前の入力画面_OK_キャンセル_Esc() => Ui.Run(() =>
    {
        var owner = new Window();
        owner.Show();

        var ok = new MarkerNameWindow("初めの名前");
        Assert.Equal("マーカーの名前", ok.Title);
        Assert.Equal(SongMarker.MaxNameLength, ok.NameBox.MaxLength);
        Task<bool> okResult = ok.ShowDialog<bool>(owner);
        TestWindow.Flush();
        ok.NameBox.Text = null;
        Assert.Equal(string.Empty, ok.EnteredName);
        Click(ok.OkButton);
        TestWindow.Flush();
        Assert.True(okResult.Result);

        var cancel = new MarkerNameWindow("a");
        Task<bool> cancelResult = cancel.ShowDialog<bool>(owner);
        TestWindow.Flush();
        Click(cancel.CancelButton);
        TestWindow.Flush();
        Assert.False(cancelResult.Result);

        var esc = new MarkerNameWindow("a");
        Task<bool> escResult = esc.ShowDialog<bool>(owner);
        TestWindow.Flush();
        esc.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None); // Esc 以外は閉じない
        TestWindow.Flush();
        Assert.False(escResult.IsCompleted);
        esc.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        TestWindow.Flush();
        Assert.False(escResult.Result);
        owner.Close();
    });
}
