using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace MusicSoftware.Shared.Avalonia.Input;

/// <summary>
/// 画面へのファイルのドラッグ＆ドロップを受け付ける（シーケンサー・サンプラー・オーディオ編集で共通に使う）。
/// ファイル以外（文字など）のドラッグは受け付けない。
/// </summary>
public static class FileDrop
{
    /// <summary>部品にドロップを受け付けさせ、落とされたファイルの場所を <paramref name="dropped"/> へ渡す。</summary>
    public static void Attach(InputElement element, Action<IReadOnlyList<string>> dropped)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(dropped);
        DragDrop.SetAllowDrop(element, true);
        element.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = EffectsFor(e.DataTransfer);
            e.Handled = true;
        });
        element.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            IReadOnlyList<string> files = GetPaths(e.DataTransfer);
            if (files.Count > 0)
            {
                dropped(files);
            }

            e.Handled = true;
        });
    }

    /// <summary>ドラッグ中のデータから、受け付ける操作を決める（ファイルならコピー、それ以外は受け付けない）。</summary>
    public static DragDropEffects EffectsFor(IDataTransfer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    /// <summary>ドラッグ中のデータから、PC 上のファイルの場所を取り出す（なければ空）。</summary>
    public static IReadOnlyList<string> GetPaths(IDataTransfer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Contains(DataFormat.File) && data.TryGetFiles() is { } files
            ? files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray()
            : [];
    }
}
