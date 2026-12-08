using System.Net;
using System.Text;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>
/// スマホからの1回の接続を処理する。
/// GET /?k=合言葉 で受け取りページ、POST /upload?k=合言葉 でファイル（multipart/form-data）を受け取る。
/// </summary>
public sealed class PhoneImportRequestHandler
{
    /// <summary>受け取りページのパス</summary>
    public const string PagePath = "/";

    /// <summary>ファイルを送るパス</summary>
    public const string UploadPath = "/upload";

    private readonly Func<string> _key;
    private readonly PhoneImportReceiver _receiver;
    private readonly Func<string> _shortcutUrl;
    private readonly Action<PhoneImportResult> _onResult;
    private readonly long _maxFileBytes;

    /// <summary>作成する。</summary>
    /// <param name="key">今の合言葉</param>
    /// <param name="receiver">受け取ったファイルの保存</param>
    /// <param name="shortcutUrl">ショートカット用の URL（受け取りページに表示する）</param>
    /// <param name="onResult">1ファイル処理するたびに呼ぶ（受信の通信スレッドから呼ばれる）</param>
    /// <param name="maxFileBytes">1ファイルの上限（省略時は 500MB。テスト用）</param>
    public PhoneImportRequestHandler(
        Func<string> key,
        PhoneImportReceiver receiver,
        Func<string> shortcutUrl,
        Action<PhoneImportResult> onResult,
        long maxFileBytes = PhoneImportLimits.MaxFileBytes)
    {
        _maxFileBytes = maxFileBytes;
        _key = key ?? throw new ArgumentNullException(nameof(key));
        _receiver = receiver ?? throw new ArgumentNullException(nameof(receiver));
        _shortcutUrl = shortcutUrl ?? throw new ArgumentNullException(nameof(shortcutUrl));
        _onResult = onResult ?? throw new ArgumentNullException(nameof(onResult));
    }

