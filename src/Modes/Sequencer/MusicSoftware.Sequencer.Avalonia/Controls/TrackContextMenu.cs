using Avalonia.Controls;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>トラックの右クリックメニューを開く（トラック一覧・チャンネルラック・ミキサーで共通。Issue #168）。</summary>
public static class TrackContextMenu
{
    /// <summary>最後に開いたメニュー（テストで中身を確かめる）</summary>
    internal static ContextMenu? LastMenu { get; private set; }

    /// <summary>メニューの項目を並べて、マウスの位置に開く。項目がなければ開かず false。</summary>
    /// <param name="target">メニューを出す部品</param>
    /// <param name="items">項目（<see cref="TrackMenu.Build"/> などで作ったもの）</param>
    public static bool Open(Control target, IReadOnlyList<PianoRollMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            return false;
        }

        var menu = new ContextMenu
        {
            ItemsSource = PianoRollControl.ToMenuItems(items),
            Placement = PlacementMode.Pointer,
        };
        LastMenu = menu;
        menu.Open(target);
        return true;
    }
}
