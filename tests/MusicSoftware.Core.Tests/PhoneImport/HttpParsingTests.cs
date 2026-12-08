using System.Text;
using MusicSoftware.Core.PhoneImport;

namespace MusicSoftware.Core.Tests.PhoneImport;

public class BufferedReaderTests
{
    private static BufferedReader Reader(string text, int chunk = 1024, int bufferSize = 64) =>
        new(new TrickleStream(Encoding.UTF8.GetBytes(text), chunk), bufferSize);

    [Fact]
    public void 作成_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new BufferedReader(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BufferedReader(new MemoryStream(), 15));
    }

    [Fact]
    public async Task 行を読む_CRLFとLF_最後の行_終わりはnull()
    {
        BufferedReader r = Reader("一行目\r\n二行目\n三行目", chunk: 1);
        Assert.Equal("一行目", await r.ReadLineAsync(100, default));
        Assert.Equal("二行目", await r.ReadLineAsync(100, default));
        Assert.Equal("三行目", await r.ReadLineAsync(100, default));
        Assert.Null(await r.ReadLineAsync(100, default));
    }

    [Fact]
    public async Task 行が長すぎる_例外()
    {
        BufferedReader r = Reader("0123456789\r\n");
        await Assert.ThrowsAsync<InvalidDataException>(() => r.ReadLineAsync(5, default));
    }

    [Fact]
    public async Task 区切りまで_読み取りの境目をまたいでも見つける()
    {
        BufferedReader r = Reader("abcdefghij--XYZ--rest", chunk: 3, bufferSize: 16);
        var sink = new MemoryStream();
        Assert.Equal(ReadUntilResult.Found, await r.ReadUntilAsync("--XYZ--"u8.ToArray(), sink, 100, default));
        Assert.Equal("abcdefghij", Encoding.UTF8.GetString(sink.ToArray()));
        var rest = new List<byte>();
        var buf = new byte[10];
        int n;
        while ((n = await r.ReadAsync(buf, default)) > 0)
        {
            rest.AddRange(buf.Take(n));
        }

        Assert.Equal("rest", Encoding.UTF8.GetString(rest.ToArray()));
    }

    [Fact]
    public async Task 区切りまで_長いデータを何度も書き出す()
    {
        string data = new string('a', 1000) + "|END|";
        BufferedReader r = Reader(data, chunk: 7, bufferSize: 32);
        var sink = new MemoryStream();
        Assert.Equal(ReadUntilResult.Found, await r.ReadUntilAsync("|END|"u8.ToArray(), sink, 1000, default));
        Assert.Equal(1000, sink.Length);
    }

    [Theory]
    [InlineData("abcdef|", 5)] // 見つかった時点で上限を超える
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789|", 10)] // 書き出しの途中で上限を超える
    public async Task 区切りまで_上限を超える(string text, long max)
    {
        BufferedReader r = Reader(text, bufferSize: 16);
        Assert.Equal(ReadUntilResult.TooLarge, await r.ReadUntilAsync("|"u8.ToArray(), Stream.Null, max, default));
    }

    [Fact]
    public async Task 区切りまで_見つからずに終わる()
    {
        BufferedReader r = Reader("abc");
        var sink = new MemoryStream();
        Assert.Equal(ReadUntilResult.EndOfStream, await r.ReadUntilAsync("|"u8.ToArray(), sink, 100, default));
        Assert.Equal("abc", Encoding.UTF8.GetString(sink.ToArray()));
    }

    [Fact]
    public async Task 区切りまで_引数不正_例外()
    {
        BufferedReader r = Reader("abc", bufferSize: 16);
        await Assert.ThrowsAsync<ArgumentNullException>(() => r.ReadUntilAsync(null!, Stream.Null, 1, default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => r.ReadUntilAsync("a"u8.ToArray(), null!, 1, default));
        await Assert.ThrowsAsync<ArgumentException>(() => r.ReadUntilAsync(Array.Empty<byte>(), Stream.Null, 1, default));
        await Assert.ThrowsAsync<ArgumentException>(() => r.ReadUntilAsync(new byte[9], Stream.Null, 1, default));
    }

    [Fact]
    public async Task 読み飛ばし_一致_不一致_足りない()
    {
        BufferedReader r = Reader("--ab", chunk: 1, bufferSize: 16);
        Assert.False(await r.TrySkipAsync("\r\n"u8.ToArray(), default));
        Assert.True(await r.TrySkipAsync("--"u8.ToArray(), default));
        Assert.False(await r.TrySkipAsync("abc"u8.ToArray(), default));
        Assert.True(await r.TrySkipAsync("ab"u8.ToArray(), default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => r.TrySkipAsync(null!, default));
        await Assert.ThrowsAsync<ArgumentException>(() => r.TrySkipAsync(new byte[9], default));
    }
}

public class HttpRequestHeadTests
{
    private static Task<HttpRequestHead?> Parse(string text, int max = 4096) =>
        HttpRequestHead.ReadAsync(new BufferedReader(new MemoryStream(Encoding.UTF8.GetBytes(text))), max, default);

    [Fact]
    public async Task 読む_メソッド_パス_クエリ_ヘッダー()
    {
        HttpRequestHead? h = await Parse("post /upload?k=abc&x=1 HTTP/1.1\r\nHost: pc\r\ncontent-length: 12\r\nX-Empty:\r\n\r\nBODY");
        Assert.NotNull(h);
        Assert.Equal("POST", h.Method);
        Assert.Equal("/upload", h.Path);
        Assert.Equal("abc", h.Query["k"]);
        Assert.Equal("1", h.Query["x"]);
        Assert.Equal("pc", h.Headers["HOST"]);
        Assert.Equal(12, h.ContentLength);
        Assert.Equal(string.Empty, h.Headers["x-empty"]);
    }

    [Fact]
    public async Task クエリなし()
    {
        HttpRequestHead? h = await Parse("GET / HTTP/1.0\r\n\r\n");
        Assert.Equal("/", h!.Path);
        Assert.Empty(h.Query);
    }

    [Fact]
    public async Task すぐ閉じられた_null() => Assert.Null(await Parse(string.Empty));

    [Theory]
    [InlineData("GET /\r\n\r\n")] // 部分が足りない
    [InlineData("GET / HTTP/1.1 x\r\n\r\n")] // 部分が多い
    [InlineData("GET / FTP/1.1\r\n\r\n")] // HTTP でない
    [InlineData("GET index HTTP/1.1\r\n\r\n")] // パスが / で始まらない
    [InlineData("GET / HTTP/1.1\r\nNoColon\r\n\r\n")] // ヘッダーにコロンがない
    [InlineData("GET / HTTP/1.1\r\n: value\r\n\r\n")] // ヘッダー名が空
    [InlineData("GET / HTTP/1.1\r\nHost: pc\r\n")] // ヘッダーの途中で切れた
    public async Task 形が正しくない_例外(string text) => await Assert.ThrowsAsync<InvalidDataException>(() => Parse(text));

    [Fact]
    public async Task ヘッダー全体が長すぎる_例外() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Parse("GET / HTTP/1.1\r\nA: 0123456789\r\nB: 0123456789\r\n\r\n", max: 30));

    [Theory]
    [InlineData("Content-Length: 5", 5L)]
    [InlineData("Content-Length: -5", null)]
    [InlineData("Content-Length: abc", null)]
    [InlineData("X: 1", null)]
    public async Task 本文の長さ(string header, long? expected) =>
        Assert.Equal(expected, (await Parse($"POST / HTTP/1.1\r\n{header}\r\n\r\n"))!.ContentLength);

    [Theory]
    [InlineData("Transfer-Encoding: Chunked", true)]
    [InlineData("Transfer-Encoding: gzip", false)]
    [InlineData("X: 1", false)]
    public async Task chunked形式か(string header, bool expected) =>
        Assert.Equal(expected, (await Parse($"POST / HTTP/1.1\r\n{header}\r\n\r\n"))!.IsChunked);

    [Theory]
    [InlineData("Expect: 100-Continue", true)]
    [InlineData("Expect: something", false)]
    [InlineData("X: 1", false)]
    public async Task 続行待ちか(string header, bool expected) =>
        Assert.Equal(expected, (await Parse($"POST / HTTP/1.1\r\n{header}\r\n\r\n"))!.ExpectsContinue);

    [Theory]
    [InlineData("Content-Type: multipart/form-data; boundary=abc", "abc")]
    [InlineData("Content-Type: Multipart/Form-Data; charset=utf-8; BOUNDARY=\"q b\"", "q b")]
    [InlineData("Content-Type: multipart/form-data; boundary=\"\"", null)]
    [InlineData("Content-Type: multipart/form-data", null)]
    [InlineData("Content-Type: text/plain; boundary=abc", null)]
    [InlineData("Content-Type: ;", null)]
    [InlineData("X: 1", null)]
    public async Task フォームの区切り(string header, string? expected) =>
        Assert.Equal(expected, (await Parse($"POST / HTTP/1.1\r\n{header}\r\n\r\n"))!.MultipartBoundary);

    [Fact]
    public async Task フォームの区切り_長すぎる_null() =>
        Assert.Null((await Parse($"POST / HTTP/1.1\r\nContent-Type: multipart/form-data; boundary={new string('a', 201)}\r\n\r\n"))!.MultipartBoundary);

    [Fact]
    public void クエリ_値なし_プラスと百分率_重複は後勝ち()
    {
        IReadOnlyDictionary<string, string> q = HttpRequestHead.ParseQuery("flag&name=a+b%E3%81%82&k=1&k=2&&bad=%zz");
        Assert.Equal(string.Empty, q["flag"]);
        Assert.Equal("a bあ", q["name"]);
        Assert.Equal("2", q["k"]);
        Assert.Equal("%zz", q["bad"]);
        Assert.Throws<ArgumentNullException>(() => HttpRequestHead.ParseQuery(null!));
    }

    [Fact]
    public async Task 読む_null_例外() =>
        await Assert.ThrowsAsync<ArgumentNullException>(() => HttpRequestHead.ReadAsync(null!, 10, default));
}

