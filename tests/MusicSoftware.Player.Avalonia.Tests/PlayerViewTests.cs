using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Input.Raw;
using Avalonia.Headless;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using MusicSoftware.Player.Avalonia;
using MusicSoftware.Core.Assets;
using MusicSoftware.Player.Models;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>プレイヤー画面（ヘッドレスで表示して操作する）。</summary>
public sealed class PlayerViewTests
{
    /// <summary>複数条件網羅：取り込み・パート分離の部品の有無で、ボタンが出るかが決まる。</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void 部品があるときだけ取り込みとパート分離のボタンを出す(bool withYouTube, bool withStems) => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(withYouTube, withStems);
        using PlayerViewModel vm = setup.CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        window.Render();

        Assert.Equal(withYouTube, view.YouTubeButton.IsVisible);
        Assert.Equal(withStems, view.StemSeparationButton.IsVisible);
        Assert.Same(vm, view.DataContext);
        Assert.Equal(2, view.TrackList.ItemCount);
    });

    [Fact]
    public void XAMLの読み込み用の作り方でも部品はそろう() => Ui.Run(() =>
    {
        var view = new PlayerView();
        Assert.NotNull(view.TrackList);
        Assert.Throws<ArgumentNullException>(() => new PlayerView(null!));
    });

    [Fact]
    public void 表示は値に合わせて変わる_再生ボタン_表紙_コードの帯() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        setup.Player.Tags.Infos[TestPaths.Song(0)] = new TrackInfo("曲", "歌手", "", TimeSpan.FromSeconds(60), TestImages.Png(20, 20));
        using PlayerViewModel vm = setup.CreateViewModel(1);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);

        Assert.Equal("▶", view.PlayPauseButton.Content);
        Assert.True(view.CoverPlaceholder.IsVisible);

        vm.PlayTrack(vm.Tracks[0]);
        TestWindow.Flush();
        Assert.Equal("⏸", view.PlayPauseButton.Content);
        Assert.NotNull(view.CoverImage.Source);
        Assert.False(view.CoverPlaceholder.IsVisible);

        vm.ShowChords = true;
        TestWindow.Flush();
        Assert.True(view.ChordLane.IsVisible);
        vm.ShowChords = false;
        TestWindow.Flush();
        Assert.False(view.ChordLane.IsVisible);
        window.Render();

        // スリープタイマーのボタンは選べる分だけ並び、押すとタイマーが始まる
        Assert.Equal(vm.SleepTimerChoices.Count, view.SleepTimerButtons.ItemCount);
        var first = (Button)view.SleepTimerButtons.ContainerFromIndex(0)!.GetVisualDescendants().OfType<Button>().First();
        first.Command!.Execute(first.CommandParameter);
        Assert.NotEqual(string.Empty, vm.SleepTimerText);

        // イコライザーの帯の数
        Assert.Equal(vm.EqualizerBands.Count, view.EqualizerBands.ItemCount);
    });

    [Fact]
    public void 検索で一覧を絞り込み_画面から外れると追わない() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        using PlayerViewModel vm = setup.CreateViewModel(3);
        var view = new PlayerView(vm);
        var window = new TestWindow(view, 1200, 800);

        view.SearchBox.Text = Path.GetFileNameWithoutExtension(TestPaths.Song(1));
        TestWindow.Flush();
        Assert.Single(view.Tracks.Items);

        window.Dispose();
        TestWindow.Flush();
        vm.SearchText = "";
        Assert.Single(view.Tracks.Items);
    });

    [Fact]
    public void 落としたファイルとフォルダを足す() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        using PlayerViewModel vm = setup.CreateViewModel();
        var view = new PlayerView(vm);
        string root = Path.Combine(Path.GetTempPath(), "player-avalonia-view-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllBytes(Path.Combine(root, "b.mp3"), [0]);
            string single = Path.Combine(Path.GetTempPath(), "single.mp3");
            view.AddDroppedPaths([root, single]);
            Assert.Equal(new[] { Path.Combine(root, "b.mp3"), single }, vm.Tracks.Select(t => t.Path));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });

    [Fact]
    public void 曲を落とした行へ動かす_行がなければ最後へ() => Ui.Run(() =>
    {
        using PlayerViewModel vm = new PlayerTestSetup(false, false).CreateViewModel(3);
        var view = new PlayerView(vm);
        Track a = vm.Tracks[0];
        Track c = vm.Tracks[2];

        view.MoveDroppedTrack(c, a);
        Assert.Same(c, vm.Tracks[0]);
        Assert.Same(c, vm.SelectedTrack);

        view.MoveDroppedTrack(c, null);
        Assert.Same(c, vm.Tracks[2]);
    });

    [Fact]
    public void 行の部品から曲を探す() => Ui.Run(() =>
    {
        var track = new Track("x.mp3");
        Assert.Same(track, PlayerView.FindTrack(new TextBlock { DataContext = track }));
        Assert.Null(PlayerView.FindTrack(new TextBlock { DataContext = "曲ではない" }));
        Assert.Null(PlayerView.FindTrack("部品ではない"));
        Assert.Null(PlayerView.FindTrack(null));
    });

    // 判定条件：ファイルか・曲か・どちらでもないか
    [Fact]
    public void ドラッグ中のデータで受け付ける操作が決まる() => Ui.Run(() =>
    {
        Assert.Equal(DragDropEffects.Copy, PlayerView.EffectsFor(FileData("a.mp3")));
        Assert.Equal(DragDropEffects.Move, PlayerView.EffectsFor(TrackData(new Track("a.mp3"))));
        var text = new DataTransfer();
        text.Add(DataTransferItem.CreateText("文字"));
        Assert.Equal(DragDropEffects.None, PlayerView.EffectsFor(text));
    });

    // 判定条件：曲（ファイルの形も持つ）を先に見る・アプリの中のファイル（Issue #114）
    [Fact]
    public void ドラッグ中のデータ_曲はファイルの形も持つが移動_アプリの中のファイルは追加() => Ui.Run(() =>
    {
        DataTransfer both = AudioSendUi.CreateDragData(new[] { "a.mp3" });
        both.Add(DataTransferItem.Create(PlayerView.TrackFormat, new Track("a.mp3")));
        Assert.Equal(DragDropEffects.Move, PlayerView.EffectsFor(both));
        Assert.Equal(DragDropEffects.Copy, PlayerView.EffectsFor(AudioSendUi.CreateDragData(new[] { "a.mp3" })));
    });

    [Fact]
    public void ウィンドウへのドロップ_ほかのモードの一覧から運んだファイルを追加する() => Ui.Run(() =>
    {
        using PlayerViewModel vm = new PlayerTestSetup(false, false).CreateViewModel(1);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        Point list = view.TrackList.TranslatePoint(new Point(20, 200), window.Window)!.Value;
        Drop(window, list, AudioSendUi.CreateDragData(new[] { Path.Combine(Path.GetTempPath(), "rec.wav") }));
        Assert.Equal(2, vm.Tracks.Count);
        Assert.EndsWith("rec.wav", vm.Tracks[1].Path, StringComparison.Ordinal);
    });

    [Fact]
    public void 右クリックの送る_開くたびに送り先を作り直し_曲を選んでいなければ押せない() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        using PlayerViewModel vm = setup.CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        Assert.Contains(view.SendMenu, (IEnumerable<Control>)view.TrackList.ContextMenu!.ItemsSource!);

        vm.SelectedTrack = null;
        view.RefreshSendMenu();
        Assert.False(view.SendMenu.IsEnabled);
        Assert.Equal(AudioSendService.NoTargetLabel, Assert.Single((IEnumerable<MenuItem>)view.SendMenu.ItemsSource!).Header);

        vm.SelectedTrack = vm.Tracks[1];
        view.TrackList.RaiseEvent(new ContextRequestedEventArgs()); // 右クリックで開くと作り直す
        TestWindow.Flush();
        Assert.True(view.TrackList.ContextMenu.IsOpen);
        Assert.True(view.SendMenu.IsEnabled);
        view.TrackList.ContextMenu.Close();
    });

    [Fact]
    public void 複数選択_一覧で選んだ曲をViewModelへ渡す_右クリックの項目は選んだ曲で決まる() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        using PlayerViewModel vm = setup.CreateViewModel(3);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        window.Render();
        Assert.Equal(SelectionMode.Multiple, view.TrackList.SelectionMode);
        Assert.Equal(
            new Control[] { view.SendMenu, view.LocateMenu, view.RemoveMenu, view.RemoveMissingMenu },
            ((IEnumerable<Control>)view.TrackList.ContextMenu!.ItemsSource!).Where(c => c is MenuItem));

        view.TrackList.SelectedItems!.Add(vm.Tracks[2]);
        view.TrackList.SelectedItems.Add(vm.Tracks[0]);
        Assert.Equal(new[] { vm.Tracks[0], vm.Tracks[2] }, vm.SelectedTracks);

        // 見つかる曲だけ：送る・外すは使え、場所を探す・見つからない曲を外すは使えない
        view.RefreshSendMenu();
        Assert.Equal(new[] { true, false, true, false }, new[] { view.SendMenu.IsEnabled, view.LocateMenu.IsEnabled, view.RemoveMenu.IsEnabled, view.RemoveMissingMenu.IsEnabled });

        // 見つからない曲だけ：送るは使えず、場所を探す・見つからない曲を外すは使える
        vm.Tracks[1].IsMissing = true;
        view.TrackList.SelectedItems.Clear();
        view.TrackList.SelectedItems.Add(vm.Tracks[1]);
        view.RefreshSendMenu();
        Assert.Equal(new[] { false, true, true, true }, new[] { view.SendMenu.IsEnabled, view.LocateMenu.IsEnabled, view.RemoveMenu.IsEnabled, view.RemoveMissingMenu.IsEnabled });

        // 何も選んでいない
        view.TrackList.SelectedItems.Clear();
        Assert.Empty(vm.SelectedTracks);
        view.RefreshSendMenu();
        Assert.False(view.RemoveMenu.IsEnabled);
    });

    [Fact]
    public void プレイリストの切り替え欄と見つからない曲の知らせを出す() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        using PlayerViewModel vm = setup.CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        window.Render();
        Assert.Contains(view.GetVisualDescendants().OfType<Control>(), c => CoachMark.GetId(c) == "player.playlists");
        Button removeMissing = view.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "見つからない曲を外す"));
        Assert.False(removeMissing.IsEffectivelyVisible);

        vm.Tracks[0].IsMissing = true;
        vm.AddFiles(Array.Empty<string>(), playNow: false);   // 見つからない曲があるかを知らせ直す
        window.Render();
        Assert.True(removeMissing.IsEffectivelyVisible);
    });

    [Fact]
    public void Tabの順は再生操作_音の調整_プレイリスト_スライダーなども選べる() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        using PlayerViewModel vm = setup.CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1400, 900);
        window.Render();

        // 再生位置から Tab を押していき、フォーカスが移った順を記録する（一巡したら止める）
        var order = new List<IInputElement>();
        view.SeekSlider.Focus(NavigationMethod.Tab);
        TestWindow.Flush();
        IInputElement? focused = window.Window.FocusManager!.GetFocusedElement();
        while (focused is not null && order.Count < 300 && !order.Contains(focused))
        {
            order.Add(focused);
            window.Window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
            window.Window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
            TestWindow.Flush();
            focused = window.Window.FocusManager!.GetFocusedElement();
        }

        int IndexOf(Func<Control, bool> match) => order.FindIndex(e => e is Control c && match(c));
        int seek = IndexOf(c => ReferenceEquals(c, view.SeekSlider));
        int play = IndexOf(c => ReferenceEquals(c, view.PlayPauseButton));
        int volume = IndexOf(c => c is Slider && global::Avalonia.Automation.AutomationProperties.GetName(c) == "音量");
        int pitch = IndexOf(c => c is Slider && global::Avalonia.Automation.AutomationProperties.GetName(c) == "キー");
        int speed = IndexOf(c => c is Slider && global::Avalonia.Automation.AutomationProperties.GetName(c) == "速度");
        int eq = IndexOf(c => c is ComboBox && global::Avalonia.Automation.AutomationProperties.GetName(c) == "イコライザーのプリセット");
        int playlists = IndexOf(c => c is ComboBox && global::Avalonia.Automation.AutomationProperties.GetName(c) == "プレイリストの切り替え");
        int list = IndexOf(c => ReferenceEquals(c, view.TrackList) || c is ListBoxItem);
        Assert.Equal(0, seek);
        Assert.True(seek < play && play < volume && volume < pitch && pitch < speed && speed < eq && eq < playlists && playlists < list,
            $"seek={seek} play={play} volume={volume} pitch={pitch} speed={speed} eq={eq} playlists={playlists} list={list}");
        Assert.All(view.GetVisualDescendants().OfType<Slider>(), s => Assert.True(s.Focusable));
    });

    [Fact]
    public void 一覧でEnterを押すと選んでいる曲を再生する() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        using PlayerViewModel vm = setup.CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        window.Render();

        vm.SelectedTrack = null;
        Assert.False(view.PlaySelectedOnEnter(Key.Enter, KeyModifiers.None));   // 選んでいない
        vm.SelectedTrack = vm.Tracks[1];
        Assert.False(view.PlaySelectedOnEnter(Key.Space, KeyModifiers.None));   // Enter でない
        Assert.False(view.PlaySelectedOnEnter(Key.Enter, KeyModifiers.Shift));  // ほかのキーと一緒
        Assert.Null(vm.CurrentTrack);

        view.TrackList.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Assert.Same(vm.Tracks[1], vm.CurrentTrack);
    });

    [Fact]
    public void ウィンドウへのドロップ_ファイルは追加_曲は移動_それ以外は何もしない() => Ui.Run(() =>
    {
        using PlayerViewModel vm = new PlayerTestSetup(false, false).CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        Point list = view.TrackList.TranslatePoint(new Point(20, 200), window.Window)!.Value;

        Drop(window, list, FileData("c.mp3"));
        TestWindow.Flush();
        Assert.Equal(3, vm.Tracks.Count);
        Assert.EndsWith("c.mp3", vm.Tracks[2].Path, StringComparison.Ordinal);

        // 一覧の空いた所へ先頭の曲を落とすと最後へ
        Track first = vm.Tracks[0];
        Drop(window, list, TrackData(first));
        TestWindow.Flush();
        Assert.Same(first, vm.Tracks[2]);

        var text = new DataTransfer();
        text.Add(DataTransferItem.CreateText("文字"));
        Drop(window, list, text);
        TestWindow.Flush();
        Assert.Equal(3, vm.Tracks.Count);
    });

    [Fact]
    public void 行をダブルクリックで再生_行の外では何もしない() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, false);
        using PlayerViewModel vm = setup.CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);

        view.PlayTrackAt(view);   // 行の外
        Assert.Null(vm.CurrentTrack);

        Point row = RowCenter(view, window, 1);
        DoubleClick(window, row);
        Assert.Same(vm.Tracks[1], vm.CurrentTrack);
    });

    [Fact]
    public void 行を押して少し動かしただけ_離したあとはドラッグを始めない() => Ui.Run(() =>
    {
        using PlayerViewModel vm = new PlayerTestSetup(false, false).CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        Point row = RowCenter(view, window, 0);

        window.Down(row.X, row.Y);
        Assert.Same(vm.Tracks[0], view.DragTrack);
        window.Move(row.X + 1, row.Y + 1);   // 閾値未満
        Assert.Same(vm.Tracks[0], view.DragTrack);
        window.Up(row.X + 1, row.Y + 1);
        Assert.Null(view.DragTrack);

        // 押していないときの移動は何もしない
        window.Move(row.X + 30, row.Y + 30);
        Assert.Null(view.DragTrack);
    });

    [Fact]
    public void 行を押して大きく動かすと並べ替えのドラッグを始める() => Ui.Run(() =>
    {
        using PlayerViewModel vm = new PlayerTestSetup(false, false).CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        Point row = RowCenter(view, window, 0);

        window.Down(row.X, row.Y);
        window.Move(row.X, row.Y + 20, RawInputModifiers.LeftMouseButton);
        Assert.Null(view.DragTrack);   // 始めたら覚えていた曲は片付ける
        window.Up(row.X, row.Y + 20);
    });

    // --- 窓の表示 ---

    [Fact]
    public void 取り込みの窓_同意しなければ開かない_開いていれば同じ窓_閉じたら次は新しく開く() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(true, false);
        using PlayerViewModel vm = setup.CreateViewModel();
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);

        setup.Player.Dialogs.ConfirmResult = false;
        view.YouTubeButton.Command?.Execute(null);
        view.YouTubeButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Null(view.YouTubeWindow);

        setup.Player.Dialogs.ConfirmResult = true;
        view.YouTubeButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        YouTubeImportWindow opened = view.YouTubeWindow!;
        Assert.NotNull(opened);
        Assert.Same(window.Window, opened.Owner);

        view.OpenYouTubeImport();
        Assert.Same(opened, view.YouTubeWindow);

        opened.Close();
        TestWindow.Flush();
        Assert.Null(view.YouTubeWindow);
    });

    [Fact]
    public void 部品がなければ窓は開かない_画面に置く前なら持ち主なしで開く() => Ui.Run(() =>
    {
        var none = new PlayerView(new PlayerTestSetup(false, false).CreateViewModel());
        none.OpenYouTubeImport();
        none.OpenStemSeparation();
        Assert.Null(none.YouTubeWindow);
        Assert.Null(none.StemWindow);

        var setup = new PlayerTestSetup(false, true);
        var alone = new PlayerView(setup.CreateViewModel());
        alone.OpenStemSeparation();
        Assert.NotNull(alone.StemWindow);
        Assert.Null(alone.StemWindow!.Owner);
        alone.StemWindow.Close();
    });

    [Fact]
    public void パート分離の窓_選んだ曲を分離する曲にし_開いていれば同じ窓() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, true);
        using PlayerViewModel vm = setup.CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);

        // 選んでいないときは再生中の曲
        vm.PlayTrack(vm.Tracks[0]);
        view.StemSeparationButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        StemSeparationWindow opened = view.StemWindow!;
        Assert.Equal(vm.Tracks[0].Path, vm.StemSeparation!.SourcePath);

        vm.SelectedTrack = vm.Tracks[1];
        view.OpenStemSeparation();
        Assert.Same(opened, view.StemWindow);
        Assert.Equal(vm.Tracks[1].Path, vm.StemSeparation.SourcePath);

        opened.Close();
        TestWindow.Flush();
        Assert.Null(view.StemWindow);
    });

    [Fact]
    public void パート分離の窓_閉じている間に分離が終わり開くを選ぶと窓を開く_曲は変えない() => Ui.Run(() =>
    {
        var setup = new PlayerTestSetup(false, true);
        setup.Stems!.InstallModel();
        setup.Stems.AddSong(SeparationFixture.Song, 300);
        using PlayerViewModel vm = setup.CreateViewModel(2);
        var view = new PlayerView(vm);
        using var window = new TestWindow(view, 1200, 800);
        vm.SelectedTrack = vm.Tracks[1];
        MusicSoftware.Player.Separation.StemSeparationViewModel separation = vm.StemSeparation!;

        // 窓を開いて分離を始め、窓を閉じる（窓が開いている間は尋ねない）
        view.OpenStemSeparation();
        Assert.True(separation.IsWindowOpen);
        view.StemWindow!.Close();
        TestWindow.Flush();
        Assert.False(separation.IsWindowOpen);
        Assert.Null(view.StemWindow);

        separation.SetSource(SeparationFixture.Song);
        Assert.True(separation.SeparateAsync().IsCompleted);
        TestWindow.Flush();

        Assert.Equal(1, setup.Player.Dialogs.ConfirmCount);
        Assert.NotNull(view.StemWindow);
        Assert.True(separation.IsWindowOpen);
        Assert.Equal(SeparationFixture.Song, separation.SourcePath);   // 選んでいる曲（Tracks[1]）に変えない

        // 開いていれば、もう一度呼んでも同じ窓
        StemSeparationWindow opened = view.StemWindow!;
        view.ShowStemWindow(separation);
        Assert.Same(opened, view.StemWindow);
        opened.Close();
        TestWindow.Flush();
    });

    /// <summary>ドラッグして入り、動かし、落とす（ヘッドレスは入ってからでないと落とせない）。</summary>
    private static void Drop(TestWindow window, Point at, IDataTransfer data)
    {
        window.Window.DragDrop(at, RawDragEventType.DragEnter, data, DragDropEffects.Copy | DragDropEffects.Move, RawInputModifiers.None);
        window.Window.DragDrop(at, RawDragEventType.DragOver, data, DragDropEffects.Copy | DragDropEffects.Move, RawInputModifiers.None);
        window.Window.DragDrop(at, RawDragEventType.Drop, data, DragDropEffects.Copy | DragDropEffects.Move, RawInputModifiers.None);
        TestWindow.Flush();
    }

    /// <summary>
    /// ダブルクリックする。ヘッドレスの2回押しは2回の間の時間で判定され、遅い CI では1回ずつに分かれることがあるため、
    /// 1回押して本物の押した情報を取り、その場所でダブルタップの知らせを出す（時間に左右されない）。
    /// </summary>
    private static void DoubleClick(TestWindow window, Point at)
    {
        PointerPressedEventArgs? pressed = null;
        void Capture(object? sender, PointerPressedEventArgs e) => pressed = e;
        window.Window.AddHandler(InputElement.PointerPressedEvent, Capture, global::Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        window.Down(at.X, at.Y);
        window.Up(at.X, at.Y);
        window.Window.RemoveHandler(InputElement.PointerPressedEvent, Capture);
        var source = (Interactive)pressed!.Source!;
        source.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, pressed));
        TestWindow.Flush();
    }

    private static Point RowCenter(PlayerView view, TestWindow window, int index)
    {
        Control row = view.TrackList.ContainerFromIndex(index)!;
        return row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window.Window)!.Value;
    }

    private static DataTransfer FileData(string name)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(FakeFile.Create(Path.Combine(Path.GetTempPath(), name))));
        return data;
    }

    private static DataTransfer TrackData(Track track)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(PlayerView.TrackFormat, track));
        return data;
    }
}

/// <summary>PC 上のファイル（Avalonia の中の作り方を使う。IStorageFile は自前で実装できないため）。</summary>
internal static class FakeFile
{
    public static IStorageItem Create(string path)
    {
        Type type = typeof(IStorageItem).Assembly.GetType("Avalonia.Platform.Storage.FileIO.BclStorageFile")!;
        return (IStorageItem)Activator.CreateInstance(type, new FileInfo(path))!;
    }
}
