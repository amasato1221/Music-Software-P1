using System.IO;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Logging;
using Sentry;

namespace MusicSoftware.App.Diagnostics;

/// <summary>
/// 不具合やクラッシュの情報を Sentry 経由で作成者へ送る。
/// 送るのは利用者が同意したときだけ。送る前にユーザー名・PC 名・ファイルの場所を伏せる。
/// </summary>
public sealed class CrashReporter : IProblemReporter, IDisposable
{
    /// <summary>
    /// 送り先（Sentry の DSN）。送ることしかできない値なので、公開リポジトリに書いてよい。
    /// </summary>
    public const string Dsn = "https://9b68d2d03fbad682cb3ae4184cd5dea0@o4512558931378176.ingest.us.sentry.io/4512558942191616";

    private readonly Func<bool?> _consent;
    private readonly Func<string?> _readLog;
    private readonly IAppLogger _logger;
    private readonly PrivacyScrubber _scrubber = new(Environment.UserName, Environment.MachineName);
    private readonly IDisposable? _sdk;
    private int _sentThisSession;

    /// <summary>作成して Sentry を準備する。</summary>
    /// <param name="appVersion">アプリの版</param>
    /// <param name="consent">そのときの同意（設定の値を毎回読む）</param>
    /// <param name="readLog">今日のログの内容を読む（読めなければ null）</param>
    /// <param name="logger">ログ</param>
    public CrashReporter(string appVersion, Func<bool?> consent, Func<string?> readLog, IAppLogger logger)
    {
        _consent = consent;
        _readLog = readLog;
        _logger = logger;
        try
        {
            _sdk = SentrySdk.Init(o =>
            {
                o.Dsn = Dsn;
                o.Release = $"music-software-p1@{appVersion}";
                o.Environment = "production";
                o.IsGlobalModeEnabled = true;     // デスクトップアプリ向けの設定
                o.SendDefaultPii = false;         // ユーザー名や IP アドレスを付けない
                o.ServerName = string.Empty;      // PC 名を付けない
                o.AutoSessionTracking = false;    // 利用状況は送らない
                o.MaxBreadcrumbs = 0;             // 操作の履歴は送らない（ログの最後の行だけ添える）
                o.SetBeforeSend((e, _) => Prepare(e));
                o.SetBeforeSendFeedback((e, _) => PrepareFeedback(e));   // 利用者が送る意見（同意の設定とは別）
            });
        }
        catch (Exception ex)
        {
            _logger.Warn("不具合の送信の準備に失敗しました", ex);
        }
    }

    /// <summary>画面の処理で起きた想定外のエラーを送る（同意がなければ何もしない）。</summary>
    public void Capture(Exception exception)
    {
        try
        {
            SentrySdk.CaptureException(exception);
            SentrySdk.Flush(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            _logger.Warn("不具合の送信に失敗しました", ex);
        }
    }

    /// <summary>例外ではない失敗（YouTube 取り込みの失敗など）を送る（同意がなければ何もしない）。</summary>
    public void Report(ProblemReport report)
    {
        try
        {
            var e = new SentryEvent
            {
                Message = new SentryMessage { Message = report.Summary },
                Level = SentryLevel.Warning,
            };
            e.SetTag("category", report.Category);
            e.SetFingerprint(report.Category, report.Summary);   // 同じ種類・同じ要約は1つの issue にまとめる
            foreach (KeyValuePair<string, string?> item in report.Details)
            {
                e.SetExtra(item.Key, item.Value);
            }

            SentrySdk.CaptureEvent(e);
            SentrySdk.Flush(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            _logger.Warn("失敗の報告の送信に失敗しました", ex);
        }
    }

    /// <summary>送る直前に呼ばれる。送らないときは null を返す。</summary>
    private SentryEvent? Prepare(SentryEvent e)
    {
        if (!CrashReportPolicy.ShouldSend(_consent(), !string.IsNullOrEmpty(Dsn), _sentThisSession))
        {
            return null;
        }

        _sentThisSession++;
        e.ServerName = null;
        e.User = new SentryUser();
        e.Contexts.Device.Name = null;
        if (e.Message is not null)
        {
            e.Message.Message = _scrubber.Scrub(e.Message.Message);
            e.Message.Formatted = _scrubber.Scrub(e.Message.Formatted);
        }

        foreach (Sentry.Protocol.SentryException ex in e.SentryExceptions ?? Enumerable.Empty<Sentry.Protocol.SentryException>())
        {
            ex.Value = _scrubber.Scrub(ex.Value);
            foreach (SentryStackFrame frame in ex.Stacktrace?.Frames ?? Enumerable.Empty<SentryStackFrame>())
            {
                frame.AbsolutePath = _scrubber.Scrub(frame.AbsolutePath);
                frame.FileName = _scrubber.Scrub(frame.FileName);
            }
        }

        // 追加の情報（YouTube のリンクや yt-dlp の出力など）も伏せる
        foreach (KeyValuePair<string, object?> item in e.Extra.ToList())
        {
            e.SetExtra(item.Key, _scrubber.Scrub(item.Value?.ToString()));
        }

        e.SetExtra("log", _scrubber.Scrub(CrashReportPolicy.Tail(_readLog())));
        return e;
    }

    /// <summary>意見を送る直前に呼ばれる。PC 名や利用者の情報（Sentry が自動で付けるもの）を外す。</summary>
    private static SentryEvent PrepareFeedback(SentryEvent e)
    {
        e.ServerName = null;
        e.User = new SentryUser();
        e.Contexts.Device.Name = null;
        return e;
    }

    /// <inheritdoc />
    public void Dispose() => _sdk?.Dispose();
}