public class BodyStreamTests
{
    private static BufferedReader Reader(string text) => new(new MemoryStream(Encoding.ASCII.GetBytes(text)));

    [Fact]
    public async Task 長さ指定_その長さだけ読む()
    {
        var s = new ContentLengthStream(Reader("hello world"), 5);
        var buf = new byte[20];
        Assert.Equal(0, await s.ReadAsync(Memory<byte>.Empty));
        int n = await s.ReadAsync(buf.AsMemory());
        Assert.Equal("hello", Encoding.ASCII.GetString(buf, 0, n));
        Assert.Equal(0, await s.ReadAsync(buf.AsMemory()));
    }

    [Fact]
    public async Task 長さ指定_途中で切れた_例外()
    {
        var s = new ContentLengthStream(Reader("abc"), 10);
        var buf = new byte[20];
        Assert.Equal(3, await s.ReadAsync(buf, 0, 20));
        await Assert.ThrowsAsync<EndOfStreamException>(() => s.ReadAsync(buf, 0, 20));
    }

    [Fact]
    public void 長さ指定_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new ContentLengthStream(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ContentLengthStream(Reader(""), -1));
    }

    [Fact]
    public void 読み取り専用_同期読み取り_対応しない操作()
    {
        var s = new ContentLengthStream(Reader("xyz"), 3);
        Assert.True(s.CanRead);
        Assert.False(s.CanSeek);
        Assert.False(s.CanWrite);
        s.Flush();
        var buf = new byte[3];
        Assert.Equal(3, s.Read(buf, 0, 3));
        Assert.Throws<NotSupportedException>(() => s.Length);
        Assert.Throws<NotSupportedException>(() => s.Position);
        Assert.Throws<NotSupportedException>(() => s.Position = 0);
        Assert.Throws<NotSupportedException>(() => s.Seek(0, SeekOrigin.Begin));
        Assert.Throws<NotSupportedException>(() => s.SetLength(0));
        Assert.Throws<NotSupportedException>(() => s.Write(buf, 0, 1));
    }

    [Fact]
    public async Task chunked_つなげて読む_トレーラーを読み捨てる()
    {
        var s = new ChunkedStream(Reader("5;x=1\r\nhello\r\n6\r\n world\r\n0\r\nT: 1\r\n\r\n"));
        var all = new MemoryStream();
        await s.CopyToAsync(all, 3);
        Assert.Equal("hello world", Encoding.ASCII.GetString(all.ToArray()));
        Assert.Equal(0, await s.ReadAsync(new byte[4].AsMemory()));
        Assert.Equal(0, await s.ReadAsync(Memory<byte>.Empty));
    }

    [Fact]
    public async Task chunked_トレーラーなしで終わる()
    {
        var s = new ChunkedStream(Reader("0\r\n"));
        Assert.Equal(0, await s.ReadAsync(new byte[4].AsMemory()));
    }

    [Theory]
    [InlineData("zz\r\nabc\r\n0\r\n\r\n", typeof(InvalidDataException))] // 長さが16進でない
    [InlineData("FFFFFFFFFFFFFFFF\r\nabc", typeof(InvalidDataException))] // 長さが負になる
    [InlineData("3\r\nabcXX0\r\n\r\n", typeof(InvalidDataException))] // データの後に改行がない
    [InlineData("", typeof(EndOfStreamException))] // 長さの行がない
    [InlineData("5\r\nab", typeof(EndOfStreamException))] // データの途中で切れた
    public async Task chunked_正しくない_例外(string text, Type expected)
    {
        var s = new ChunkedStream(Reader(text));
        Exception ex = await Record.ExceptionAsync(() => s.CopyToAsync(Stream.Null));
        Assert.IsType(expected, ex);
    }

    [Fact]
    public void chunked_null_例外() => Assert.Throws<ArgumentNullException>(() => new ChunkedStream(null!));
}

