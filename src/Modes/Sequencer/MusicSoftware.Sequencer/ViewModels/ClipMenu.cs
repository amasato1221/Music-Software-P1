using System.Globalization;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// 音声クリップの右クリックメニュー（Issue #166）。曲のテンポに合わせる設定と元のテンポを選ぶ。
/// 項目の形はピアノロールのメニューと同じ <see cref="PianoRollMenuItem"/> を使う（WPF 版と Mac 版で同じ中身にする）。
/// </summary>
public static class ClipMenu
{
    /// <summary>「元のテンポを選ぶ」に出す値（BPM）</summary>
    public static IReadOnlyList<double> TempoChoices { get; } = new double[] { 60, 70, 80, 85, 90, 95, 100, 105, 110, 115, 120, 125, 128, 130, 140, 150, 160, 170, 174, 180 };

    /// <summary>今の設定に付ける印</summary>
    public const string CheckMark = "✓ ";

    /// <summary>
    /// メニューの項目を作る：曲のテンポに合わせる（元のテンポが分からなければ選べない。オンなら ✓）｜元のテンポの表示（選べない）・
    /// 自動で調べる・曲のテンポにする・2 倍・半分（範囲を超えるなら選べない）・選ぶ（今の値に ✓）。
    /// </summary>
    /// <param name="vm">シーケンサーの画面</param>
    /// <param name="clip">対象のクリップ</param>
    public static IReadOnlyList<PianoRollMenuItem> Build(SequencerViewModel vm, AudioClipRegion clip)
    {
        ArgumentNullException.ThrowIfNull(vm);
        ArgumentNullException.ThrowIfNull(clip);
        double? source = clip.SourceTempo;
        double songTempo = Math.Round(vm.Document.Project.BuildTempoMap().TempoAt(clip.StartTick), 2);
        var items = new List<PianoRollMenuItem>
        {
            Item((clip.IsTempoSynced ? CheckMark : string.Empty) + "曲のテンポに合わせる", () => vm.ToggleClipFollowTempo(clip), source is not null),
            PianoRollMenuItem.Separator,
            Item(source is double known ? $"元のテンポ：♩={Format(known)}" : "元のテンポ：分からない", null, false),
            Item("元のテンポを自動で調べる", () => vm.DetectClipTempo(clip), true),
            Item($"元のテンポを曲のテンポ（♩={Format(songTempo)}）にする", () => vm.SetClipTempo(clip, songTempo, clip.FollowTempo), true),
        };

        double? doubled = source * 2;
        double? halved = source / 2;
        items.Add(Item(doubled is double d ? $"元のテンポを 2 倍にする（♩={Format(d)}）" : "元のテンポを 2 倍にする", () => vm.SetClipTempo(clip, doubled, clip.FollowTempo), doubled <= AudioClipRegion.MaxSourceTempo));
        items.Add(Item(halved is double h ? $"元のテンポを半分にする（♩={Format(h)}）" : "元のテンポを半分にする", () => vm.SetClipTempo(clip, halved, clip.FollowTempo), halved >= AudioClipRegion.MinSourceTempo));
        items.Add(new PianoRollMenuItem(
            "元のテンポを選ぶ",
            null,
            null,
            TempoChoices.Select(t => Item((source == t ? CheckMark : string.Empty) + "♩=" + Format(t), () => vm.SetClipTempo(clip, t, clip.FollowTempo), true)).ToList()));
        return items;
    }

    private static string Format(double bpm) => bpm.ToString("0.##", CultureInfo.InvariantCulture);

    private static PianoRollMenuItem Item(string header, Action? click, bool enabled) =>
        new(header, null, click, Array.Empty<PianoRollMenuItem>(), enabled);
}
