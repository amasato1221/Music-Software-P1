namespace MusicSoftware.Core.Services;

/// <summary>ステータスバーへのお知らせの表示（詳細設計書 2.24）。</summary>
public interface IStatusReporter
{
    /// <summary>情報のお知らせを表示する（一定時間で消える）。</summary>
    void Report(string message);

    /// <summary>
    /// 種類・詳しい内容・ボタンつきのお知らせを表示する。
    /// 既定の実装は、種類などを扱えない実装（テスト用の偽物など）のために、文だけを <see cref="Report(string)"/> へ渡す。
    /// </summary>
    /// <param name="notice">お知らせ</param>
    void Report(StatusNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        Report(notice.Message);
    }
}

/// <summary>お知らせを出す側の書き方を短くする。</summary>
public static class StatusReporterExtensions
{
    /// <summary>注意のお知らせ（閉じるまで残る）を出す。</summary>
    /// <param name="status">表示先</param>
    /// <param name="message">1行の文</param>
    /// <param name="detail">履歴で読める詳しい内容（ファイル名の一覧など）。なければ null</param>
    /// <param name="action">次の行動のボタン。なければ null</param>
    public static void ReportWarning(this IStatusReporter status, string message, string? detail = null, StatusAction? action = null)
    {
        ArgumentNullException.ThrowIfNull(status);
        status.Report(new StatusNotice(message, StatusKind.Warning, detail, action));
    }

    /// <summary>失敗のお知らせ（閉じるまで残る）を出す。</summary>
    /// <param name="status">表示先</param>
    /// <param name="message">1行の文</param>
    /// <param name="detail">履歴で読める詳しい内容。なければ null</param>
    /// <param name="action">次の行動のボタン。なければ null</param>
    public static void ReportError(this IStatusReporter status, string message, string? detail = null, StatusAction? action = null)
    {
        ArgumentNullException.ThrowIfNull(status);
        status.Report(new StatusNotice(message, StatusKind.Error, detail, action));
    }
}
