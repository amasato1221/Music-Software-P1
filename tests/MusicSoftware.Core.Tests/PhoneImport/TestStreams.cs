using System.Text;

namespace MusicSoftware.Core.Tests.PhoneImport;

/// <summary>1回の読み取りで少しずつしか返さないストリーム（区切りが読み取りの境目をまたぐ場合を試す）。</summary>
internal sealed class TrickleStream(byte[] data, int chunk = 1) : MemoryStream(data)
{
    public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, chunk));

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);
}

/// <summary>読み取りは input から、書き込みは Output へ行う接続の代わり。</summary>
internal sealed class FakeConnection : Stream
{
    private readonly Stream _input;

    public FakeConnection(byte[] input) => _input = new MemoryStream(input);

    public FakeConnection(string input) : this(Encoding.UTF8.GetBytes(input))
    {
    }

    public MemoryStream Output { get; } = new();

    public string Response => Encoding.UTF8.GetString(Output.ToArray());

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => _input.Read(buffer, offset, count);

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => Output.Write(buffer, offset, count);
}

/// <summary>テスト用の一時フォルダ。</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Path);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "phone-import-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>変換を記録する（中身に "converted:" を付けて書く）。Fail なら例外。</summary>
internal sealed class FakeConverter : MusicSoftware.Core.PhoneImport.IAudioFileConverter
{
    public List<(string Source, string Destination)> Calls { get; } = new();

    public bool Fail { get; set; }

    public void ConvertToWav(string source, string destination)
    {
        Calls.Add((source, destination));
        if (Fail)
        {
            throw new InvalidDataException("変換できない形式");
        }

        File.WriteAllText(destination, "converted:" + File.ReadAllText(source));
    }
}

/// <summary>multipart/form-data の本文を作る。</summary>
internal static class Multipart
{
    public const string Boundary = "----testboundary123";

    public static byte[] Build(params (string Name, string? FileName, string Content)[] parts)
    {
        var sb = new StringBuilder();
        foreach (var (name, fileName, content) in parts)
        {
            sb.Append("--").Append(Boundary).Append("\r\n");
            sb.Append("Content-Disposition: form-data; name=\"").Append(name).Append('"');
            if (fileName is not null)
            {
                sb.Append("; filename=\"").Append(fileName).Append('"');
            }

            sb.Append("\r\nContent-Type: application/octet-stream\r\n\r\n");
            sb.Append(content).Append("\r\n");
        }

        sb.Append("--").Append(Boundary).Append("--\r\n");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public static byte[] Request(string target, byte[] body, string? extraHeaders = null, bool includeLength = true)
    {
        string head = $"POST {target} HTTP/1.1\r\nHost: pc\r\nContent-Type: multipart/form-data; boundary={Boundary}\r\n"
            + (includeLength ? $"Content-Length: {body.Length}\r\n" : string.Empty)
            + (extraHeaders ?? string.Empty)
            + "\r\n";
        return Encoding.UTF8.GetBytes(head).Concat(body).ToArray();
    }

    public static byte[] Chunk(byte[] body, int size)
    {
        var ms = new MemoryStream();
        for (int i = 0; i < body.Length; i += size)
        {
            int n = Math.Min(size, body.Length - i);
            ms.Write(Encoding.ASCII.GetBytes($"{n:x};ext=1\r\n"));
            ms.Write(body, i, n);
            ms.Write("\r\n"u8);
        }

        ms.Write("0\r\nX-Trailer: a\r\n\r\n"u8);
        return ms.ToArray();
    }
}
