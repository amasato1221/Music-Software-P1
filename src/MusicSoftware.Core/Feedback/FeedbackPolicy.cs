using MusicSoftware.Core.Diagnostics;

namespace MusicSoftware.Core.Feedback;

/// <summary>意見の種類。</summary>
public enum FeedbackKind
{
    /// <summary>不具合の報告</summary>
    Bug,

    /// <summary>要望</summary>
    Request,

    /// <summary>その他（感想など）</summary>
    Other,
}

/// <summary>入力の問題（送れない理由）。</summary>
public enum FeedbackProblem
{
    /// <summary>問題なし</summary>
    None,

    /// <summary>この起動で送れる回数を超えた</summary>
    TooManyThisSession,

    /// <summary>本文が空</summary>
    EmptyMessage,

    /// <summary>本文が長すぎる</summary>
    MessageTooLong,

    /// <summary>名前が長すぎる</summary>
    NameTooLong,

    /// <summary>メールアドレスの形が正しくない</summary>
    InvalidEmail,
}

/// <summary>
/// 作成者へ送る意見の内容（送る直前の形）。
/// 本文とログは個人情報を伏せたもの。名前とメールアドレスは利用者が自分で入力したものなので伏せない（空欄なら null＝匿名）。
/// </summary>
/// <param name="Kind">種類</param>
/// <param name="Message">本文（先頭に【種類】を付けたもの）</param>
/// <param name="Name">名前（匿名なら null）</param>
/// <param name="Email">メールアドレス（匿名なら null）</param>
/// <param name="Log">添えるログ（添えないなら null）</param>
/// <param name="Screenshot">添える画面の画像（PNG。添えないなら null）</param>
public sealed record FeedbackRequest(FeedbackKind Kind, string Message, string? Name, string? Email, string? Log, byte[]? Screenshot);

/// <summary>意見を作成者へ送る窓口。実装は例外を投げず、送れなければ false を返すこと。</summary>
public interface IFeedbackSender
{
    /// <summary>送る。送れたら true。</summary>
    Task<bool> SendAsync(FeedbackRequest request);
}

/// <summary>この起動で送った意見の数（意見画面を開き直しても数え続ける）。</summary>
public sealed class FeedbackSession
{
    /// <summary>送った数</summary>
    public int SentCount { get; private set; }

    /// <summary>1件送ったことを記録する。</summary>
    public void MarkSent() => SentCount++;
}

/// <summary>意見を送ってよいかの判定と、送る内容の組み立て。</summary>
public static class FeedbackPolicy
{
    /// <summary>本文の最大文字数</summary>
    public const int MaxMessageLength = 4000;

    /// <summary>名前の最大文字数</summary>
    public const int MaxNameLength = 100;

    /// <summary>1回の起動で送れる最大件数（いたずらや誤操作で送りすぎないように）</summary>
    public const int MaxPerSession = 5;

    /// <summary>種類の表示名。</summary>
    public static string KindLabel(FeedbackKind kind) => kind switch
    {
        FeedbackKind.Bug => "不具合",
        FeedbackKind.Request => "要望",
        _ => "その他",
    };

    /// <summary>種類のタグ（Sentry のタグ "feedback_kind" の値）。</summary>
    public static string KindTag(FeedbackKind kind) => kind switch
    {
        FeedbackKind.Bug => "bug",
        FeedbackKind.Request => "request",
        _ => "other",
    };

    /// <summary>入力を確かめる。最初に見つかった問題を返す（なければ None）。</summary>
    /// <param name="message">本文</param>
    /// <param name="name">名前（任意）</param>
    /// <param name="email">メールアドレス（任意）</param>
    /// <param name="sentThisSession">この起動ですでに送った数</param>
    public static FeedbackProblem Validate(string? message, string? name, string? email, int sentThisSession)
    {
        if (sentThisSession >= MaxPerSession)
        {
            return FeedbackProblem.TooManyThisSession;
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            return FeedbackProblem.EmptyMessage;
        }

        if (message.Trim().Length > MaxMessageLength)
        {
            return FeedbackProblem.MessageTooLong;
        }

        if (name is not null && name.Trim().Length > MaxNameLength)
        {
            return FeedbackProblem.NameTooLong;
        }

        return IsValidEmail(email) ? FeedbackProblem.None : FeedbackProblem.InvalidEmail;
    }

    /// <summary>
    /// メールアドレスとして受け付けるか。空欄（入力なし）は受け付ける。
    /// 入力があるときは、空白を含まない、@ が1つだけで先頭でない、@ の後ろに点があり点が端でない、のすべてを満たすこと。
    /// </summary>
    public static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return true;
        }

        string text = email.Trim();
        int at = text.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at != text.LastIndexOf('@'))
        {
            return false;
        }

        string domain = text[(at + 1)..];
        int dot = domain.LastIndexOf('.');
        return !text.Any(char.IsWhiteSpace) && dot > 0 && dot < domain.Length - 1;
    }

    /// <summary>送れない理由を利用者向けの文で返す（問題なしなら空文字）。</summary>
    public static string Describe(FeedbackProblem problem) => problem switch
    {
        FeedbackProblem.TooManyThisSession => $"1回の起動で送れるのは {MaxPerSession} 件までです。アプリを起動し直してから送ってください",
        FeedbackProblem.EmptyMessage => "ご意見の内容を入力してください",
        FeedbackProblem.MessageTooLong => $"ご意見は {MaxMessageLength} 文字以内にしてください",
        FeedbackProblem.NameTooLong => $"お名前は {MaxNameLength} 文字以内にしてください",
        FeedbackProblem.InvalidEmail => "メールアドレスの形が正しくありません（返信が不要なら空欄のままで送れます）",
        _ => string.Empty,
    };

    /// <summary>送る内容を組み立てる（入力は <see cref="Validate"/> で確かめておくこと）。</summary>
    /// <param name="kind">種類</param>
    /// <param name="message">本文</param>
    /// <param name="name">名前（空欄なら匿名）</param>
    /// <param name="email">メールアドレス（空欄なら匿名）</param>
    /// <param name="includeLog">ログを添えるか</param>
    /// <param name="log">今日のログ（読めなければ null）</param>
    /// <param name="includeScreenshot">画面の画像を添えるか</param>
    /// <param name="screenshot">画面の画像（撮れなければ null）</param>
    /// <param name="scrubber">個人情報を伏せる処理</param>
    public static FeedbackRequest Build(
        FeedbackKind kind,
        string message,
        string? name,
        string? email,
        bool includeLog,
        string? log,
        bool includeScreenshot,
        byte[]? screenshot,
        PrivacyScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(scrubber);
        string body = $"【{KindLabel(kind)}】" + scrubber.Scrub(message.Trim());
        string? sentLog = includeLog && !string.IsNullOrEmpty(log)
            ? scrubber.Scrub(CrashReportPolicy.Tail(log))
            : null;
        byte[]? sentImage = includeScreenshot && screenshot is { Length: > 0 } ? screenshot : null;
        return new FeedbackRequest(kind, body, EmptyToNull(name), EmptyToNull(email), sentLog, sentImage);
    }

    private static string? EmptyToNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
