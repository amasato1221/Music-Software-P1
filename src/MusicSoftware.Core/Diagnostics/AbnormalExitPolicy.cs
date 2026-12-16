using System.Globalization;

namespace MusicSoftware.Core.Diagnostics;

/// <summary>前回の異常終了を見つけたときにすること（Issue #105）。</summary>
public enum AbnormalExitAction
{
    /// <summary>異常終了はなかった</summary>
    None,

    /// <summary>送信に同意しているので、状況を作成者へ送った（ステータスバーで知らせる）</summary>
    Reported,

    /// <summary>送信に同意していないので、意見・要望から知らせるよう案内する</summary>
    Guide,
}

/// <summary>
/// 前回の異常終了の扱いを決め、作成者へ送る内容を作る（Issue #105）。
/// ネイティブの部品（ONNX Runtime・VST3・音声ドライバー）の中で落ちると .NET の例外にならず、
/// その場では何も送れないため、次の起動で「実行中の印」が残っていたことから知らせる。
/// </summary>
public static class AbnormalExitPolicy
{
    /// <summary>Sentry のタグ "category" の値</summary>
    public const string Category = "abnormal-exit";

    /// <summary>ログを読む日数の上限（ログの保持日数 7日＋当日）</summary>
    public const int MaxLogDays = 8;

    /// <summary>ログの1行目の時刻の書式（<see cref="Logging.FileLogger"/> と同じ）</summary>
    public const string LogTimeFormat = "yyyy-MM-dd HH:mm:ss.fff";

    /// <summary>送ったあとにステータスバーへ出す文</summary>
    public const string ReportedStatus = "前回はアプリが正常に終了しなかったため、そのときの状況を作成者に送りました";

    /// <summary>同意していないときの案内の題名</summary>
    public const string GuideTitle = "前回の終了について";

    /// <summary>同意していないときの案内（意見送信の画面を開けるとき）</summary>
    public const string GuideMessage =
        "前回はアプリが正常に終了しませんでした。\n\n"
        + "不具合の情報を自動で送る設定になっていないため、作成者には届いていません。\n"
        + "よければ「意見・要望を送る」から、何をしていたときに止まったかを知らせてください。\n\n"
        + "今すぐ「意見・要望を送る」画面を開きますか？";

    /// <summary>同意していないときの案内（意見送信の画面がないとき）</summary>
    public const string GuideMessageWithoutFeedback =
        "前回はアプリが正常に終了しませんでした。\n\n"
        + "不具合の情報を自動で送る設定になっていないため、作成者には届いていません。\n"
        + "よければ「ヘルプ > 意見・要望を送る」から、何をしていたときに止まったかを知らせてください。";

    /// <summary>
    /// することを決める。異常終了がなければ何もしない、送信に同意していれば送る、それ以外（未回答を含む）は案内する。
    /// </summary>
    /// <param name="abnormalCount">見つかった異常終了の数</param>
    /// <param name="consented">送信への同意（未回答は null）</param>
    public static AbnormalExitAction Decide(int abnormalCount, bool? consented)
    {
        if (abnormalCount <= 0)
        {
            return AbnormalExitAction.None;
        }

        return consented == true ? AbnormalExitAction.Reported : AbnormalExitAction.Guide;
    }

    /// <summary>
    /// 前回の起動の分のログを読むために、読む日付（古い順）を返す。起動した日から今日まで、多くても <see cref="MaxLogDays"/> 日（新しい方を残す）。
    /// </summary>
    /// <param name="from">前回の起動の時刻</param>
    /// <param name="until">今回の起動の時刻</param>
    public static IReadOnlyList<DateOnly> LogDates(DateTime from, DateTime until)
    {
        DateOnly first = DateOnly.FromDateTime(from);
        DateOnly last = DateOnly.FromDateTime(until);
        if (last < first)
        {
            // 時計が戻された場合は、起動した日だけ読む
            return new[] { first };
        }

        int days = Math.Min(last.DayNumber - first.DayNumber + 1, MaxLogDays);
        return Enumerable.Range(0, days).Select(i => last.AddDays(i - days + 1)).ToList();
    }

