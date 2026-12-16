using System.Globalization;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>音声トラックの打ち込み欄の表示（WPF 版と Mac 版で共通の文言と計算）。</summary>
public static class ClipHints
{
    /// <summary>左の欄に出す操作の説明</summary>
    public static IReadOnlyList<string> Lines { get; } = new[]
    {
        "ドラッグ：移動",
        "端：長さ",
        "角：フェード",
        "上端：音量",
        "Ctrl+T：分割",
        "Delete：削除",
    };

    /// <summary>クリップの名前の表示。音量が 0 dB でなければ「名前（+3.0 dB）」のように添える。</summary>
    public static string Label(string name, double gainDb) =>
        gainDb == 0 ? name : $"{name}（{gainDb.ToString("+0.0;-0.0", CultureInfo.InvariantCulture)} dB）";

    /// <summary>
    /// 曲のテンポに合わせているクリップの名前に「♩」の印を付ける（Issue #166。例「ドラム ♩」）。合わせていなければそのまま。
    /// </summary>
    /// <param name="clip">クリップ</param>
    /// <param name="name">表示する名前</param>
    public static string TempoMark(AudioClipRegion clip, string name)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return clip.IsTempoSynced ? $"{name} ♩" : name;
    }

    /// <summary>波形の高さの倍率（音量の倍率。枠からはみ出す分は描くときに切る）。</summary>
    public static double WaveScale(double gainDb) => AudioClipRegion.DbToLinear(gainDb);
}
