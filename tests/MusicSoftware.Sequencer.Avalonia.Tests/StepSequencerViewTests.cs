using Avalonia;
using Avalonia.Controls;
using Rectangle = Avalonia.Controls.Shapes.Rectangle;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.VisualTree;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>ステップ入力の画面と「行を追加」のメニューのテスト。</summary>
public class StepSequencerViewTests
{
    // 再生位置の線：再生中 ∧ 見えている ∧ 範囲内（start≤tick＜end） ∧ ステップの欄の幅＞0
    [Theory]
    [InlineData(true, true, 960, 734, 534.0)] // 334＋(960/1920)×400
    [InlineData(true, true, 0, 734, 334.0)]
    [InlineData(false, true, 960, 734, null)]
    [InlineData(true, false, 960, 734, null)]
    [InlineData(true, true, -1, 734, null)]
    [InlineData(true, true, 1920, 734, null)]
    [InlineData(true, true, 960, 334, null)]
    public void 再生位置の線の位置(bool playing, bool visible, long tick, double viewport, double? expected) =>
        Assert.Equal(expected, StepSequencerView.PlayheadX(playing, visible, tick, 0, 1920, viewport));

    [Fact]
    public void メニューは内蔵ドラム区切りWAV取り込んだ音サンプラーの順()
    {
        SequencerViewModel vm = TestVm.Create();
        IReadOnlyList<MenuEntry> menu = StepRowMenu.Build(vm);
        Assert.Equal(DrumLibrary.Kits.Count + 4, menu.Count);
        Assert.Equal($"内蔵ドラム（{DrumLibrary.Kits[0].Name}）", menu[0].Header);
        Assert.Equal(DrumMap.Sounds.Count, menu[0].Children.Count);
        Assert.True(menu[DrumLibrary.Kits.Count].IsSeparator);
        MenuEntry wav = menu[DrumLibrary.Kits.Count + 1];
        Assert.Equal("WAV ファイルから…", wav.Header);
        MenuEntry imported = menu[DrumLibrary.Kits.Count + 2];
        MenuEntry sampler = menu[DrumLibrary.Kits.Count + 3];
        Assert.False(imported.IsEnabled);
        Assert.False(sampler.IsEnabled);

        // 内蔵ドラムの音を選ぶと行が増える。WAV はファイルを選ばなければ増えない
        int count = vm.Tracks.Count;
        menu[0].Children[0].Click!();
        Assert.Equal(count + 1, vm.Tracks.Count);
        wav.Click!();
        Assert.Equal(count + 1, vm.Tracks.Count);
        Assert.Throws<ArgumentNullException>(() => StepRowMenu.Build(null!));
    }

