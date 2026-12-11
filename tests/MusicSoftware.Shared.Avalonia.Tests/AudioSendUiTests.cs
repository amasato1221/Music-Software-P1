using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>モード間の音声の受け渡しの画面部品（AudioSendUi、Issue #114）。</summary>
public class AudioSendUiTests
{
    private sealed class ImportTarget : IAudioImportTarget
    {
        public List<IReadOnlyList<string>> Calls { get; } = new();

        public void ImportAudioFiles(IReadOnlyList<string> filePaths) => Calls.Add(filePaths);
    }

    private sealed class Status : IStatusReporter
    {
        public List<string> Messages { get; } = new();

        public void Report(string message) => Messages.Add(message);
    }

    private static readonly IReadOnlyList<AudioSendMenuItem> Items = new[]
    {
        new AudioSendMenuItem("プレイヤーで再生", new RelayCommand(() => { })),
        new AudioSendMenuItem("サンプラーのパッドへ", new RelayCommand(() => { }, () => false)),
    };

    // ── ドラッグを始めるか（複数条件網羅：左ボタン × ファイル × 動いた距離） ──

    [Theory]
    [InlineData(true, "a.wav", 4, 0, true)]    // 横に閾値ちょうど
    [InlineData(true, "a.wav", 0, -5, true)]   // 縦（負の向き）
    [InlineData(true, "a.wav", 3, 3, false)]   // どちらも閾値未満
    [InlineData(true, null, 10, 10, false)]    // ファイルなし
    [InlineData(true, "", 10, 10, false)]      // ファイルが空
    [InlineData(false, "a.wav", 10, 10, false)] // 左ボタンを離している
    public void ドラッグを始めるか(bool left, string? path, double dx, double dy, bool expected) =>
        Assert.Equal(expected, AudioSendUi.ShouldStartDrag(left, path, dx, dy, AudioSendUi.DragThreshold));

    // ── メニュー ──