    /// <summary>1回の接続を処理する（応答したら接続は閉じる前提）。</summary>
    /// <param name="connection">接続</param>
    /// <param name="remote">相手のアドレス</param>
    /// <param name="cancellationToken">中止</param>
    public async Task HandleAsync(Stream connection, IPAddress remote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(remote);
        if (!LanAddress.IsLocal(remote))
        {
            await WriteTextAsync(connection, 403, "同じ Wi-Fi（家庭内のネットワーク）からだけ送れます。", cancellationToken).ConfigureAwait(false);
            return;
        }

        var reader = new BufferedReader(connection);
        HttpRequestHead? head;
        try
        {
            head = await HttpRequestHead.ReadAsync(reader, PhoneImportLimits.MaxHeaderBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            await WriteTextAsync(connection, 400, "送られてきた内容を読めませんでした。", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (head is null)
        {
            return;
        }

        bool keyOk = PairingKey.Matches(_key(), head.Query.GetValueOrDefault("k"));
        switch (head.Path)
        {
            case PagePath when head.Method == "GET":
                await WritePageAsync(connection, keyOk, cancellationToken).ConfigureAwait(false);
                break;
            case UploadPath when head.Method == "POST":
                if (!keyOk)
                {
                    await WriteTextAsync(connection, 403, "合言葉が違います。PC の「スマホから取り込み」画面の QR コードを読み直すか、ショートカットの URL を新しくしてください。", cancellationToken).ConfigureAwait(false);
                    break;
                }

                await ReceiveAsync(connection, reader, head, cancellationToken).ConfigureAwait(false);
                break;
            case PagePath or UploadPath:
                await WriteTextAsync(connection, 405, "この方法では使えません。", cancellationToken).ConfigureAwait(false);
                break;
            default:
                await WriteTextAsync(connection, 404, "ページがありません。", cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private async Task WritePageAsync(Stream connection, bool keyOk, CancellationToken cancellationToken)
    {
        string html = keyOk
            ? UploadPage.Render($"{UploadPath}?k={_key()}", _shortcutUrl())
            : UploadPage.RenderInvalidKey();
        await WriteResponseAsync(connection, keyOk ? 200 : 403, "text/html; charset=utf-8", html, cancellationToken).ConfigureAwait(false);
    }

    private async Task ReceiveAsync(Stream connection, BufferedReader reader, HttpRequestHead head, CancellationToken cancellationToken)
    {
        string? boundary = head.MultipartBoundary;
        if (boundary is null)
        {
            await WriteTextAsync(connection, 415, "ファイルはフォーム形式（multipart/form-data）で送ってください。", cancellationToken).ConfigureAwait(false);
            return;
        }

        long? length = head.ContentLength;
        if (length is null && !head.IsChunked)
        {
            await WriteTextAsync(connection, 411, "送る大きさ（Content-Length）がわかりません。", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (length > PhoneImportLimits.MaxRequestBytes)
        {
            await WriteTextAsync(connection, 413, TooLargeMessage, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (head.ExpectsContinue)
        {
            await connection.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
            await connection.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        Stream body = head.IsChunked ? new ChunkedStream(reader) : new ContentLengthStream(reader, length!.Value);
        var multipart = new MultipartReader(new BufferedReader(body), boundary);
        var results = new List<PhoneImportResult>();
        int fileCount = 0;
        try
        {
            while (await multipart.ReadNextAsync(cancellationToken).ConfigureAwait(false) is { } section)
            {
                if (string.IsNullOrEmpty(section.FileName))
                {
                    continue;
                }

                fileCount++;
                if (!UploadFileName.IsAllowed(section.FileName))
                {
                    Add(results, new PhoneImportResult(_receiver.Now, section.FileName, null, false,
                        "この形式は受け付けません（m4a・wav・mp3・aac のみ）"));
                    continue;
                }

                PhoneImportResult? result = await SaveSectionAsync(multipart, section.FileName, cancellationToken).ConfigureAwait(false);
                if (result is null)
                {
                    await WriteTextAsync(connection, 413, TooLargeMessage, cancellationToken).ConfigureAwait(false);
                    return;
                }

                Add(results, result);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            await WriteTextAsync(connection, 400, "送信が途中で切れたか、内容を読めませんでした。もう一度送ってください。", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (fileCount == 0)
        {
            await WriteTextAsync(connection, 400, "ファイルが入っていません。", cancellationToken).ConfigureAwait(false);
            return;
        }

        string text = string.Join("\n", results.Select(r => $"{(r.Success ? "○" : "×")} {r.OriginalName}：{r.Message}"));
        await WriteTextAsync(connection, results.Any(r => r.Success) ? 200 : 422, text, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>ファイルの中身を保存する。大きすぎた場合は null。</summary>
    private async Task<PhoneImportResult?> SaveSectionAsync(MultipartReader multipart, string fileName, CancellationToken cancellationToken)
    {
        string temp = _receiver.CreateTempPath();
        try
        {
            ReadUntilResult copied;
            long size;
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                copied = await multipart.CopyBodyAsync(file, _maxFileBytes, cancellationToken).ConfigureAwait(false);
                size = file.Length;
            }

            if (copied == ReadUntilResult.TooLarge)
            {
                return null;
            }

            if (size == 0)
            {
                return new PhoneImportResult(_receiver.Now, fileName, null, false, "中身が空でした");
            }

            return _receiver.Process(temp, fileName);
        }
        finally
        {
            PhoneImportReceiver.TryDelete(temp);
        }
    }

    private void Add(List<PhoneImportResult> results, PhoneImportResult result)
    {
        results.Add(result);
        _onResult(result);
    }

    private const string TooLargeMessage = "ファイルが大きすぎます（1ファイル 500MB まで）。";

    private static Task WriteTextAsync(Stream connection, int status, string text, CancellationToken cancellationToken) =>
        WriteResponseAsync(connection, status, "text/plain; charset=utf-8", text, cancellationToken);

    /// <summary>応答を書く（毎回接続を閉じる）。</summary>
    public static async Task WriteResponseAsync(Stream connection, int status, string contentType, string body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        byte[] content = Encoding.UTF8.GetBytes(body);
        string head = $"HTTP/1.1 {status} {ReasonPhrase(status)}\r\n"
            + $"Content-Type: {contentType}\r\n"
            + $"Content-Length: {content.Length}\r\n"
            + "Cache-Control: no-store\r\n"
            + "X-Content-Type-Options: nosniff\r\n"
            + "Connection: close\r\n\r\n";
        await connection.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
        await connection.WriteAsync(content, cancellationToken).ConfigureAwait(false);
        await connection.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>状態コードの説明。</summary>
    public static string ReasonPhrase(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        411 => "Length Required",
        413 => "Payload Too Large",
        415 => "Unsupported Media Type",
        422 => "Unprocessable Content",
        _ => "Error",
    };
}
