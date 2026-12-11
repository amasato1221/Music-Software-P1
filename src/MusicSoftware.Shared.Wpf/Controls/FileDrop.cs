using System.Windows;

namespace MusicSoftware.Shared.Wpf.Controls;

/// <summary>
/// 画面へのファイルのドラッグ＆ドロップを受け付ける（シーケンサー・サンプラー・オーディオ編集で共通に使う）。
/// ファイル以外（文字など）のドラッグは受け付けない。
/// </summary>
public static class FileDrop
{
    /// <summary>部品にドロップを受け付けさせ、落とされたファイルの場所を <paramref name="dropped"/> へ渡す。</summary>
    public static void Attach(UIElement element, Action<IReadOnlyList<string>> dropped)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(dropped);
        element.AllowDrop = true;
        element.DragOver += (_, e) =>
        {
            e.Effects = EffectsFor(e.Data);
            e.Handled = true;
        };
        element.Drop += (_, e) =>
        {
            IReadOnlyList<string> files = GetPaths(e.Data);
            if (files.Count > 0)
            {
                dropped(files);
            }

            e.Handled = true;
        };
    }

    /// <summary>ドラッグ中のデータから、受け付ける操作を決める（ファイルならコピー、それ以外は受け付けない）。</summary>
    public static DragDropEffects EffectsFor(IDataObject data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    /// <summary>ドラッグ中のデータから、ファイルの場所を取り出す（なければ空）。</summary>
    public static IReadOnlyList<string> GetPaths(IDataObject data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.GetData(DataFormats.FileDrop) as string[] ?? [];
    }
}
