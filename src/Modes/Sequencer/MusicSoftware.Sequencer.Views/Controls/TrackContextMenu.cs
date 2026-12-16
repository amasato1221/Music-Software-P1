using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>トラックの右クリックメニューを開く（トラック一覧・チャンネルラック・ミキサーで共通。Issue #168）。</summary>
public static class TrackContextMenu
{
    /// <summary>メニューの項目を並べて、マウスの位置に開く。項目がなければ開かない。</summary>
    /// <param name="target">メニューを出す部品</param>
    /// <param name="items">項目（<see cref="TrackMenu.Build"/> などで作ったもの）</param>
    public static void Open(FrameworkElement target, IReadOnlyList<PianoRollMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            return;
        }

        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.MousePoint };
        foreach (object item in PianoRollControl.ToMenuItems(items))
        {
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }
}
