namespace MusicSoftware.Core.Diagnostics;

/// <summary>不具合の情報を作成者へ送ってよいかを決める。</summary>
public static class CrashReportPolicy
{
    /// <summary>1回の起動で送る上限。同じ不具合が続けて起きても送りすぎないようにする。</summary>
    public const int MaxReportsPerSession = 10;

    /// <summary>ログの最後の何行を添えるか</summary>
    public const int LogTailLines = 50;

    /// <summary>
    /// 送ってよいか。利用者が同意している、送り先が設定されている、この起動での送信数が上限未満、のすべてを満たすとき。
    /// </summary>
    /// <param name="consented">利用者の同意（未回答の null は同意していない扱い）</param>
    /// <param name="hasDestination">送り先（DSN）が設定されているか</param>
    /// <param name="sentThisSession">この起動ですでに送った数</param>
    public static bool ShouldSend(bool? consented, bool hasDestination, int sentThisSession) =>
        consented == true && hasDestination && sentThisSession < MaxReportsPerSession;

    /// <summary>初回の同意を聞く必要があるか（まだ答えていないとき）。</summary>
    public static bool NeedsConsent(bool? consented) => consented is null;

    /// <summary>文章の最後の <paramref name="maxLines"/> 行を返す。null や空なら空文字。</summary>
    public static string Tail(string? text, int maxLines = LogTailLines)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLines);
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        string[] lines = text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        return string.Join('\n', lines.Length <= maxLines ? lines : lines[^maxLines..]);
    }
}
