namespace MusicSoftware.Core.Changelog;

/// <summary>
/// 更新して最初の起動のときに出す「この版の変更点」を選ぶ。
/// 版を飛ばして更新したときは間の版もまとめて出し、開発者版（0.12.0-beta.2 など）では
/// 更新履歴の開発中の版（0.12.0）の項目を「開発中」として出す。
/// </summary>
public static class WhatsNewPolicy
{
    /// <summary>開発中の版の項目に付ける日付欄の表示（見出しは「バージョン 0.12.0（開発中）」になる）</summary>
    public const string InDevelopmentLabel = "開発中";

    /// <summary>
    /// 出す項目を選ぶ（更新履歴の並びのまま＝新しい順）。出さないときは空。
    /// <list type="bullet">
    /// <item>今の版が読めない → 出さない</item>
    /// <item>前に見た版の記録がない → 以前に使っていたなら今の版の項目だけ出す（記録の仕組みがなかった版からの更新）。初めての起動なら出さない</item>
    /// <item>前に見た版の記録がある → 読めない、または今の版より新しくない（同じ・古い）なら出さない。
    /// それ以外は「前に見た版より新しく、今の版の本体（-beta などを除いた版数）以下」の項目を出す</item>
    /// </list>
    /// </summary>
    /// <param name="entries">更新履歴（新しい順）</param>
    /// <param name="lastSeenVersion">前に変更点を見た版（記録がなければ null）</param>
    /// <param name="usedBefore">以前に起動したことがあるか</param>
    /// <param name="currentVersion">今の版</param>
    public static IReadOnlyList<ChangelogEntry> SelectEntries(
        IReadOnlyList<ChangelogEntry> entries, string? lastSeenVersion, bool usedBefore, string currentVersion)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (!AppVersionNumber.TryParse(currentVersion, out AppVersionNumber current))
        {
            return Array.Empty<ChangelogEntry>();
        }

        if (lastSeenVersion is null)
        {
            if (!usedBefore)
            {
                return Array.Empty<ChangelogEntry>();
            }

            return Mark(entries.Where(e => AppVersionNumber.TryParse(e.Version, out AppVersionNumber v) && v.Release == current.Release), current);
        }

        if (!AppVersionNumber.TryParse(lastSeenVersion, out AppVersionNumber lastSeen) || current.CompareTo(lastSeen) <= 0)
        {
            return Array.Empty<ChangelogEntry>();
        }

        return Mark(
            entries.Where(e => AppVersionNumber.TryParse(e.Version, out AppVersionNumber v)
                && v.CompareTo(lastSeen) > 0
                && v.Release <= current.Release),
            current);
    }

    /// <summary>今の版が開発者版なら、その本体の版の項目を「開発中」と表示する。</summary>
    private static IReadOnlyList<ChangelogEntry> Mark(IEnumerable<ChangelogEntry> selected, AppVersionNumber current) =>
        selected.Select(e => current.IsPreview && e.Version == current.Release.ToString(3) ? e with { Date = InDevelopmentLabel } : e).ToList();
}

/// <summary>
/// アプリの版数（「0.11.0」または開発者版の「0.12.0-beta.2」。「+」以降は無視する）。
/// 同じ本体の版では、開発者版の方が古い（0.12.0-beta.2 &lt; 0.12.0）。
/// </summary>
/// <param name="Release">本体の版数（3桁）</param>
/// <param name="PreviewNumber">開発者版の番号（安定版は null）</param>
public readonly record struct AppVersionNumber(Version Release, int? PreviewNumber) : IComparable<AppVersionNumber>
{
    private const string PreviewMark = "-beta.";

    /// <summary>開発者版か</summary>
    public bool IsPreview => PreviewNumber is not null;

    /// <summary>読み取る。読めなければ false。</summary>
    public static bool TryParse(string? text, out AppVersionNumber result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        int plus = text.IndexOf('+', StringComparison.Ordinal);
        string core = plus >= 0 ? text[..plus] : text;
        int? preview = null;
        int mark = core.IndexOf(PreviewMark, StringComparison.Ordinal);
        if (mark >= 0)
        {
            if (!int.TryParse(core[(mark + PreviewMark.Length)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number))
            {
                return false;
            }

            preview = number;
            core = core[..mark];
        }

        if (!Version.TryParse(core, out Version? release) || release.Build < 0 || release.Revision >= 0)
        {
            return false;
        }

        result = new AppVersionNumber(release, preview);
        return true;
    }

    /// <inheritdoc />
    public int CompareTo(AppVersionNumber other)
    {
        int byRelease = Release.CompareTo(other.Release);
        if (byRelease != 0)
        {
            return byRelease;
        }

        // 同じ本体の版：安定版（null）は開発者版より新しい
        return (PreviewNumber, other.PreviewNumber) switch
        {
            (null, null) => 0,
            (null, _) => 1,
            (_, null) => -1,
            ({ } mine, { } theirs) => mine.CompareTo(theirs),
        };
    }
}
