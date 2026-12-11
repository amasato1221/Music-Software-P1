using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>ピアノロールに、選んでいないトラックのノートを薄く重ねて表示する範囲。</summary>
public enum GhostTrackMode
{
    /// <summary>ドラム（ステップ入力の行・ドラム指定のトラック）以外を重ねる。ドラムはチャンネルラックで見る</summary>
    ExceptDrums,

    /// <summary>すべてのトラックを重ねる（以前の表示）</summary>
    All,

    /// <summary>重ねない（選んだトラックだけ）</summary>
    None,
}

/// <summary>ピアノロールに薄く重ねるトラックの判定（Windows 版・Mac 版の画面で共通に使う）。</summary>
public static class GhostTracks
{
    /// <summary>選べる表示（値と画面の名前）</summary>
    public static IReadOnlyList<KeyValuePair<GhostTrackMode, string>> Choices { get; } = new[]
    {
        new KeyValuePair<GhostTrackMode, string>(GhostTrackMode.ExceptDrums, "ドラム以外"),
        new KeyValuePair<GhostTrackMode, string>(GhostTrackMode.All, "すべて"),
        new KeyValuePair<GhostTrackMode, string>(GhostTrackMode.None, "なし"),
    };

    /// <summary>ドラムのトラックか（ステップ入力の行、またはドラム指定）。</summary>
    public static bool IsDrumTrack(SequencerTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return track.StepNote is not null || track.IsDrum;
    }

    /// <summary>
    /// そのトラックのノートを薄く重ねるか。選択中のトラック自身は通常の色で描くので false。
    /// </summary>
    /// <param name="track">判定するトラック</param>
    /// <param name="selected">選択中のトラック（なければ null）</param>
    /// <param name="mode">表示の範囲</param>
    public static bool ShouldShow(SequencerTrack track, SequencerTrack? selected, GhostTrackMode mode)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (ReferenceEquals(track, selected))
        {
            return false;
        }

        return mode switch
        {
            GhostTrackMode.All => true,
            GhostTrackMode.ExceptDrums => !IsDrumTrack(track),
            _ => false,
        };
    }

    /// <summary>設定の文字列から読む（不明・空なら「ドラム以外」）。</summary>
    public static GhostTrackMode Parse(string? text) =>
        Enum.TryParse(text, out GhostTrackMode mode) && Enum.IsDefined(mode) ? mode : GhostTrackMode.ExceptDrums;
}
