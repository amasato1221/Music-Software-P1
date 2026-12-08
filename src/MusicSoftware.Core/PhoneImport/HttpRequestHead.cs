using System.Globalization;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>HTTP リクエストの先頭部分（リクエスト行とヘッダー）。</summary>
public sealed class HttpRequestHead
{
    private HttpRequestHead(string method, string path, IReadOnlyDictionary<string, string> query, IReadOnlyDictionary<string, string> headers)
    {
        Method = method;
        Path = path;
        Query = query;
        Headers = headers;
    }

    /// <summary>メソッド（GET・POST など、大文字）</summary>
    public string Method { get; }

    /// <summary>パス（例 /upload）</summary>
    public string Path { get; }

    /// <summary>クエリ文字列の値</summary>
    public IReadOnlyDictionary<string, string> Query { get; }

    /// <summary>ヘッダー（名前の大文字小文字は区別しない）</summary>
    public IReadOnlyDictionary<string, string> Headers { get; }

    /// <summary>Content-Length の値。ないか正しくなければ null。</summary>
    public long? ContentLength =>
        Headers.TryGetValue("Content-Length", out string? v)
        && long.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : null;

    /// <summary>本文が chunked 形式で送られてくるか。</summary>
    public bool IsChunked =>
        Headers.TryGetValue("Transfer-Encoding", out string? v) && v.Contains("chunked", StringComparison.OrdinalIgnoreCase);

    /// <summary>「100 Continue」を待っているか。</summary>
    public bool ExpectsContinue =>
        Headers.TryGetValue("Expect", out string? v) && v.Trim().Equals("100-continue", StringComparison.OrdinalIgnoreCase);

    /// <summary>multipart/form-data の区切り文字列。multipart でなければ null。</summary>
    public string? MultipartBoundary
    {
        get
        {
            if (!Headers.TryGetValue("Content-Type", out string? type))
            {
                return null;
            }

            string[] parts = type.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || !parts[0].Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            foreach (string p in parts.Skip(1))
            {
                if (p.StartsWith("boundary=", StringComparison.OrdinalIgnoreCase))
                {
                    string b = p["boundary=".Length..].Trim('"');
                    return b.Length is > 0 and <= 200 ? b : null;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// ストリームから先頭部分を読む。接続がすぐ閉じられた場合は null。
    /// 形が正しくない・長すぎる場合は InvalidDataException。
    /// </summary>
    public static async Task<HttpRequestHead?> ReadAsync(BufferedReader reader, int maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        string? requestLine = await reader.ReadLineAsync(maxBytes, cancellationToken).ConfigureAwait(false);
        if (requestLine is null)
        {
            return null;
        }

        int used = requestLine.Length;
        string[] parts = requestLine.Split(' ');
        if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal) || !parts[1].StartsWith('/'))
        {
            throw new InvalidDataException("リクエスト行が正しくありません。");
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            string? line = await reader.ReadLineAsync(maxBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("ヘッダーの途中で切れました。");
            if (line.Length == 0)
            {
                break;
            }

            used += line.Length;
            if (used > maxBytes)
            {
                throw new InvalidDataException("ヘッダーが長すぎます。");
            }

            int colon = line.IndexOf(':');
            if (colon <= 0)
            {
                throw new InvalidDataException("ヘッダーが正しくありません。");
            }

            headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        string target = parts[1];
        int q = target.IndexOf('?');
        string path = q >= 0 ? target[..q] : target;
        var query = ParseQuery(q >= 0 ? target[(q + 1)..] : string.Empty);
        return new HttpRequestHead(parts[0].ToUpperInvariant(), path, query, headers);
    }

    /// <summary>クエリ文字列（a=1&amp;b=2）を読む。同じ名前は後のものを使う。</summary>
    public static IReadOnlyDictionary<string, string> ParseQuery(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string name = Decode(eq >= 0 ? pair[..eq] : pair);
            string value = eq >= 0 ? Decode(pair[(eq + 1)..]) : string.Empty;
            result[name] = value;
        }

        return result;
    }

    private static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
}