    [Fact]
    public void メニューの項目は名前と処理をつなぐ() => Ui.Run(() =>
    {
        IReadOnlyList<MenuItem> items = AudioSendUi.CreateMenuItems(Items);
        Assert.Equal(new object[] { "プレイヤーで再生", "サンプラーのパッドへ" }, items.Select(i => i.Header!));
        Assert.Same(Items[1].Command, items[1].Command);
        Assert.Equal(2, ((IEnumerable<MenuItem>)AudioSendUi.CreateMenu(Items).ItemsSource!).Count());
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.CreateMenuItems(null!));
    });

    [Fact]
    public void メニューをボタンの下に開く() => Ui.Run(() =>
    {
        var button = new Button { Content = "送る ▾" };
        using var window = new TestWindow(button);
        ContextMenu menu = AudioSendUi.ShowSendMenu(button, Items);
        TestWindow.Flush();
        Assert.True(menu.IsOpen);
        Assert.Equal(PlacementMode.Bottom, menu.Placement);
        menu.Close();
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.ShowSendMenu(null!, Items));
    });

    // ── ドラッグのデータ ──

    [Fact]
    public void アプリの中のデータからファイルを取り出す() => Ui.Run(() =>
    {
        DataTransfer data = AudioSendUi.CreateDragData(new[] { "a.wav", "b.mp3" });
        Assert.True(AudioSendUi.HasPaths(data));
        Assert.Equal(new[] { "a.wav", "b.mp3" }, AudioSendUi.GetDroppedPaths(data));
    });

    [Fact]
    public void Finder_などのファイルからも取り出す() => Ui.Run(() =>
    {
        string path = Path.Combine(Path.GetTempPath(), "c.wav");
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(FakeFile.Create(path)));
        Assert.True(AudioSendUi.HasPaths(data));
        Assert.Equal(new[] { path }, AudioSendUi.GetDroppedPaths(data));
    });

    [Fact]
    public void ファイルでなければ取り出さない() => Ui.Run(() =>
    {
        var text = new DataTransfer();
        text.Add(DataTransferItem.CreateText("文字"));
        Assert.False(AudioSendUi.HasPaths(text));
        Assert.Null(AudioSendUi.GetDroppedPaths(text));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.HasPaths(null!));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.GetDroppedPaths(null!));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.CreateDragData(null!));
    });

    // ── ドロップの受け付け ──

    [Fact]
    public void 画面へ落とした音声を受け取り先へ渡す_音声でなければメッセージ_ファイルでなければ何もしない() => Ui.Run(() =>
    {
        var target = new ImportTarget();
        var status = new Status();
        var area = new Border { Background = global::Avalonia.Media.Brushes.Transparent, Width = 200, Height = 100 };
        AudioSendUi.AttachDropTarget(area, target, status);
        Assert.True(DragDrop.GetAllowDrop(area));
        DragDropEffects over = DragDropEffects.Link;
        area.AddHandler(DragDrop.DragOverEvent, (_, e) => over = e.DragEffects, handledEventsToo: true);
        using var window = new TestWindow(area);
        var at = new Point(50, 50);

        Drop(window, at, AudioSendUi.CreateDragData(new[] { "a.wav", "memo.txt" }));
        Assert.Equal(DragDropEffects.Copy, over);
        Assert.Equal(new[] { "a.wav" }, Assert.Single(target.Calls));

        Drop(window, at, AudioSendUi.CreateDragData(new[] { "memo.txt" }));
        Assert.Single(target.Calls);
        Assert.Equal(new[] { AudioFileDrop.NoAudioMessage }, status.Messages);

        var text = new DataTransfer();
        text.Add(DataTransferItem.CreateText("文字"));
        Drop(window, at, text);
        Assert.Equal(DragDropEffects.None, over);
        Assert.Single(target.Calls);
        Assert.Single(status.Messages);
    });

    [Fact]
    public void ドロップの受け付け_引数の確認() => Ui.Run(() =>
    {
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDropTarget(null!, new ImportTarget(), new Status()));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDropTarget(new Border(), null!, new Status()));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDropTarget(new Border(), new ImportTarget(), null!));
    });

    // ── 一覧からのドラッグ ──

    [Fact]
    public void 一覧の行を押して大きく動かすとファイルを運ぶ_少しなら運ばない_行の外や運べない項目は運ばない() => Ui.Run(() =>
    {
        var started = new List<IReadOnlyList<string>?>();
        var original = AudioSendUi.StartDrag;
        AudioSendUi.StartDrag = (_, data, effects) =>
        {
            Assert.Equal(DragDropEffects.Copy, effects);
            started.Add(AudioSendUi.GetDroppedPaths(data));
            return Task.FromResult(DragDropEffects.Copy);
        };
        try
        {
            // 一覧の DataContext（画面の ViewModel）は行の項目ではないので、行の外を押したときに運ばない
            var list = new ListBox { ItemsSource = new[] { "a.wav", "プリセット" }, Width = 200, Height = 150, DataContext = "画面" };
            AudioSendUi.AttachDragSource(list, item => item as string == "a.wav" ? "C:/a.wav" : null);
            using var window = new TestWindow(list);
            Point row0 = RowCenter(list, window, 0);
            Point row1 = RowCenter(list, window, 1);

            // 少し動かしただけ → 運ばない。離したあとに動かしても運ばない
            window.Down(row0.X, row0.Y);
            window.Move(row0.X + 1, row0.Y + 1, RawInputModifiers.LeftMouseButton);
            window.Up(row0.X + 1, row0.Y + 1);
            window.Move(row0.X + 30, row0.Y + 30, RawInputModifiers.None);
            Assert.Empty(started);

            // 大きく動かす → 運ぶ（続けて動かしても1回だけ）
            window.Down(row0.X, row0.Y);
            window.Move(row0.X, row0.Y + 20, RawInputModifiers.LeftMouseButton);
            window.Move(row0.X, row0.Y + 40, RawInputModifiers.LeftMouseButton);
            window.Up(row0.X, row0.Y + 40);
            Assert.Equal(new[] { "C:/a.wav" }, Assert.Single(started));

            // 運べない項目（null を返す）→ 運ばない
            window.Down(row1.X, row1.Y);
            window.Move(row1.X, row1.Y + 20, RawInputModifiers.LeftMouseButton);
            window.Up(row1.X, row1.Y + 20);

            // 行の外（一覧の空いた所）→ 運ばない
            window.Down(100, 140);
            window.Move(100, 120, RawInputModifiers.LeftMouseButton);
            window.Up(100, 120);

            // 画面の DataContext がないときの行の外 → 運ばない
            list.DataContext = null;
            window.Down(100, 140);
            window.Move(100, 120, RawInputModifiers.LeftMouseButton);
            window.Up(100, 120);
            Assert.Single(started);
        }
        finally
        {
            AudioSendUi.StartDrag = original;
        }
    });

    [Fact]
    public void 一覧からのドラッグ_引数の確認() => Ui.Run(() =>
    {
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDragSource(null!, _ => null));
        Assert.Throws<ArgumentNullException>(() => AudioSendUi.AttachDragSource(new ListBox(), null!));
    });

    /// <summary>ドラッグして入り、動かし、落とす（ヘッドレスは入ってからでないと落とせない）。</summary>
    private static void Drop(TestWindow window, Point at, IDataTransfer data)
    {
        window.Window.DragDrop(at, RawDragEventType.DragEnter, data, DragDropEffects.Copy, RawInputModifiers.None);
        window.Window.DragDrop(at, RawDragEventType.DragOver, data, DragDropEffects.Copy, RawInputModifiers.None);
        window.Window.DragDrop(at, RawDragEventType.Drop, data, DragDropEffects.Copy, RawInputModifiers.None);
        TestWindow.Flush();
    }

    private static Point RowCenter(ListBox list, TestWindow window, int index)
    {
        Control row = list.ContainerFromIndex(index)!;
        return row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window.Window)!.Value;
    }

    /// <summary>PC 上のファイル（Avalonia の中の作り方を使う。IStorageFile は自前で実装できないため）。</summary>
    private static class FakeFile
    {
        public static IStorageItem Create(string path)
        {
            Type type = typeof(IStorageItem).Assembly.GetType("Avalonia.Platform.Storage.FileIO.BclStorageFile")!;
            return (IStorageItem)Activator.CreateInstance(type, new FileInfo(path))!;
        }
    }
}
