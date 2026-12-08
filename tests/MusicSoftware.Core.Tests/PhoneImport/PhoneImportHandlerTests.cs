using System.Net;
using System.Text;
using MusicSoftware.Core.PhoneImport;

namespace MusicSoftware.Core.Tests.PhoneImport;

public sealed class PhoneImportHandlerTests : IDisposable
{
    private const string Key = "0123456789abcdef0123456789abcdef";
    private static readonly IPAddress Lan = IPAddress.Parse("192.168.1.20");
    private readonly TempFolder _temp = new();
    private readonly FakeConverter _converter = new();
    private readonly List<PhoneImportResult> _results = new();
    private readonly PhoneImportHandlerFactory _factory;

    public PhoneImportHandlerTests() => _factory = new PhoneImportHandlerFactory(_temp.Path, _converter, _results);

    public void Dispose() => _temp.Dispose();

    private async Task<string> Send(byte[] request, IPAddress? remote = null, long maxFile = 1024)
    {
        var conn = new FakeConnection(request);
        await _factory.Create(maxFile).HandleAsync(conn, remote ?? Lan, default);
        return conn.Response;
    }

    private Task<string> Send(string request, IPAddress? remote = null) => Send(Encoding.UTF8.GetBytes(request), remote);

    private static string Status(string response) => response.Split("\r\n")[0];

