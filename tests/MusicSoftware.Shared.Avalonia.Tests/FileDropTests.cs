using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using MusicSoftware.Shared.Avalonia.Input;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>画面へのファイルのドラッグ＆ドロップ（FileDrop）のテスト。</summary>
public class FileDropTests
{
    [Fact]
    public void ファイルのドラッグだけを受け付ける()
    {
        Assert.Equal(DragDropEffects.Copy, FileDrop.EffectsFor(FileData("a.wav")));
        Assert.Equal(DragDropEffects.None, FileDrop.EffectsFor(TextData()));
        Assert.Throws<ArgumentNullException>(() => FileDrop.EffectsFor(null!));
    }

    [Fact]
    public void ファイルの場所を取り出す()
    {
        Assert.Equal([Path.Combine(Path.GetTempPath(), "a.wav"), Path.Combine(Path.GetTempPath(), "b.msproj")], FileDrop.GetPaths(FileData("a.wav", "b.msproj")));
        Assert.Empty(FileDrop.GetPaths(TextData()));
        Assert.Throws<ArgumentNullException>(() => FileDrop.GetPaths(null!));
    }

    [Fact]
    public void 落としたファイルを渡し_ファイル以外は渡さない() => Ui.Run(() =>
    {
        var border = new Border { Background = global::Avalonia.Media.Brushes.Black };
        var dropped = new List<IReadOnlyList<string>>();
        FileDrop.Attach(border, dropped.Add);
        Assert.True(DragDrop.GetAllowDrop(border));
        using var window = new TestWindow(border);

        Assert.Equal(DragDropEffects.Copy, Drop(window, FileData("a.wav")));
        Assert.Equal(DragDropEffects.None, Drop(window, TextData()));

        Assert.Equal([Path.Combine(Path.GetTempPath(), "a.wav")], Assert.Single(dropped));
        Assert.Throws<ArgumentNullException>(() => FileDrop.Attach(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => FileDrop.Attach(border, null!));
    });

    [Fact]
    public void ファイル以外のドラッグは扱わずに同じ部品のほかの受け取り口へ回す() => Ui.Run(() =>
    {
        // アプリの中だけの形式（ほかのモードの一覧からのドラッグ）を受ける口を、FileDrop の後に同じ部品へつなぐ
        var border = new Border { Background = global::Avalonia.Media.Brushes.Black };
        var dropped = new List<IReadOnlyList<string>>();
        FileDrop.Attach(border, dropped.Add);
        int otherOver = 0;
        int otherDrop = 0;
        border.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            otherOver++;
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        });
        border.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            otherDrop++;
            e.Handled = true;
        });
        using var window = new TestWindow(border);

        // ファイル：FileDrop が扱い、ほかの口へは届かない
        Assert.Equal(DragDropEffects.Copy, Drop(window, FileData("a.wav")));
        Assert.Single(dropped);
        Assert.Equal((0, 0), (otherOver, otherDrop));

        // ファイル以外：FileDrop は扱わず、ほかの口が受け取る
        Assert.Equal(DragDropEffects.Copy, Drop(window, TextData()));
        Assert.Single(dropped);
        Assert.Equal((1, 1), (otherOver, otherDrop));
    });

    /// <summary>ドラッグして入り、動かし、落とす（ヘッドレスは入ってからでないと落とせない）。動かしたときに決めた操作を返す。</summary>
    private static DragDropEffects Drop(TestWindow window, IDataTransfer data)
    {
        var at = new Point(50, 50);
        DragDropEffects all = DragDropEffects.Copy | DragDropEffects.Move;
        DragDropEffects effects = DragDropEffects.Link;
        void Record(object? sender, DragEventArgs e) => effects = e.DragEffects;
        window.Window.AddHandler(DragDrop.DragOverEvent, Record, global::Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        window.Window.DragDrop(at, RawDragEventType.DragEnter, data, all, RawInputModifiers.None);
        window.Window.DragDrop(at, RawDragEventType.DragOver, data, all, RawInputModifiers.None);
        window.Window.DragDrop(at, RawDragEventType.Drop, data, all, RawInputModifiers.None);
        window.Window.RemoveHandler(DragDrop.DragOverEvent, Record);
        TestWindow.Flush();
        return effects;
    }

    private static DataTransfer FileData(params string[] names)
    {
        var data = new DataTransfer();
        foreach (string name in names)
        {
            data.Add(DataTransferItem.CreateFile(LocalFile(Path.Combine(Path.GetTempPath(), name))));
        }

        return data;
    }

    private static DataTransfer TextData()
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText("文字"));
        return data;
    }

    /// <summary>PC 上のファイル（Avalonia の中の作り方を使う。IStorageFile は自前で実装できないため）。</summary>
    private static IStorageItem LocalFile(string path)
    {
        Type type = typeof(IStorageItem).Assembly.GetType("Avalonia.Platform.Storage.FileIO.BclStorageFile")!;
        return (IStorageItem)Activator.CreateInstance(type, new FileInfo(path))!;
    }
}
