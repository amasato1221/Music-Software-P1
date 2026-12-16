using System.Globalization;
using MusicSoftware.Core.Recovery;

namespace MusicSoftware.Core.ViewModels;

/// <summary>復元の確認画面に出す1行。</summary>
/// <param name="ModeName">モードの名前</param>
/// <param name="DocumentName">作業の名前（元のファイル名、無題なら「無題」）</param>
/// <param name="SavedAt">最後に自動保存した時刻（PC の時刻で表示）</param>
public sealed record RecoveryRow(string ModeName, string DocumentName, string SavedAt);

/// <summary>
/// 起動時の「前回の作業の復元」画面の状態。異常終了の検知（Issue #105）の結果も同じ画面の上部に出せるよう、
/// <see cref="PreviousRunCrashed"/> を受け取る（詳細設計書 2.22）。
/// </summary>
public sealed class RecoveryViewModel
{
    /// <summary>作成する。</summary>
    /// <param name="items">復元できる作業（新しい順）</param>
    /// <param name="previousRunCrashed">前回のアプリが正常に終了しなかったか</param>
    /// <param name="showCrashGuide">送信に同意していないため、異常終了を意見・要望から知らせるよう案内するか（Issue #105 の案内をこの画面にまとめる）</param>
    /// <param name="canSendFeedback">「意見・要望を送る」画面を開けるか</param>
    /// <param name="timeZone">時刻の表示に使う時間帯（null なら PC の時間帯）</param>
    public RecoveryViewModel(
        IReadOnlyList<RecoveryItem> items,
        bool previousRunCrashed,
        bool showCrashGuide = false,
        bool canSendFeedback = false,
        TimeZoneInfo? timeZone = null)
    {
        Items = items ?? throw new ArgumentNullException(nameof(items));
        PreviousRunCrashed = previousRunCrashed;
        CrashGuide = !showCrashGuide ? null : canSendFeedback ? CrashGuideText : CrashGuideTextWithoutFeedback;
        ShowFeedbackOption = showCrashGuide && canSendFeedback;
        TimeZoneInfo zone = timeZone ?? TimeZoneInfo.Local;
        Rows = items
            .Select(i => new RecoveryRow(
                i.SourceName,
                i.DocumentName,
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(i.SavedUtc, DateTimeKind.Utc), zone).ToString("M/d HH:mm", CultureInfo.InvariantCulture)))
            .ToList();
    }

    /// <summary>異常終了の案内（意見送信の画面を開けるとき）</summary>
    public const string CrashGuideText =
        "不具合の情報を自動で送る設定になっていないため、作成者には届いていません。"
        + "よければ「意見・要望を送る」から、何をしていたときに止まったかを知らせてください。";

    /// <summary>異常終了の案内（意見送信の画面がないとき）</summary>
    public const string CrashGuideTextWithoutFeedback =
        "不具合の情報を自動で送る設定になっていないため、作成者には届いていません。"
        + "よければ「ヘルプ > 意見・要望を送る」から、何をしていたときに止まったかを知らせてください。";

    /// <summary>異常終了の案内（出さないときは null）</summary>
    public string? CrashGuide { get; }

    /// <summary>「閉じたあとに意見・要望を送る画面を開く」を出すか</summary>
    public bool ShowFeedbackOption { get; }

    /// <summary>閉じたあとに「意見・要望を送る」画面を開くか（画面のチェックボックス）</summary>
    public bool OpenFeedbackAfterClose { get; set; }

    /// <summary>復元できる作業</summary>
    public IReadOnlyList<RecoveryItem> Items { get; }

    /// <summary>画面に出す一覧</summary>
    public IReadOnlyList<RecoveryRow> Rows { get; }

    /// <summary>前回のアプリが正常に終了しなかったか</summary>
    public bool PreviousRunCrashed { get; }

    /// <summary>見出し</summary>
    public string Heading => PreviousRunCrashed
        ? "前回は正常に終了しませんでした。保存していない作業が残っています。"
        : "前回保存していない作業が残っています。";

    /// <summary>説明</summary>
    public string Message =>
        "復元すると、保存していない状態で開きます。残したい場合は開いたあとに保存してください。\n"
        + "「今は開かない」を選ぶと、次の起動でもう一度お聞きします。";
}
