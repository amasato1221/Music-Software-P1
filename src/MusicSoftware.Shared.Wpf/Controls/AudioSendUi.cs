using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// モード間の音声の受け渡し（Issue #114）の画面側の共通部品（WPF）。
/// 「送る ▾」メニューの表示、一覧からのファイルのドラッグ、画面へのドロップの受け付けをまとめる。
/// </summary>
public static class AudioSendUi
{
    /// <summary>ドラッグを始める処理（テストで差し替える）</summary>
    internal static Func<DependencyObject, DataObject, DragDropEffects, DragDropEffects> StartDrag { get; set; } = DragDrop.DoDragDrop;

    /// <summary>「送る ▾」メニューをボタンの下に開く。</summary>
    public static ContextMenu ShowSendMenu(FrameworkElement placementTarget, IReadOnlyList<AudioSendMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(placementTarget);
        ContextMenu menu = CreateMenu(items);
        menu.PlacementTarget = placementTarget;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
        return menu;
    }

    /// <summary>「送る ▾」メニューを作る（項目ごとに選んだときの処理をつなぐ）。</summary>
    public static ContextMenu CreateMenu(IReadOnlyList<AudioSendMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var menu = new ContextMenu();
        foreach (MenuItem item in CreateMenuItems(items))
        {
            menu.Items.Add(item);
        }

        return menu;
    }

    /// <summary>メニューの項目を作る（右クリックメニューの「送る」の下などに入れる）。</summary>
    public static IReadOnlyList<MenuItem> CreateMenuItems(IReadOnlyList<AudioSendMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.Select(i => new MenuItem { Header = i.Label, Command = i.Command }).ToArray();
    }

    /// <summary>ドラッグで運ぶデータを作る（エクスプローラーと同じファイルの形と、アプリの中の形の両方を入れる）。</summary>
    public static DataObject CreateDragData(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        string[] files = paths.ToArray();
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, files);
        data.SetData(AudioFileDrop.DataFormatName, files);
        return data;
    }

    /// <summary>ドラッグ中のデータからファイルの場所を取り出す（ファイルがなければ null）。</summary>
    public static IReadOnlyList<string>? GetDroppedPaths(IDataObject data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.GetDataPresent(AudioFileDrop.DataFormatName) && data.GetData(AudioFileDrop.DataFormatName) is string[] inApp)
        {
            return inApp;
        }

        return data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files ? files : null;
    }

    /// <summary>
    /// 画面全体で音声ファイルのドロップを受け付ける。落とされた音声ファイルは <paramref name="target"/> へ渡す。
    /// </summary>
    public static void AttachDropTarget(UIElement element, IAudioImportTarget target, IStatusReporter status)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(status);
        element.AllowDrop = true;
        element.DragOver += (_, e) =>
        {
            e.Effects = EffectsFor(e.Data);
            e.Handled = true;
        };
        element.Drop += (_, e) => e.Handled = HandleDrop(e.Data, target, status);
    }

    /// <summary>ドラッグ中のデータで受け付ける操作（ファイルならコピー、それ以外は受け付けない）。</summary>
    internal static DragDropEffects EffectsFor(IDataObject data) =>
        GetDroppedPaths(data) is null ? DragDropEffects.None : DragDropEffects.Copy;

    /// <summary>落とされたデータを受け取り先へ渡す。ファイルがあれば（音声でなくても）扱ったとして true。</summary>
    internal static bool HandleDrop(IDataObject data, IAudioImportTarget target, IStatusReporter status)
    {
        if (GetDroppedPaths(data) is not { } paths)
        {
            return false;
        }

        AudioFileDrop.Deliver(target, paths, status);
        return true;
    }

    /// <summary>
    /// 一覧の項目をドラッグしてファイルとして運べるようにする。<paramref name="pathOf"/> は項目からファイルの場所を返す（運べなければ null）。
    /// </summary>
    public static void AttachDragSource(ItemsControl list, Func<object, string?> pathOf)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(pathOf);
        Point start = default;
        string? path = null;
        list.PreviewMouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(list);
            path = PathAt(list, e.OriginalSource as DependencyObject, pathOf);
        };
        list.PreviewMouseLeftButtonUp += (_, _) => path = null;
        list.PreviewMouseMove += (_, e) =>
        {
            Vector moved = e.GetPosition(list) - start;
            if (!ShouldStartDrag(e.LeftButton == MouseButtonState.Pressed, path, moved.X, moved.Y,
                    SystemParameters.MinimumHorizontalDragDistance, SystemParameters.MinimumVerticalDragDistance))
            {
                return;
            }

            string dragged = path!;
            path = null;
            StartDrag(list, CreateDragData(new[] { dragged }), DragDropEffects.Copy);
        };
    }

    /// <summary>
    /// ドラッグを始めるか。左ボタンを押したまま、運べるファイルの上で押して、決まった距離より動いたとき。
    /// </summary>
    public static bool ShouldStartDrag(bool leftPressed, string? path, double dx, double dy, double minX, double minY) =>
        leftPressed && !string.IsNullOrEmpty(path) && (Math.Abs(dx) >= minX || Math.Abs(dy) >= minY);

    /// <summary>押した部品の行から運ぶファイルを決める（行の外・運べない項目なら null）。</summary>
    internal static string? PathAt(ItemsControl list, DependencyObject? source, Func<object, string?> pathOf) =>
        FindItem(list, source) is { } item ? pathOf(item) : null;

    /// <summary>押した部品から、その行の項目を探す（行の外なら null）。</summary>
    private static object? FindItem(ItemsControl list, DependencyObject? source)
    {
        if (source is null || ItemsControl.ContainerFromElement(list, source) is not { } container)
        {
            return null;
        }

        object item = list.ItemContainerGenerator.ItemFromContainer(container);
        return item == DependencyProperty.UnsetValue ? null : item;
    }
}