public class MultipartReaderTests
{
    private static MultipartReader Reader(byte[] body, int chunk = 1024) =>
        new(new BufferedReader(new TrickleStream(body, chunk), 64), Multipart.Boundary);

    [Fact]
    public async Task 複数の部分を読む_読まなかった中身は読み捨てる()
    {
        byte[] body = Encoding.UTF8.GetBytes("preamble\r\n").Concat(Multipart.Build(
            ("note", null, "メモ"),
            ("file", "録音.m4a", new string('x', 300)),
            ("file", "b.wav", "BBBB"))).ToArray();
        MultipartReader r = Reader(body, chunk: 5);

        MultipartSection? s1 = await r.ReadNextAsync(default);
        Assert.Equal(new MultipartSection("note", null), s1);

        MultipartSection? s2 = await r.ReadNextAsync(default);
        Assert.Equal("録音.m4a", s2!.FileName);

        MultipartSection? s3 = await r.ReadNextAsync(default); // s2 の中身は読み捨て
        Assert.Equal("b.wav", s3!.FileName);
        var sink = new MemoryStream();
        Assert.Equal(ReadUntilResult.Found, await r.CopyBodyAsync(sink, 100, default));
        Assert.Equal("BBBB", Encoding.UTF8.GetString(sink.ToArray()));

        Assert.Null(await r.ReadNextAsync(default));
        Assert.Null(await r.ReadNextAsync(default));
    }

