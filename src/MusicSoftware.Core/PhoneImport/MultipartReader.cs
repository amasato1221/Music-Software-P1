using System.Text;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>multipart/form-data の1つの部分の見出し。</summary>
/// <param name="Name">フォームの項目名</param>
/// <param name="FileName">ファイル名（ファイルでなければ null）</param>
public sealed record MultipartSection(string? Name, string? FileName);

/// <summary>
/// multipart/form-data の本文を、ファイルを丸ごとメモリに載せずに少しずつ読む。
/// ReadNextAsync で部分の見出しを読み、CopyBodyAsync で中身を書き出す（読まなければ次の ReadNextAsync で読み捨てる）。
/// </summary>
public sealed class MultipartReader
{
    private static readonly byte[] CrLf = "\r\n"u8.ToArray();
    private static readonly byte[] DashDash = "--"u8.ToArray();
    private readonly BufferedReader _reader;
    private readonly byte[] _firstBoundary;
    private readonly byte[] _delimiter;
    private bool _started;
    private bool _inBody;
    private bool _finished;

    /// <summary>作成する。</summary>
    /// <param name="reader">本文の読み取り役</param>
    /// <param name="boundary">区切り文字列（Content-Type の boundary）</param>
    public MultipartReader(BufferedReader reader, string boundary)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        ArgumentException.ThrowIfNullOrEmpty(boundary);
        _firstBoundary = Encoding.ASCII.GetBytes("--" + boundary);
        _delimiter = Encoding.ASCII.GetBytes("\r\n--" + boundary);
    }

    /// <summary>次の部分の見出しを読む。もう部分がなければ null。形が正しくなければ InvalidDataException。</summary>
    public async Task<MultipartSection?> ReadNextAsync(CancellationToken cancellationToken)
    {
        if (_finished)
        {
            return null;
        }

        if (!_started)
        {
            _started = true;
            ReadUntilResult first = await _reader.ReadUntilAsync(_firstBoundary, Stream.Null, PhoneImportLimits.MaxHeaderBytes, cancellationToken).ConfigureAwait(false);
            if (first != ReadUntilResult.Found)
            {
                throw new InvalidDataException("フォームの区切りが見つかりません。");
            }
        }
        else if (_inBody)
        {
            await CopyBodyAsync(Stream.Null, long.MaxValue, cancellationToken).ConfigureAwait(false);
        }

        if (await _reader.TrySkipAsync(DashDash, cancellationToken).ConfigureAwait(false))
        {
            _finished = true;
            return null;
        }

        if (!await _reader.TrySkipAsync(CrLf, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidDataException("フォームの区切りの後が正しくありません。");
        }

        string? name = null;
        string? fileName = null;
        while (true)
        {
            string line = await _reader.ReadLineAsync(PhoneImportLimits.MaxHeaderBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("フォームの見出しの途中で切れました。");
            if (line.Length == 0)
            {
                break;
            }

            int colon = line.IndexOf(':');
            if (colon > 0 && line[..colon].Trim().Equals("Content-Disposition", StringComparison.OrdinalIgnoreCase))
            {
                IReadOnlyDictionary<string, string> p = ParseParameters(line[(colon + 1)..]);
                name = p.GetValueOrDefault("name");
                fileName = p.TryGetValue("filename*", out string? extended) ? DecodeExtended(extended) : p.GetValueOrDefault("filename");
            }
        }

        _inBody = true;
        return new MultipartSection(name, fileName);
    }

    /// <summary>
    /// 今の部分の中身を書き出す。上限を超えたら TooLarge を返す（その後は読み続けられない）。
    /// </summary>
    public async Task<ReadUntilResult> CopyBodyAsync(Stream sink, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sink);
        if (!_inBody)
        {
            throw new InvalidOperationException("部分の見出しを先に読んでください。");
        }

        ReadUntilResult result = await _reader.ReadUntilAsync(_delimiter, sink, maxBytes, cancellationToken).ConfigureAwait(false);
        if (result == ReadUntilResult.EndOfStream)
        {
            throw new InvalidDataException("フォームの終わりが見つかりません（送信が途中で切れました）。");
        }

        if (result == ReadUntilResult.Found)
        {
            _inBody = false;
        }

        return result;
    }

    /// <summary>
    /// Content-Disposition の値（form-data; name="file"; filename="a.m4a"）を読む。名前は小文字にする。
    /// 引用符の中の ; は区切りとみなさない。
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParseParameters(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = new List<string>();
        var current = new StringBuilder();
        bool quoted = false;
        foreach (char c in value)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }

            if (c == ';' && !quoted)
            {
                parts.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        parts.Add(current.ToString());
        foreach (string part in parts)
        {
            int eq = part.IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            string key = part[..eq].Trim().ToLowerInvariant();
            string v = part[(eq + 1)..].Trim();
            if (v.Length >= 2 && v[0] == '"' && v[^1] == '"')
            {
                v = v[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal).Replace("%22", "\"", StringComparison.Ordinal);
            }

            result[key] = v;
        }

        return result;
    }

    /// <summary>filename* の値（UTF-8''%E9%8C%B2.m4a）を読む。形が違えばそのまま返す。</summary>
    public static string DecodeExtended(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        int first = value.IndexOf('\'');
        int second = first >= 0 ? value.IndexOf('\'', first + 1) : -1;
        if (second < 0)
        {
            return value;
        }

        return Uri.UnescapeDataString(value[(second + 1)..]);
    }
}
