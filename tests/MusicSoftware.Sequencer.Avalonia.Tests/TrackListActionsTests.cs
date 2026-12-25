using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Avalonia.Controls;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Sequencer.ViewModels.Mixer;
using MusicSoftware.Shared.Avalonia.Theme;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>トラック一覧・ミキサーの右クリックメニュー、その場の名前の変更、ドラッグでの並べ替え（Mac 版、Issue #168）。</summary>
public class TrackListActionsTests
{
    private static SequencerViewModel CreateVm(int tracks)
    {
        SequencerViewModel vm = TestVm.Create();
        while (vm.Document.Project.Tracks.Count < tracks)
        {
            vm.AddTrack();
        }

        for (int i = 0; i < tracks; i++)
        {
            vm.Document.Project.Tracks[i].Name = ((char)('A' + i)).ToString();
        }

        vm.SelectedTrack = vm.Tracks[0];
        return vm;
    }

    private static string Names(SequencerViewModel vm) => string.Join(",", vm.Document.Project.Tracks.Select(t => t.Name));

    /// <summary>一覧の行（DataContext がそのトラックの Grid）。</summary>
    private static Grid RowOf(SequencerView view, TrackViewModel track) =>
        view.FindControl<ListBox>("TrackList")!.GetVisualDescendants().OfType<Grid>().First(g => g.DataContext == track && g.ColumnDefinitions.Count == 2);

    private static KeyEventArgs Key(Key key) => new() { Key = key, RoutedEvent = InputElement.KeyDownEvent };

    [Fact]
    public void メニューの部品_項目がなければ開かない() => Ui.Run(() =>
    {
        var target = new Border();
        using var w = new TestWindow(target);
        Assert.Throws<ArgumentNullException>(() => TrackContextMenu.Open(null!, Array.Empty<PianoRollMenuItem>()));
        Assert.Throws<ArgumentNullException>(() => TrackContextMenu.Open(target, null!));
        Assert.False(TrackContextMenu.Open(target, Array.Empty<PianoRollMenuItem>()));
        var items = new[] { new PianoRollMenuItem("名前を変える", "F2", () => { }, Array.Empty<PianoRollMenuItem>()) };
        Assert.True(TrackContextMenu.Open(target, items));
        Assert.Equal("名前を変える", Assert.IsType<MenuItem>(Assert.Single(TrackContextMenu.LastMenu!.Items)).Header);
        TrackContextMenu.LastMenu.Close();
    });

    [Fact]
    public void 一覧の右クリック_その行を選んでメニューを出す() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(3);
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();
        var request = new ContextRequestedEventArgs();
        RowOf(view, vm.Tracks[1]).RaiseEvent(request);
        Assert.True(request.Handled);
        Assert.Same(vm.Tracks[1], vm.SelectedTrack);
        Assert.Equal(
            new[] { "名前を変える", "複製", "上へ移動", "下へ移動", "色", "設定…", "削除" },
            TrackContextMenu.LastMenu!.Items.OfType<MenuItem>().Select(i => (string)i.Header!));
        TrackContextMenu.LastMenu.Close();

