namespace MusicSoftware.Core.Changelog;

/// <summary>更新履歴の1バージョン分。</summary>
/// <param name="Version">バージョン（例 "0.2.0"）</param>
/// <param name="Date">公開日（例 "2026-12-10"。書いていなければ null）</param>
/// <param name="Body">画面に出す本文（箇条書きの記号は「・」に、小見出しは【】に置き換え済み）</param>
public sealed record ChangelogEntry(string Version, string? Date, string Body)
{
    /// <summary>見出しの表示（例 "バージョン 0.2.0（2026-12-10）"）</summary>
    public string Title => Date is null ? $"バージョン {Version}" : $"バージョン {Version}（{Date}）";
}
