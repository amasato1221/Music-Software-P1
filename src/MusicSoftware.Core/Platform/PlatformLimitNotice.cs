namespace MusicSoftware.Core.Platform;

/// <summary>
/// Mac 版で使えない機能の説明文（Issue #124）。
/// 画面から項目を消さずに灰色で出し、理由と代わりの方法をツールチップや注記で伝えるときに使う。
/// </summary>
public static class PlatformLimitNotice
{
    /// <summary>VST3 プラグイン（エフェクト・楽器）が使えない理由と代わりの方法</summary>
    public const string Vst3 = "Mac 版では VST3 プラグインを使えません。内蔵のエフェクト・アンプ・シンセを使ってください。";

    /// <summary>メニューに押せない項目として出すときの見出し</summary>
    public const string Vst3MenuHeader = "VST3 プラグイン（Mac 版では使えません）";

    /// <summary>短い注記（灰色の欄の横に出す）</summary>
    public const string ShortNote = "（Mac 版では使えません）";

    /// <summary>シーケンサーの書き出しで MP3 が選べない理由と代わりの方法</summary>
    public const string Mp3Export = "MP3 は Mac 版では使えません。WAV か AIFF を選んでください。";

    /// <summary>録音の「MP3 に変換」が押せない理由と代わりの方法</summary>
    public const string Mp3Convert = "Mac 版では MP3 に変換できません。WAV のまま使ってください。";

    /// <summary>
    /// 使えないときだけ理由を返す（使えるときは null。ツールチップを出さないため）。
    /// </summary>
    /// <param name="isAvailable">その機能が使えるか</param>
    /// <param name="reason">使えないときに出す理由</param>
    public static string? ReasonIfUnavailable(bool isAvailable, string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return isAvailable ? null : reason;
    }
}