    [Fact]
    public async Task 拡張ファイル名と他の見出し()
    {
        string text = $"--{Multipart.Boundary}\r\nContent-Type: audio/mp4\r\nX-Bad-Line\r\nContent-Disposition: form-data; name=\"file\"; filename=\"x.m4a\"; filename*=UTF-8''%E9%8C%B2%E9%9F%B3.m4a\r\n\r\nDATA\r\n--{Multipart.Boundary}--";
        MultipartReader r = Reader(Encoding.UTF8.GetBytes(text));
        MultipartSection? s = await r.ReadNextAsync(default);
        Assert.Equal("録音.m4a", s!.FileName);
    }

    [Theory]
    [InlineData("no boundary here")] // 区切りがない
    [InlineData("--" + Multipart.Boundary + "XX")] // 区切りの後が改行でも -- でもない
    [InlineData("--" + Multipart.Boundary + "\r\nContent-Disposition: form-data")] // 見出しの途中で切れた
    public async Task 見出しが正しくない_例外(string text) =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Reader(Encoding.UTF8.GetBytes(text)).ReadNextAsync(default));

    [Fact]
    public async Task 中身の終わりがない_例外()
    {
        MultipartReader r = Reader(Encoding.UTF8.GetBytes($"--{Multipart.Boundary}\r\nContent-Disposition: form-data; name=\"a\"\r\n\r\nDATA..."));
        await r.ReadNextAsync(default);
        await Assert.ThrowsAsync<InvalidDataException>(() => r.CopyBodyAsync(Stream.Null, 100, default));
    }

    [Fact]
    public async Task 中身が上限を超える()
    {
        MultipartReader r = Reader(Multipart.Build(("file", "a.wav", new string('z', 500))));
        await r.ReadNextAsync(default);
        Assert.Equal(ReadUntilResult.TooLarge, await r.CopyBodyAsync(Stream.Null, 100, default));
    }

    [Fact]
    public async Task 見出しより先に中身を読む_例外()
    {
        MultipartReader r = Reader(Multipart.Build(("a", null, "1")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => r.CopyBodyAsync(Stream.Null, 1, default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => r.CopyBodyAsync(null!, 1, default));
    }

    [Fact]
    public void 作成_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new MultipartReader(null!, "b"));
        Assert.Throws<ArgumentException>(() => new MultipartReader(new BufferedReader(new MemoryStream()), ""));
    }

    [Fact]
    public void 見出しの値を読む()
    {
        IReadOnlyDictionary<string, string> p = MultipartReader.ParseParameters(" form-data; Name=\"a;b\"; filename=\"say \\\"hi\\\" %22x%22.m4a\"; plain=raw ; =x; q=\"");
        Assert.Equal("a;b", p["name"]);
        Assert.Equal("say \"hi\" \"x\".m4a", p["filename"]);
        Assert.Equal("raw", p["plain"]);
        Assert.Equal("\"", p["q"]);
        Assert.False(p.ContainsKey("form-data"));
        Assert.Throws<ArgumentNullException>(() => MultipartReader.ParseParameters(null!));
    }

    [Theory]
    [InlineData("UTF-8''%E3%81%82.wav", "あ.wav")]
    [InlineData("UTF-8'ja'a%20b.wav", "a b.wav")]
    [InlineData("noquote.wav", "noquote.wav")]
    [InlineData("one'quote.wav", "one'quote.wav")]
    public void 拡張ファイル名を読む(string value, string expected) => Assert.Equal(expected, MultipartReader.DecodeExtended(value));

    [Fact]
    public void 拡張ファイル名_null_例外() => Assert.Throws<ArgumentNullException>(() => MultipartReader.DecodeExtended(null!));
}
