using System.Net.Http;
using System.Net.Sockets;

namespace MusicSoftware.Core.Services;

/// <summary>失敗の原因の分類（詳細設計書 2.27）。</summary>
public enum FailureCause
{
    /// <summary>見分けられない</summary>
    Unknown,

    /// <summary>このアプリが日本語の文で知らせる失敗（文をそのまま原因として出す）</summary>
    App,

    /// <summary>ファイル・フォルダが見つからない</summary>
    NotFound,

    /// <summary>ほかのアプリが使用中</summary>
    InUse,

    /// <summary>読み書きの権限がない（書き込めない場所）</summary>
    AccessDenied,

    /// <summary>空き容量がない</summary>
    DiskFull,

    /// <summary>場所（パス）が長すぎる</summary>
    PathTooLong,

    /// <summary>対応していない形式・壊れたファイル</summary>
    UnsupportedFormat,

    /// <summary>音声・MIDI のデバイスが使えない</summary>
    Device,

    /// <summary>インターネットにつながらない</summary>
    Network,
}

/// <summary>失敗の説明（原因と対処）。</summary>
/// <param name="Cause">原因の分類</param>
/// <param name="CauseText">原因の文（日本語）</param>
/// <param name="Remedy">対処の文（日本語）。このアプリの失敗で対処が文に含まれるときは空</param>
public sealed record FailureExplanation(FailureCause Cause, string CauseText, string Remedy)
{
    /// <summary>原因を見分けられたか</summary>
    public bool IsKnown => Cause != FailureCause.Unknown;
}

/// <summary>
/// 失敗（例外）を、日本語の「原因」と「対処」に置き換える（Issue #162、詳細設計書 2.27）。
/// .NET の例外の文は英語でプログラム内部の用語を含むため、画面にはここで作った文を出し、元の文は「詳しい内容」とログにだけ残す。
/// </summary>
public static class FailureExplainer
{
    /// <summary>見分けられない失敗の対処（意見・要望を送るへの案内）</summary>
    public const string UnknownRemedy = "もう一度試しても直らないときは、「ヘルプ → 意見・要望を送る」で知らせてください（ログを添えて送れます）。";

    // Windows の HRESULT（0x8007xxxx は Win32 のエラー番号）。Mac・Linux の IOException の HResult は errno
    private const int ErrorSharingViolation = unchecked((int)0x80070020);
    private const int ErrorLockViolation = unchecked((int)0x80070021);
    private const int ErrorHandleDiskFull = unchecked((int)0x80070027);
    private const int ErrorDiskFull = unchecked((int)0x80070070);
    private const int UnixNoSpace = 28;          // ENOSPC
    private const int LinuxQuota = 122;          // EDQUOT（Linux）
    private const int MacQuota = 69;             // EDQUOT（macOS）
    private const int MediaFoundationFirst = unchecked((int)0xC00D0000);   // Media Foundation（MF_E_*：形式に対応していない など）
    private const int MediaFoundationLast = unchecked((int)0xC00DFFFF);
    private const int AudioClientFirst = unchecked((int)0x88890000);       // WASAPI（AUDCLNT_E_*：デバイスが使えない など）
    private const int AudioClientLast = unchecked((int)0x8889FFFF);

    /// <summary>
    /// 原因と対処を返す。包んでいる例外（AggregateException・TargetInvocationException・InnerException）は、
    /// 外側で見分けられなければ内側を順に調べる。
    /// </summary>
    /// <param name="error">失敗</param>
    public static FailureExplanation Explain(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        for (Exception? e = error; e is not null; e = Inner(e))
        {
            FailureExplanation? known = ExplainOne(e);
            if (known is not null)
            {
                return known;
            }
        }

        return new FailureExplanation(FailureCause.Unknown, "原因を特定できませんでした。", UnknownRemedy);
    }

    /// <summary>
    /// 画面に出す文を作る：「何ができなかったか」のあとに空行、「原因：…」「対処：…」（対処がなければ原因だけ）。
    /// </summary>
    /// <param name="what">何ができなかったか（例「書き出せませんでした。」）</param>
    /// <param name="error">失敗</param>
    public static string Compose(string what, Exception error)
    {
        ArgumentNullException.ThrowIfNull(what);
        FailureExplanation e = Explain(error);
        string text = $"{what}\n\n原因：{e.CauseText}";
        return e.Remedy.Length == 0 ? text : $"{text}\n対処：{e.Remedy}";
    }

    /// <summary>
    /// 1行で出すとき（ステータスバー）の文：「何ができなかったか」＋原因（見分けられないときは何ができなかったかだけ）。
    /// </summary>
    /// <param name="what">何ができなかったか</param>
    /// <param name="error">失敗</param>
    public static string Short(string what, Exception error)
    {
        ArgumentNullException.ThrowIfNull(what);
        FailureExplanation e = Explain(error);
        return e.IsKnown ? $"{what}（{e.CauseText.TrimEnd('。')}）" : what;
    }