        // トラックでない部品からは出さない
        var other = new ContextRequestedEventArgs();
        view.OnTrackContextRequested(new Border(), other);
        view.OnTrackContextRequested(null, other);
        Assert.False(other.Handled);
    });

    [Fact]
    public void F2とEnterで名前を変え_Escでやめ_離れると決める() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(2);
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();
        TrackViewModel track = vm.Tracks[0];

        // F2 以外のキー：何もしない
        KeyEventArgs other = Key(global::Avalonia.Input.Key.A);
        view.OnTrackListKeyDown(null, other);
        Assert.False(other.Handled);
        Assert.False(track.IsRenaming);

        KeyEventArgs f2 = Key(global::Avalonia.Input.Key.F2);
        view.OnTrackListKeyDown(null, f2);
        Assert.True(f2.Handled);
        Assert.True(track.IsRenaming);
        w.Render();
        TestWindow.Flush();
        TextBox box = RowOf(view, track).GetVisualDescendants().OfType<TextBox>().Single();
        Assert.True(box.IsVisible);
        Assert.Equal("A", box.Text);

        // 名前を変えている途中の F2：何もしない
        KeyEventArgs again = Key(global::Avalonia.Input.Key.F2);
        view.OnTrackListKeyDown(null, again);
        Assert.False(again.Handled);

        // Enter で決める
        track.EditName = "ピアノ";
        KeyEventArgs enter = Key(global::Avalonia.Input.Key.Enter);
        view.OnRenameBoxKeyDown(box, enter);
        Assert.True(enter.Handled);
        Assert.Equal("ピアノ", track.Name);
        Assert.False(track.IsRenaming);

        // Esc でやめる
        vm.BeginRenameTrack(track);
        track.EditName = "使わない";
        KeyEventArgs escape = Key(global::Avalonia.Input.Key.Escape);
        view.OnRenameBoxKeyDown(box, escape);
        Assert.True(escape.Handled);
        Assert.Equal("ピアノ", track.Name);

        // ほかのキーは文字の入力に任せる
        vm.BeginRenameTrack(track);
        KeyEventArgs letter = Key(global::Avalonia.Input.Key.B);
        view.OnRenameBoxKeyDown(box, letter);
        Assert.False(letter.Handled);
        Assert.True(track.IsRenaming);

        // 離れると決める
        track.EditName = "エレピ";
        view.OnRenameBoxLostFocus(box, new RoutedEventArgs());
        Assert.Equal("エレピ", track.Name);

        // トラックでない部品：何もしない
        KeyEventArgs none = Key(global::Avalonia.Input.Key.Enter);
        view.OnRenameBoxKeyDown(new TextBox(), none);
        view.OnRenameBoxKeyDown(null, none);
        Assert.False(none.Handled);
        view.OnRenameBoxLostFocus(new TextBox(), new RoutedEventArgs());
        view.OnRenameBoxLostFocus(null, new RoutedEventArgs());

        // 選んでいるトラックがない（一覧が空になった途中）での F2：何もしない
        vm.Document.Project.Tracks.Clear();
        vm.Document.SelectedTrackIndex = 5;
        Assert.Null(vm.SelectedTrack);
        KeyEventArgs empty = Key(global::Avalonia.Input.Key.F2);
        view.OnTrackListKeyDown(null, empty);
        Assert.False(empty.Handled);
    });

    [Fact]
    public void 名前を変えている途中で作られた行は入力欄から始まる() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(2);
        vm.BeginRenameTrack(vm.Tracks[1]);
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();
        TestWindow.Flush();
        TextBox box = RowOf(view, vm.Tracks[1]).GetVisualDescendants().OfType<TextBox>().Single();
        Assert.True(box.IsVisible);
        Assert.Equal("B", box.Text);
    });

    [Fact]
    public void 名前の欄でのダブルクリックでは設定を開かない_設定を頼まれたら開く() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(2);
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        int opened = 0;
        view.ShowTrackSettings = _ =>
        {
            opened++;
            return Task.FromResult(false);
        };
        vm.BeginRenameTrack(vm.Tracks[0]);
        w.Render();
        TextBox box = RowOf(view, vm.Tracks[0]).GetVisualDescendants().OfType<TextBox>().Single();
        box.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
        Assert.Equal(0, opened);

        // 押された部品が分からないとき（画面の部品でない）：選んでいるトラックの設定を開く
        view.OnTrackDoubleTapped(null, new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
        Assert.Equal(1, opened);

        // メニューの「設定…」（チャンネルラック・ミキサーからも同じ）
        vm.RequestTrackSettings(vm.Tracks[1]);
        Assert.Equal(2, opened);
    });

    [Fact]
    public void 番号の色帯をドラッグで並べ替える() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(3);
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();
        ListBox list = view.FindControl<ListBox>("TrackList")!;

        // 位置から行：最初の行より上は先頭、最後の行より下は最後
        Assert.Equal(0, view.TrackIndexAt(-50));
        Assert.Equal(2, view.TrackIndexAt(5000));
        Assert.False(view.EndTrackDrag(0));                         // ドラッグしていない

        // A の色帯を押して C の行で離す
        Border handle = RowOf(view, vm.Tracks[0]).GetVisualDescendants().OfType<Border>().First(b => b.Width == 22);
        Point from = handle.TranslatePoint(new Point(5, 5), w.Window)!.Value;
        Control lastRow = list.ContainerFromIndex(2)!;
        Point to = lastRow.TranslatePoint(new Point(5, lastRow.Bounds.Height - 2), w.Window)!.Value;
        w.Down(from.X, from.Y);
        Assert.Same(vm.Tracks[0], vm.SelectedTrack);
        w.Move(to.X, to.Y);
        w.Up(to.X, to.Y);
        Assert.Equal("B,C,A", Names(vm));
        Assert.Equal("A", vm.SelectedTrack!.Name);

        // 右ボタンではドラッグしない
        w.Render();
        handle = RowOf(view, vm.Tracks[2]).GetVisualDescendants().OfType<Border>().First(b => b.Width == 22);
        from = handle.TranslatePoint(new Point(5, 5), w.Window)!.Value;
        w.Down(from.X, from.Y, MouseButton.Right);
        w.Up(from.X, from.Y, MouseButton.Right);
        Assert.Equal("B,C,A", Names(vm));
    });

    [Fact]
    public void 画面の外の行は飛ばして位置から行を求める() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(SequencerProject.MaxTracks);
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 500);
        w.Render();
        ListBox list = view.FindControl<ListBox>("TrackList")!;
        Assert.Null(list.ContainerFromIndex(SequencerProject.MaxTracks - 1));   // 画面の外の行は作られていない
        Assert.Equal(SequencerProject.MaxTracks - 1, view.TrackIndexAt(100000));
        Assert.Equal(0, view.TrackIndexAt(0));
    });

    [Fact]
    public void 色を変えると一覧の色帯の色が変わる() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(2);
        var view = new SequencerView(vm);
        using var w = new TestWindow(view, 1400, 900);
        w.Render();
        Border Handle() => RowOf(view, vm.Tracks[1]).GetVisualDescendants().OfType<Border>().First(b => b.Width == 22);
        Assert.Same(TrackColorConverter.BrushFor(1, TrackColorShade.Base), Handle().Background);
        vm.SetTrackColor(vm.Tracks[1], 7);
        w.Render();
        Assert.Same(TrackColorConverter.BrushFor(7, TrackColorShade.Base), Handle().Background);
    });

    [Fact]
    public void ミキサーの名前の帯_トラックだけメニュー_色は色の番号で描き直す() => Ui.Run(() =>
    {
        SequencerViewModel vm = CreateVm(2);
        MixerEditing.AddBus(vm.Document.Project);
        vm.Mixer.Refresh();
        var view = new MixerView { DataContext = vm.Mixer };
        using var w = new TestWindow(view, 1200, 700);
        w.Render();
        MixerStripViewModel track = vm.Mixer.Strips[1];
        MixerStripViewModel bus = vm.Mixer.Strips[2];

        var request = new ContextRequestedEventArgs();
        view.OnStripNameContextRequested(new Border { DataContext = track }, request);
        Assert.True(request.Handled);
        Assert.Equal("名前を変える", ((MenuItem)TrackContextMenu.LastMenu!.Items[0]!).Header);
        TrackContextMenu.LastMenu.Close();
        var busRequest = new ContextRequestedEventArgs();
        view.OnStripNameContextRequested(new Border { DataContext = bus }, busRequest);
        view.OnStripNameContextRequested(new Border(), busRequest);
        view.OnStripNameContextRequested(null, busRequest);
        Assert.False(busRequest.Handled);

        // 実際の名前の帯の右クリック
        Border nameBar = view.GetVisualDescendants().OfType<Border>().First(b => b.DataContext == track && ToolTip.GetTip(b) is string);
        var real = new ContextRequestedEventArgs();
        nameBar.RaiseEvent(real);
        Assert.True(real.Handled);
        TrackContextMenu.LastMenu!.Close();

        // 2つ目の値（色の番号）は描き直しの合図。色は帯から決める
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        object?[] values = { track, track.ColorIndex };
        Assert.Same(TrackColorConverter.BrushFor(1, TrackColorShade.Strip), MixerStripColors.NameBackgroundByColor.Convert(values, typeof(IBrush), null, culture));
        Assert.Same(TrackColorConverter.BrushFor(1, TrackColorShade.Text), MixerStripColors.NameForegroundByColor.Convert(values, typeof(IBrush), null, culture));
        Assert.Same(Brushes.Transparent, MixerStripColors.NameBackgroundByColor.Convert(Array.Empty<object?>(), typeof(IBrush), null, culture));
        vm.SetTrackColor(vm.Tracks[1], 4);
        Assert.Same(TrackColorConverter.BrushFor(4, TrackColorShade.Strip), MixerStripColors.NameBackgroundByColor.Convert(new object?[] { track, track.ColorIndex }, typeof(IBrush), null, culture));
        w.Render();
    });
}