    [Fact]
    public void 取り込んだ音とサンプラーのキットがあれば選べる()
    {
        string dir = Path.Combine(Path.GetTempPath(), "seqav_" + Guid.NewGuid().ToString("N"));
        try
        {
            SequencerViewModel vm = TestVm.CreateWithSounds(dir);
            IReadOnlyList<MenuEntry> menu = StepRowMenu.Build(vm);
            MenuEntry imported = menu[DrumLibrary.Kits.Count + 2];
            MenuEntry sampler = menu[DrumLibrary.Kits.Count + 3];
            Assert.True(imported.IsEnabled);
            Assert.Equal("kick.wav", Assert.Single(imported.Children).Header);
            MenuEntry kit = Assert.Single(sampler.Children);
            Assert.Equal("サンプラー: A (パッド)", kit.Header);
            Assert.Equal(StepRowMenu.PadCount, kit.Children.Count);
            Assert.Equal("パッド 16", kit.Children[15].Header);

            int count = vm.Tracks.Count;
            imported.Children[0].Click!();
            kit.Children[1].Click!();
            Assert.Equal(count + 2, vm.Tracks.Count);
            Assert.Equal("A パッド2", vm.Tracks[^1].Name);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void メニューの形を画面の項目にする() => Ui.Run(() =>
    {
        int clicked = 0;
        var entries = new[]
        {
            MenuEntry.Group("親", new[] { MenuEntry.Item("子", () => clicked++) }),
            MenuEntry.Separator,
            MenuEntry.Group("空", Array.Empty<MenuEntry>()),
        };
        IReadOnlyList<Control> items = StepSequencerView.ToMenuItems(entries);
        var parent = Assert.IsType<MenuItem>(items[0]);
        Assert.IsType<Separator>(items[1]);
        Assert.False(((MenuItem)items[2]).IsEnabled);
        var child = Assert.IsType<MenuItem>(Assert.Single(parent.ItemsSource!.Cast<object>()));
        child.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(1, clicked);
    });

    [Fact]
    public void 行を表示し操作できる() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.IsStepView = true;
        Assert.True(vm.AddDrumRow(DrumLibrary.DefaultKitPreset, DrumMap.Sounds[0]));
        var view = new StepSequencerView { DataContext = vm };
        var shown = new List<string>();
        view.ShowMessage = m =>
        {
            shown.Add(m);
            return Task.CompletedTask;
        };
        using var w = new TestWindow(view, 900, 300);
        w.Render();

        // ステップの行と縮小表示の行がある
        StepRowViewModel stepRow = vm.Steps.Rows.Single(r => r.IsStepRow);
        StepRowViewModel noteRow = vm.Steps.Rows.Single(r => !r.IsStepRow);
        Button cell = view.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("step"));
        cell.Command!.Execute(null);
        Assert.True(stepRow.Cells[0].IsOn);
        w.Render();

        // 再生中でなければ線を出さない
        view.UpdatePlayhead();
        Rectangle playhead = view.FindControl<Rectangle>("Playhead")!;
        Assert.False(playhead.IsVisible);
        vm.TogglePlay();
        view.UpdatePlayhead();
        Assert.True(playhead.IsVisible);
        vm.StopTransport();

        // 名前・縮小表示でピアノロールを開く
        view.OpenRow(noteRow);
        Assert.True(vm.IsPianoRollView);
        Assert.Same(noteRow.Track, vm.SelectedTrack);
        vm.IsStepView = true;
        view.OpenRow(null);
        Assert.True(vm.IsStepView);

        // 行を消す。最後の1つは消せないと知らせる
        view.RemoveRow(stepRow);
        Assert.Single(vm.Tracks);
        view.RemoveRow(vm.Steps.Rows[0]);
        Assert.Equal(StepSequencerView.LastRowMessage, view.LastMessage);
        Assert.Equal(new[] { StepSequencerView.LastRowMessage }, shown);
        view.RemoveRow(null);

        // メニューを開く
        view.OpenAddRowMenu();
        Assert.NotNull(view.LastAddRowMenu);
        view.LastAddRowMenu!.Close();
    });

    [Fact]
    public void 画面の部品から操作する() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.IsStepView = true;
        var view = new StepSequencerView { DataContext = vm };
        using var w = new TestWindow(view, 900, 300);
        w.Render();

        // 名前のボタン
        Button name = view.GetVisualDescendants().OfType<Button>().First(b => b.GetType() == typeof(Button) && b.DataContext is StepRowViewModel);
        name.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(vm.IsPianoRollView);

        // 縮小表示を左クリック（右クリックでは開かない）
        vm.IsStepView = true;
        w.Render();
        MiniNotesControl mini = view.GetVisualDescendants().OfType<MiniNotesControl>().First();
        Point p = mini.TranslatePoint(new Point(5, 5), w.Window)!.Value;
        w.Down(p.X, p.Y, MouseButton.Right);
        w.Up(p.X, p.Y, MouseButton.Right);
        Assert.True(vm.IsStepView);
        w.Down(p.X, p.Y);
        w.Up(p.X, p.Y);
        Assert.True(vm.IsPianoRollView);

        // 「行を追加」のボタン
        vm.IsStepView = true;
        w.Render();
        view.FindControl<Button>("AddRowButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.NotNull(view.LastAddRowMenu);

        // 名前の右クリック：トラック一覧と同じメニュー（先頭に「ピアノロールで開く」。Issue #168）
        var request = new ContextRequestedEventArgs();
        name.RaiseEvent(request);
        Assert.True(request.Handled);
        MenuItem first = Assert.IsType<MenuItem>(TrackContextMenu.LastMenu!.Items[0]);
        Assert.Equal("ピアノロールで開く", first.Header);
        Assert.Contains(TrackContextMenu.LastMenu.Items.OfType<MenuItem>(), i => (string?)i.Header == "削除" && !i.IsEnabled);
        TrackContextMenu.LastMenu.Close();
        var notRow = new ContextRequestedEventArgs();
        view.OnRowNameContextRequested(new Button { DataContext = vm }, notRow);
        view.OnRowNameContextRequested(null, notRow);
        Assert.False(notRow.Handled);
    });

    [Fact]
    public void 押された部品の行() => Ui.Run(() =>
    {
        SequencerViewModel vm = TestVm.Create();
        vm.Steps.Refresh();
        StepRowViewModel row = vm.Steps.Rows[0];
        Assert.Same(row, StepSequencerView.RowOf(new Button { DataContext = row }));
        Assert.Null(StepSequencerView.RowOf(new Button { DataContext = vm }));
        Assert.Null(StepSequencerView.RowOf(null));
        Assert.Null(StepSequencerView.RowOf("部品でない"));
    });

    [Fact]
    public void ViewModelがなければ何もしない() => Ui.Run(() =>
    {
        var view = new StepSequencerView();
        view.UpdatePlayhead();
        view.OpenAddRowMenu();
        view.OpenRow(null);
        var request = new ContextRequestedEventArgs();
        view.OnRowNameContextRequested(new Button(), request);
        Assert.False(request.Handled);
        view.RemoveRow(null);
        Assert.Null(view.LastAddRowMenu);
    });
}