    /// <summary>
    /// 「詳しい内容」に出す文：例外の型と元の文を、包んでいる内側の例外まで1行ずつ（作者が原因を調べるため。英語のまま）。
    /// </summary>
    /// <param name="error">失敗</param>
    public static string TechnicalDetail(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var lines = new List<string>();
        for (Exception? e = error; e is not null; e = Inner(e))
        {
            lines.Add($"{e.GetType().FullName}: {e.Message}");
        }

        return string.Join("\n", lines);
    }

    private static Exception? Inner(Exception e) => e switch
    {
        AggregateException { InnerExceptions.Count: 1 } a => a.InnerExceptions[0],
        _ => e.InnerException,
    };

    private static FailureExplanation? ExplainOne(Exception e)
    {
        FailureExplanation? known = ExplainByKind(e);
        string? appText = AppMessage(e);
        if (appText is null)
        {
            return known;
        }

        // このアプリが日本語で書いた文は、型から作る一般的な原因の文より具体的なので、そちらを原因に出す（対処は型のものを使う）
        return known is null ? new(FailureCause.App, appText, string.Empty) : known with { CauseText = appText };
    }

    /// <summary>
    /// このアプリが日本語で原因を書いた失敗なら、その文を返す。
    /// このアプリの例外の型（名前空間が MusicSoftware）か、このアプリのコードが日本語の文で投げた .NET の例外（InvalidDataException など）。
    /// </summary>
    private static string? AppMessage(Exception e)
    {
        bool ownType = IsAppNamespace(e.GetType().Namespace);
        bool thrownByApp = IsAppNamespace(e.TargetSite?.DeclaringType?.Namespace) && ContainsJapanese(e.Message);
        return (ownType || thrownByApp) && e.Message.Length > 0 ? e.Message : null;
    }

    private static bool IsAppNamespace(string? ns) => ns?.StartsWith("MusicSoftware", StringComparison.Ordinal) == true;

    /// <summary>ひらがな・カタカナ・漢字を含むか（このアプリの文か、英語の .NET の文かを見分ける）。</summary>
    private static bool ContainsJapanese(string text)
    {
        foreach (char c in text)
        {
            if (c is (>= '\u3040' and <= '\u30FF') or (>= '\u4E00' and <= '\u9FFF'))
            {
                return true;
            }
        }

        return false;
    }

    private static FailureExplanation? ExplainByKind(Exception e)
    {
        switch (e)
        {
            case FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException:
                return new(FailureCause.NotFound, "ファイルまたはフォルダが見つかりません。",
                    "移動・削除・名前の変更をしていないか、USB メモリなどを外していないかを確かめて、もう一度選んでください。");
            case PathTooLongException:
                return new(FailureCause.PathTooLong, "ファイルの場所（フォルダの深さや名前）が長すぎます。",
                    "浅いフォルダ（ドキュメントなど）へ移すか、フォルダやファイルの名前を短くしてください。");
            case UnauthorizedAccessException:
                return new(FailureCause.AccessDenied, "その場所を読み書きする権限がありません（読み取り専用の場所やファイルです）。",
                    "ドキュメントなど自分のフォルダを選ぶか、ファイルの読み取り専用を外してください。");
            case IOException when e.HResult is ErrorSharingViolation or ErrorLockViolation:
                return new(FailureCause.InUse, "ほかのアプリがこのファイルを使っています。",
                    "ファイルを開いているアプリ（音声の編集ソフトなど）を閉じてから、もう一度試してください。");
            case IOException when e.HResult is ErrorDiskFull or ErrorHandleDiskFull or UnixNoSpace or LinuxQuota or MacQuota:
                return new(FailureCause.DiskFull, "保存先の空き容量が足りません。",
                    "いらないファイルを消して空きを作るか、空きのある別の場所（別のドライブなど）を選んでください。");
            case InvalidDataException or FormatException or NotSupportedException or EndOfStreamException:
                return new(FailureCause.UnsupportedFormat, "このファイルの形式に対応していないか、ファイルが壊れています。",
                    "ほかのソフトで WAV・MP3 などの形式に保存し直したファイルを試してください。");
            case HttpRequestException or SocketException or TimeoutException:
                return new(FailureCause.Network, "インターネットにつながらないか、相手のサーバーが応答しません。",
                    "接続を確かめて、しばらくしてからもう一度試してください。");
        }

        if (e.HResult is >= MediaFoundationFirst and <= MediaFoundationLast)
        {
            return new(FailureCause.UnsupportedFormat, "このファイルの形式に対応していないか、ファイルが壊れています。",
                "ほかのソフトで WAV・MP3 などの形式に保存し直したファイルを試してください。");
        }

        // NAudio の MmException（MME のデバイスの失敗）は型を参照せずに名前で見分ける（Core は NAudio を参照しない）
        if (e.HResult is >= AudioClientFirst and <= AudioClientLast || e.GetType().Name == "MmException")
        {
            return new(FailureCause.Device, "音声デバイス（スピーカー・マイク・オーディオインターフェース）が使えません。",
                "デバイスがつながっているか、ほかのアプリが使っていないかを確かめて、「ツール → 設定」で選び直してください。");
        }

        return null;
    }
}