    [Fact]
    public void 作成_引数不正_例外()
    {
        var receiver = new PhoneImportReceiver(_temp.Path, _converter, p => p);
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRequestHandler(null!, receiver, () => "", _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRequestHandler(() => Key, null!, () => "", _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRequestHandler(() => Key, receiver, null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRequestHandler(() => Key, receiver, () => "", null!));
    }

    [Fact]
    public async Task 処理_null_例外()
    {
        PhoneImportRequestHandler h = _factory.Create(1);
        await Assert.ThrowsAsync<ArgumentNullException>(() => h.HandleAsync(null!, Lan, default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => h.HandleAsync(Stream.Null, null!, default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => PhoneImportRequestHandler.WriteResponseAsync(null!, 200, "t", "b", default));
    }

    [Fact]
    public async Task 家庭内以外から_403()
    {
        string res = await Send($"GET /?k={Key} HTTP/1.1\r\n\r\n", IPAddress.Parse("8.8.8.8"));
        Assert.Equal("HTTP/1.1 403 Forbidden", Status(res));
        Assert.Contains("同じ Wi-Fi", res);
    }

    [Fact]
    public async Task 読めないリクエスト_400() => Assert.Equal("HTTP/1.1 400 Bad Request", Status(await Send("garbage\r\n\r\n")));

    [Fact]
    public async Task すぐ閉じられた_何も返さない() => Assert.Equal(string.Empty, await Send(string.Empty));

    [Fact]
    public async Task 受け取りページ_合言葉が正しい_200()
    {
        string res = await Send($"GET /?k={Key} HTTP/1.1\r\n\r\n");
        Assert.Equal("HTTP/1.1 200 OK", Status(res));
        Assert.Contains("Content-Type: text/html; charset=utf-8", res);
        Assert.Contains("Connection: close", res);
        Assert.Contains($"/upload?k={Key}", res);
        Assert.Contains("http://pc.local:48321/upload", res);
    }

    [Theory]
    [InlineData("GET / HTTP/1.1")]
    [InlineData("GET /?k=wrong HTTP/1.1")]
    public async Task 受け取りページ_合言葉がない違う_403(string line)
    {
        string res = await Send(line + "\r\n\r\n");
        Assert.Equal("HTTP/1.1 403 Forbidden", Status(res));
        Assert.Contains("QR コードを読み直してください", res);
    }

    [Fact]
    public async Task 送信_合言葉が違う_403()
    {
        string res = await Send(Multipart.Request("/upload?k=bad", Multipart.Build(("file", "a.wav", "x"))));
        Assert.Equal("HTTP/1.1 403 Forbidden", Status(res));
        Assert.Empty(_results);
    }

    [Theory]
    [InlineData("GET /upload HTTP/1.1")]
    [InlineData("POST / HTTP/1.1")]
    public async Task 方法が違う_405(string line) => Assert.Equal("HTTP/1.1 405 Method Not Allowed", Status(await Send(line + "\r\n\r\n")));

    [Fact]
    public async Task ないページ_404() => Assert.Equal("HTTP/1.1 404 Not Found", Status(await Send("GET /favicon.ico HTTP/1.1\r\n\r\n")));

    [Fact]
    public async Task フォーム形式でない_415() =>
        Assert.Equal("HTTP/1.1 415 Unsupported Media Type", Status(await Send($"POST /upload?k={Key} HTTP/1.1\r\nContent-Type: audio/mp4\r\nContent-Length: 1\r\n\r\nx")));

    [Fact]
    public async Task 長さがわからない_411() =>
        Assert.Equal("HTTP/1.1 411 Length Required", Status(await Send(Multipart.Request($"/upload?k={Key}", Array.Empty<byte>(), includeLength: false))));

    [Fact]
    public async Task 全体が大きすぎる_413()
    {
        string req = $"POST /upload?k={Key} HTTP/1.1\r\nContent-Type: multipart/form-data; boundary=b\r\nContent-Length: {PhoneImportLimits.MaxRequestBytes + 1}\r\n\r\n";
        Assert.Equal("HTTP/1.1 413 Payload Too Large", Status(await Send(req)));
    }

    [Fact]
    public async Task 二つのファイル_変換と保存_200_結果を通知()
    {
        byte[] body = Multipart.Build(("memo", null, "テキスト"), ("file", "声.m4a", "AAA"), ("file", "ギター.wav", "WWW"));
        string res = await Send(Multipart.Request($"/upload?k={Key}", body, "Expect: 100-continue\r\n"));

        Assert.StartsWith("HTTP/1.1 100 Continue\r\n\r\nHTTP/1.1 200 OK", res);
        Assert.Contains("○ 声.m4a：入れました", res);
        Assert.Contains("○ ギター.wav：入れました", res);
        Assert.Equal(2, _results.Count);
        Assert.True(File.Exists(Path.Combine(_temp.Path, "声.wav")));
        Assert.Equal("WWW", File.ReadAllText(Path.Combine(_temp.Path, "ギター.wav")));
        Assert.Empty(Directory.GetFiles(_temp.Path, "*.part"));
    }

    [Fact]
    public async Task chunked形式でも受け取る()
    {
        byte[] body = Multipart.Chunk(Multipart.Build(("file", "c.mp3", new string('m', 100))), 17);
        string res = await Send(Multipart.Request($"/upload?k={Key}", body, "Transfer-Encoding: chunked\r\n", includeLength: false));
        Assert.Equal("HTTP/1.1 200 OK", Status(res));
        Assert.Equal(100, new FileInfo(Path.Combine(_temp.Path, "c.mp3")).Length);
    }

    [Fact]
    public async Task 受け付けない形式と空のファイルだけ_422()
    {
        byte[] body = Multipart.Build(("file", "virus.exe", "MZ"), ("file", "empty.wav", ""));
        string res = await Send(Multipart.Request($"/upload?k={Key}", body));
        Assert.Equal("HTTP/1.1 422 Unprocessable Content", Status(res));
        Assert.Contains("× virus.exe：この形式は受け付けません", res);
        Assert.Contains("× empty.wav：中身が空でした", res);
        Assert.Equal(2, _results.Count);
        Assert.Empty(Directory.GetFiles(_temp.Path));
    }

    [Fact]
    public async Task ファイルが入っていない_400()
    {
        byte[] body = Multipart.Build(("memo", null, "a"), ("file", "", "b"));
        string res = await Send(Multipart.Request($"/upload?k={Key}", body));
        Assert.Equal("HTTP/1.1 400 Bad Request", Status(res));
        Assert.Contains("ファイルが入っていません", res);
    }

    [Fact]
    public async Task ファイルが大きすぎる_413_一時ファイルを残さない()
    {
        byte[] body = Multipart.Build(("file", "big.wav", new string('b', 2000)));
        string res = await Send(Multipart.Request($"/upload?k={Key}", body), maxFile: 1000);
        Assert.Equal("HTTP/1.1 413 Payload Too Large", Status(res));
        Assert.Empty(Directory.GetFiles(_temp.Path));
        Assert.Empty(_results);
    }

    [Theory]
    [InlineData(true)] // 区切りの形が正しくない（InvalidDataException）
    [InlineData(false)] // 本文が途中で切れた（EndOfStreamException）
    public async Task 本文が正しくない_400(bool badForm)
    {
        byte[] body = badForm ? Encoding.UTF8.GetBytes("no boundary at all") : Multipart.Build(("file", "a.wav", "abc"));
        byte[] request = Multipart.Request($"/upload?k={Key}", body);
        if (!badForm)
        {
            // Content-Length より短いところで切る
            request = request[..^10];
        }

        string res = await Send(request);
        Assert.Equal("HTTP/1.1 400 Bad Request", Status(res));
        Assert.Contains("送信が途中で切れたか", res);
    }

    [Theory]
    [InlineData(200, "OK")]
    [InlineData(400, "Bad Request")]
    [InlineData(403, "Forbidden")]
    [InlineData(404, "Not Found")]
    [InlineData(405, "Method Not Allowed")]
    [InlineData(411, "Length Required")]
    [InlineData(413, "Payload Too Large")]
    [InlineData(415, "Unsupported Media Type")]
    [InlineData(422, "Unprocessable Content")]
    [InlineData(500, "Error")]
    public void 状態コードの説明(int status, string expected) => Assert.Equal(expected, PhoneImportRequestHandler.ReasonPhrase(status));
}

/// <summary>テスト用にハンドラーを作る。</summary>
internal sealed class PhoneImportHandlerFactory(string folder, FakeConverter converter, List<PhoneImportResult> results)
{
    public PhoneImportRequestHandler Create(long maxFile)
    {
        var receiver = new PhoneImportReceiver(folder, converter, _ => "入れました");
        return new PhoneImportRequestHandler(
            () => "0123456789abcdef0123456789abcdef",
            receiver,
            () => "http://pc.local:48321/upload?k=0123456789abcdef0123456789abcdef",
            results.Add,
            maxFile);
    }
}
