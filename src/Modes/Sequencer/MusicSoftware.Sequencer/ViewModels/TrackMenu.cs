using MusicSoftware.Core.Theme;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// トラックの右クリックメニュー（Issue #168）。トラック一覧・チャンネルラック・ミキサーで同じ並びにする。
/// 項目の形はピアノロールのメニューと同じ <see cref="PianoRollMenuItem"/> を使う（WPF 版と Mac 版で同じ中身にし、単体テストもできるように分けている）。
/// </summary>
public static class TrackMenu
{
    /// <summary>色の名前（<see cref="TrackColors"/> と同じ順）</summary>
    public static IReadOnlyList<string> ColorNames { get; } = new[]
    {
        "シアン", "マゼンタ", "琥珀", "黄緑", "すみれ", "さんご", "青緑", "黄", "空", "ばら", "緑", "橙",
    };

    /// <summary>色を選ばない（並び順の色に戻す）項目の名前</summary>
    public const string AutoColorName = "自動（並び順の色）";

    /// <summary>
    /// メニューの項目を作る：（ピアノロールで開く →）名前を変える・複製 → 上へ移動・下へ移動・色 → 設定…・削除。
    /// 端のトラックでは動かせない向きを、最後の1つでは削除を、上限では複製を選べなくする。今の色には「✓」を付ける。
    /// </summary>
    /// <param name="vm">シーケンサーの画面</param>
    /// <param name="track">対象のトラック</param>
    /// <param name="openInPianoRoll">「ピアノロールで開く」を先頭に出すか（チャンネルラック用）</param>
    public static IReadOnlyList<PianoRollMenuItem> Build(SequencerViewModel vm, TrackViewModel track, bool openInPianoRoll = false)
    {
        ArgumentNullException.ThrowIfNull(vm);
        ArgumentNullException.ThrowIfNull(track);
        var items = new List<PianoRollMenuItem>();
        if (openInPianoRoll)
        {
            items.Add(Item("ピアノロールで開く", null, () => vm.OpenInPianoRoll(track), true));
            items.Add(PianoRollMenuItem.Separator);
        }

        int count = vm.Document.Project.Tracks.Count;
        items.Add(Item("名前を変える", "F2", () => vm.BeginRenameTrack(track), true));
        items.Add(Item("複製", null, () => vm.DuplicateTrack(track), count < Model.SequencerProject.MaxTracks));
        items.Add(PianoRollMenuItem.Separator);
        items.Add(Item("上へ移動", null, () => vm.MoveTrack(track, -1), vm.CanMoveTrack(track, -1)));
        items.Add(Item("下へ移動", null, () => vm.MoveTrack(track, 1), vm.CanMoveTrack(track, 1)));
        items.Add(new PianoRollMenuItem("色", null, null, ColorItems(vm, track)));
        items.Add(PianoRollMenuItem.Separator);
        items.Add(Item("設定…", null, () => vm.RequestTrackSettings(track), true));
        items.Add(Item("削除", null, () => vm.RemoveTrack(track), count > 1));
        return items;
    }

    private static List<PianoRollMenuItem> ColorItems(SequencerViewModel vm, TrackViewModel track)
    {
        int? current = track.Model.Color;
        var items = new List<PianoRollMenuItem>
        {
            Item(Check(current is null) + AutoColorName, null, () => vm.SetTrackColor(track, null), true),
            PianoRollMenuItem.Separator,
        };
        for (int i = 0; i < TrackColors.Count; i++)
        {
            int color = i;
            items.Add(Item(Check(current == color) + ColorNames[color], null, () => vm.SetTrackColor(track, color), true));
        }

        return items;
    }

    private static string Check(bool on) => on ? "✓ " : "　 ";

    private static PianoRollMenuItem Item(string header, string? gesture, Action click, bool enabled) =>
        new(header, gesture, click, Array.Empty<PianoRollMenuItem>(), enabled);
}
