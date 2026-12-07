namespace MusicSoftware.Core.Changelog;

/// <summary>更新して最初の起動のときに「この版の変更点」を出すかどうかを決める。</summary>
public static class WhatsNewPolicy
{
    /// <summary>
    /// 出すかどうか。
    /// <list type="bullet">
    /// <item>今の版の項目が更新履歴にない → 出さない</item>
    /// <item>前に見た版の記録がない → 以前に使っていたなら出す（記録の仕組みがなかった版からの更新）。初めての起動なら出さない</item>
    /// <item>前に見た版の記録がある → 今の版の方が新しいときだけ出す（読めない版数なら出さない）</item>
    /// </list>
    /// </summary>
    /// <param name="lastSeenVersion">前に変更点を見た版（記録がなければ null）</param>
    /// <param name="usedBefore">以前に起動したことがあるか</param>
    /// <param name="currentVersion">今の版</param>
    /// <param name="hasEntry">今の版の項目が更新履歴にあるか</param>
    public static bool ShouldShow(string? lastSeenVersion, bool usedBefore, string currentVersion, bool hasEntry)
    {
        if (!hasEntry)
        {
            return false;
        }

        if (lastSeenVersion is null)
        {
            return usedBefore;
        }

        return Version.TryParse(currentVersion, out Version? current)
            && Version.TryParse(lastSeenVersion, out Version? lastSeen)
            && current > lastSeen;
    }
}
