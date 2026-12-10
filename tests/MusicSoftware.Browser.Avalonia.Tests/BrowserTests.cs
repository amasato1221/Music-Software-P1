using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using MusicSoftware.Browser.Avalonia;
using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Library;
using MusicSoftware.Browser.Preview;
using MusicSoftware.Browser.Tests.Fakes;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Avalonia.Tests;

/// <summary>一覧の列の決まり。</summary>
public sealed class BrowserColumnsTests
{
    // 判定条件：細い表示か（真なら3列、偽なら7列）
    [Theory]
    [InlineData(false, new[] { "★", "名前", "種類", "長さ", "BPM", "タグ", "場所" })]
    [InlineData(true, new[] { "★", "名前", "タグ" })]
    public void 細い表示では列を減らす(bool compact, string[] expected) =>
        Assert.Equal(expected, BrowserColumns.Visible(compact).Select(c => c.Header));

    [Fact]
    public void 列の見出しはロジック側の決まりと同じ() =>
        Assert.Equal(BrowserPanelLayout.AllColumns, BrowserColumns.All.Select(c => c.Header));

    [Fact]
    public void 見出しと行は同じ列幅_名前_タグ_場所は割合で分ける() => Ui.Run(() =>
    {
        IReadOnlyList<BrowserColumns.Column> columns = BrowserColumns.Visible(false);
        Grid header = BrowserColumns.CreateHeader(columns, Brushes.Gray);
        Assert.Equal(columns.Select(c => c.Width), header.ColumnDefinitions.Select(d => d.Width));
        Assert.Equal(columns.Select(c => c.Header), header.Children.OfType<TextBlock>().Select(t => t.Text));
        Assert.Equal(new[] { "名前", "タグ", "場所" }, columns.Where(c => c.Width.IsStar).Select(c => c.Header));

        // 行は各列の値をバインドする
        var library = new AssetLibrary(new AssetLibraryData());
        var item = new AssetItemViewModel(new AssetItem("k", AssetKind.OneShot, "kick", "内蔵ドラム", "/k.wav", TimeSpan.FromSeconds(0.5), 120, ["ドラム"], null), library);
        var row = (Grid)BrowserColumns.CreateRowTemplate(columns).Build(item)!;
        row.DataContext = item;
        using var window = new TestWindow(row, 800, 30);
        Assert.Equal(new[] { "", "kick", item.KindText, "0:00.5", "120", "ドラム", "内蔵ドラム" },
            row.Children.OfType<TextBlock>().Select(t => t.Text));
    });
}

