using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// モード間の音声の受け渡し（Issue #114）の画面側の共通部品（Avalonia 版）。
/// 「送る ▾」メニューの表示、一覧からのファイルのドラッグ、画面へのドロップの受け付けをまとめる。
/// </summary>
public static class AudioSendUi
{
    /// <summary>アプリの中の一覧からドラッグするときのデータの形（ファイルの場所の配列）</summary>
    public static readonly DataFormat<string[]> AudioFilesFormat = DataFormat.CreateInProcessFormat<string[]>(AudioFileDrop.DataFormatName);

    /// <summary>ドラッグを始めるまでに動かす距離（ピクセル。Windows の標準と同じ 4）</summary>
    public const double DragThreshold = 4;

    /// <summary>ドラッグを始める処理（テストで差し替える）</summary>
    internal static Func<PointerPressedEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>> StartDrag { get; set; } = DragDrop.DoDragDropAsync;

    /// <summary>「送る ▾」メニューをボタンの下に開く。</summary>
    public static ContextMenu ShowSendMenu(Control placementTarget, IReadOnlyList<AudioSendMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(placementTarget);
        ContextMenu menu = CreateMenu(items);
        menu.Placement = PlacementMode.Bottom;
        menu.Open(placementTarget);
        return menu;
    }

    /// <summary>「送る ▾」メニューを作る（項目ごとに選んだときの処理をつなぐ）。</summary>
    public static ContextMenu CreateMenu(IReadOnlyList<AudioSendMenuItem> items) => new() { ItemsSource = CreateMenuItems(items) };

    /// <summary>メニューの項目を作る（右クリックメニューの「送る」の下などに入れる）。</summary>
    public static IReadOnlyList<MenuItem> CreateMenuItems(IReadOnlyList<AudioSendMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.Select(i => new MenuItem { Header = i.Label, Command = i.Command }).ToArray();
    }

    /// <summary>ドラッグで運ぶデータを作る（アプリの中の形）。</summary>
    public static DataTransfer CreateDragData(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(AudioFilesFormat, paths.ToArray()));
        return data;
    }

    /// <summary>ドラッグ中のデータを運べるか（アプリの中の一覧、または Finder などのファイル）。</summary>
    public static bool HasPaths(IDataTransfer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Contains(AudioFilesFormat) || data.Contains(DataFormat.File);
    }

    /// <summary>ドラッグ中のデータからファイルの場所を取り出す（ファイルがなければ null）。</summary>
    public static IReadOnlyList<string>? GetDroppedPaths(IDataTransfer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.TryGetValue(AudioFilesFormat) is { } inApp)
        {
            return inApp;
        }

        return data.TryGetFiles() is { } files
            ? files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray()
            : null;
    }

    /// <summary>
    /// 画面全体で音声ファイルのドロップを受け付ける。落とされた音声ファイルは <paramref name="target"/> へ渡す。
    /// </summary>
    public static void AttachDropTarget(Control element, IAudioImportTarget target, IStatusReporter status)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(status);
        DragDrop.SetAllowDrop(element, true);
        element.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = HasPaths(e.DataTransfer) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        });
        element.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (GetDroppedPaths(e.DataTransfer) is { } paths)
            {
                AudioFileDrop.Deliver(target, paths, status);
                e.Handled = true;
            }
        });
    }

    /// <summary>
    /// 一覧の項目をドラッグしてファイルとして運べるようにする。<paramref name="pathOf"/> は項目からファイルの場所を返す（運べなければ null）。
    /// </summary>
    public static void AttachDragSource(Control list, Func<object, string?> pathOf)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(pathOf);
        Point start = default;
        string? path = null;
        PointerPressedEventArgs? press = null;
        list.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            start = e.GetPosition(list);
            path = (e.Source as StyledElement)?.DataContext is { } item && item != list.DataContext ? pathOf(item) : null;
            press = e;
        }, RoutingStrategies.Tunnel);
        list.AddHandler(InputElement.PointerReleasedEvent, (_, _) =>
        {
            path = null;
            press = null;
        }, RoutingStrategies.Tunnel);
        list.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            Point now = e.GetPosition(list);
            bool leftPressed = e.GetCurrentPoint(list).Properties.IsLeftButtonPressed;
            if (press is null || !ShouldStartDrag(leftPressed, path, now.X - start.X, now.Y - start.Y, DragThreshold))
            {
                return;
            }

            PointerPressedEventArgs pressed = press;
            string dragged = path!;
            path = null;
            press = null;
            _ = StartDrag(pressed, CreateDragData(new[] { dragged }), DragDropEffects.Copy);
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// ドラッグを始めるか。左ボタンを押したまま、運べるファイルの上で押して、決まった距離より動いたとき。
    /// </summary>
    public static bool ShouldStartDrag(bool leftPressed, string? path, double dx, double dy, double threshold) =>
        leftPressed && !string.IsNullOrEmpty(path) && (Math.Abs(dx) >= threshold || Math.Abs(dy) >= threshold);
}