    /// <summary>
    /// ログから前回の起動の分（時刻が <paramref name="from"/> 以上 <paramref name="until"/> 未満の行）を取り出す。
    /// 時刻のない行（例外の詳しい内容など）は直前の行と同じ扱いにする。
    /// </summary>
    public static string ExtractSessionLog(string? text, DateTime from, DateTime until)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var kept = new List<string>();
        bool include = false;
        foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (TryParseTime(line, out DateTime time))
            {
                include = time >= from && time < until;
            }

            if (include)
            {
                kept.Add(line);
            }
        }

        return string.Join('\n', kept);
    }

    /// <summary>作成者へ送る内容を作る。ログは伏せ字にする前のもの（送る直前に伏せる）。</summary>
    /// <param name="marker">前回の印</param>
    /// <param name="log">前回の起動の分のログ（最後の部分）</param>
    /// <param name="currentVersion">今の版</param>
    public static ProblemReport BuildReport(RunMarker marker, string log, string currentVersion)
    {
        ArgumentNullException.ThrowIfNull(marker);
        string mode = marker.LastModeId ?? "不明";
        var details = new Dictionary<string, string?>
        {
            ["last_mode"] = mode,
            ["previous_version"] = marker.Version ?? "不明",
            ["current_version"] = currentVersion,
            ["marker_readable"] = marker.Readable ? "yes" : "no",
            ["started"] = FormatTime(marker.StartedLocal),
            ["last_updated"] = FormatTime(marker.UpdatedLocal),
            ["previous_log"] = log,
        };
        return new ProblemReport(Category, $"前回の起動が正常に終了しませんでした（最後のモード: {mode}）", details);
    }

    /// <summary>
    /// 見つかった異常終了を扱う。送信に同意していれば、それぞれの前回のログ（最後の <see cref="CrashReportPolicy.LogTailLines"/> 行）を添えて送る。
    /// </summary>
    /// <param name="exits">見つかった異常終了（<see cref="RunMarkerStore.Begin"/> の戻り値）</param>
    /// <param name="consented">送信への同意（そのときの値）</param>
    /// <param name="reporter">送る窓口（同意・伏せ字・送信数の上限は窓口側でも確かめる）</param>
    /// <param name="readLog">その日のログを読む（なければ null）</param>
    /// <param name="currentStart">今回の起動の時刻</param>
    /// <param name="currentVersion">今の版</param>
    /// <returns>したこと</returns>
    public static AbnormalExitAction Handle(
        IReadOnlyList<RunMarker> exits,
        bool? consented,
        IProblemReporter reporter,
        Func<DateOnly, string?> readLog,
        DateTime currentStart,
        string currentVersion)
    {
        ArgumentNullException.ThrowIfNull(exits);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(readLog);
        AbnormalExitAction action = Decide(exits.Count, consented);
        if (action != AbnormalExitAction.Reported)
        {
            return action;
        }

        foreach (RunMarker exit in exits)
        {
            string log = string.Empty;
            if (exit.StartedLocal is { } started)
            {
                string all = string.Join('\n', LogDates(started, currentStart).Select(readLog).Where(t => !string.IsNullOrEmpty(t)));
                log = CrashReportPolicy.Tail(ExtractSessionLog(all, started, currentStart));
            }

            reporter.Report(BuildReport(exit, log, currentVersion));
        }

        return action;
    }

    private static bool TryParseTime(string line, out DateTime time)
    {
        time = default;
        return line.Length >= LogTimeFormat.Length
            && DateTime.TryParseExact(line.AsSpan(0, LogTimeFormat.Length), LogTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    private static string FormatTime(DateTime? time) =>
        time?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "不明";
}