/// <summary>素材ブラウザの画面（ヘッドレスで表示して操作する）。</summary>
public sealed class BrowserViewTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeServices _fakes = new();
    private readonly FakeInfoReader _reader = new();
    private readonly FakeOpener _opener = new();

    public BrowserViewTests()
    {
        _dir.File("rec/kick.wav");
        _dir.File("rec/groove loop.wav");
        _reader.Durations["kick.wav"] = TimeSpan.FromSeconds(0.4);
        _reader.Durations["groove loop.wav"] = TimeSpan.FromSeconds(4);
    }

    public void Dispose() => _dir.Dispose();

    private BrowserViewModel CreateViewModel(Func<Func<AudioCatalog>, Task<AudioCatalog>>? run = null)
    {
        var router = new AssetLoadRouter(_fakes.Navigator);
        var vm = new BrowserViewModel(new BrowserServices
        {
            Router = router,
            Library = new AssetLibrary(new AssetLibraryStore(Path.Combine(_dir.Path, "store"))),
            Builder = new AudioCatalogBuilder(_reader),
            Previewer = new AssetPreviewer(_fakes.AudioOutput, _fakes.Instruments, _opener),
            BuiltInFolders = [new AssetFolder("録音", Path.Combine(_dir.Path, "rec"), true)],
            Dialogs = _fakes.Dialogs,
            Status = _fakes.Status,
            Logger = _fakes.Logger,
            RunInBackground = run ?? (work => Task.FromResult(work())),
        });
        if (run is null)
        {
            vm.ActivateAsync().GetAwaiter().GetResult();
        }

        return vm;
    }

    /// <summary>
    /// 幅で列と入力欄を切り替える。境界値（559/560）、まだ測っていない幅（NaN）、
    /// 同じ表示のままなら作り直さないことを確かめる。
    /// </summary>
    [Fact]
    public void 幅で列と入力欄を切り替え_同じ表示なら作り直さない() => Ui.Run(() =>
    {
        var view = new BrowserView { DataContext = CreateViewModel() };
        Assert.False(view.IsCompact);   // 測る前は今までの表示
        Assert.Equal(7, view.VisibleColumns.Count);

        view.ApplyWidth(559);
        Assert.True(view.IsCompact);
        Assert.Equal(new[] { "★", "名前", "タグ" }, view.VisibleColumns);
        Assert.Equal(BrowserPanelLayout.SearchBoxWidth(true), view.SearchBox.Width);
        Assert.Equal(BrowserPanelLayout.TagBoxWidth(true), view.TagBox.Width);
        object? header = view.HeaderHost.Content;

        view.ApplyWidth(300);   // 細いまま → 作り直さない
        Assert.Same(header, view.HeaderHost.Content);

        view.ApplyWidth(560);
        Assert.False(view.IsCompact);
        Assert.Equal(7, view.VisibleColumns.Count);
        Assert.Equal(BrowserPanelLayout.SearchBoxWidth(false), view.SearchBox.Width);
    });

    [Fact]
    public void 表示した幅に合わせて切り替わる() => Ui.Run(() =>
    {
        var narrow = new BrowserView { DataContext = CreateViewModel() };
        using (var window = new TestWindow(narrow, 400, 700))
        {
            window.Render();
            Assert.True(narrow.IsCompact);
            Assert.Equal(2, narrow.ItemList.ItemCount);
        }

        var wide = new BrowserView { DataContext = CreateViewModel() };
        using (var window = new TestWindow(wide, 1000, 700))
        {
            window.Render();
            Assert.False(wide.IsCompact);
        }
    });

    /// <summary>
    /// 試聴：ViewModel がない／選んでいない（試聴できない）／選んでいる、の3通り。
    /// ダブルクリックとスペースキーでも試聴する。
    /// </summary>
    [Fact]
    public void 選んだ素材を試聴する_試聴できないときは何もしない() => Ui.Run(() =>
    {
        new BrowserView().PreviewSelected();   // ViewModel なし

        BrowserViewModel vm = CreateViewModel();
        var view = new BrowserView { DataContext = vm };
        using var window = new TestWindow(view, 1000, 700);
        view.PreviewSelected();   // 選んでいない
        Assert.Empty(_opener.Owners);
        Assert.True(view.NoSelectionHint.IsVisible);

        vm.SelectedItem = vm.Items[0];
        TestWindow.Flush();
        Assert.False(view.NoSelectionHint.IsVisible);
        view.PreviewSelected();
        Assert.Single(_opener.Owners);

        // 行をダブルクリック
        Control row = view.ItemList.ContainerFromIndex(1)!;
        Point center = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window.Window)!.Value;
        DoubleClick(window, center);
        Assert.Same(vm.Items[1], vm.SelectedItem);
        Assert.Equal(2, _opener.Owners.Count);

        // 一覧でスペースキー
        view.ItemList.Focus();
        global::Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window.Window, Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        TestWindow.Flush();
        Assert.Equal(3, _opener.Owners.Count);
    });

    [Fact]
    public void タグ欄でEnterを押すとタグを保存する() => Ui.Run(() =>
    {
        BrowserViewModel vm = CreateViewModel();
        var view = new BrowserView { DataContext = vm };
        using var window = new TestWindow(view, 1000, 700);
        vm.SelectedItem = vm.Items.Single(i => i.Name == "kick");
        vm.EditTagsText = "夜, 太い";
        view.TagBox.Focus();
        global::Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window.Window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        TestWindow.Flush();
        Assert.Contains("夜", vm.SelectedItem!.Tags);
        Assert.Contains("太い", vm.SelectedItem.Tags);
    });

    [Fact]
    public void 調べている間だけ表示を出す() => Ui.Run(() =>
    {
        var gate = new TaskCompletionSource<AudioCatalog>();
        BrowserViewModel vm = CreateViewModel(_ => gate.Task);
        var view = new BrowserView { DataContext = vm };
        using var window = new TestWindow(view, 1000, 700);
        Assert.False(view.ScanningText.IsVisible);

        Task scan = vm.RescanAsync();
        TestWindow.Flush();
        Assert.True(vm.IsScanning);
        Assert.True(view.ScanningText.IsVisible);

        gate.SetResult(new AudioCatalogBuilder(_reader).Build([], new Dictionary<string, CachedDuration>()));
        TestWindow.Flush();
        Assert.True(scan.IsCompleted);
        Assert.False(view.ScanningText.IsVisible);
    });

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

    [Fact]
    public void 作成元はモードと画面をそろえる() => Ui.Run(() =>
    {
        var router = new AssetLoadRouter(_fakes.Navigator);
        var factory = new BrowserModeViewFactory(_fakes.CreateContext(), router);
        Control view = factory.CreateView();
        Assert.IsType<BrowserView>(view);
        Assert.Same(factory.Module.ViewModel, view.DataContext);
        Assert.Throws<ArgumentNullException>(() => new BrowserModeViewFactory(null!, router));
        factory.Module.Dispose();
    });
}
