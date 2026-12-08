using System.Globalization;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>読み取り専用ストリームの共通部分。</summary>
public abstract class ReadOnlyBodyStream : Stream
{
    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
}

/// <summary>Content-Length で長さが決まった本文。</summary>
public sealed class ContentLengthStream : ReadOnlyBodyStream
{
    private readonly BufferedReader _reader;
    private long _remaining;

    /// <summary>作成する。</summary>
    public ContentLengthStream(BufferedReader reader, long length)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _remaining = length;
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_remaining == 0 || buffer.Length == 0)
        {
            return 0;
        }

        int want = (int)Math.Min(buffer.Length, _remaining);
        int read = await _reader.ReadAsync(buffer[..want], cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            throw new EndOfStreamException("送信が途中で切れました。");
        }

        _remaining -= read;
        return read;
    }
}

/// <summary>chunked 形式（長さ＋データの繰り返し）の本文。</summary>
public sealed class ChunkedStream : ReadOnlyBodyStream
{
    private static readonly byte[] CrLf = "\r\n"u8.ToArray();
    private readonly BufferedReader _reader;
    private long _chunkRemaining;
    private bool _done;

    /// <summary>作成する。</summary>
    public ChunkedStream(BufferedReader reader)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0)
        {
            return 0;
        }

        if (_chunkRemaining == 0 && !_done)
        {
            await StartChunkAsync(cancellationToken).ConfigureAwait(false);
        }

        if (_done)
        {
            return 0;
        }

        int want = (int)Math.Min(buffer.Length, _chunkRemaining);
        int read = await _reader.ReadAsync(buffer[..want], cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            throw new EndOfStreamException("送信が途中で切れました。");
        }

        _chunkRemaining -= read;
        if (_chunkRemaining == 0 && !await _reader.TrySkipAsync(CrLf, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidDataException("chunked の区切りが正しくありません。");
        }

        return read;
    }

    private async Task StartChunkAsync(CancellationToken cancellationToken)
    {
        string line = await _reader.ReadLineAsync(256, cancellationToken).ConfigureAwait(false)
            ?? throw new EndOfStreamException("送信が途中で切れました。");
        int semicolon = line.IndexOf(';');
        string hex = (semicolon >= 0 ? line[..semicolon] : line).Trim();
        if (!long.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out long size) || size < 0)
        {
            throw new InvalidDataException("chunked の長さが正しくありません。");
        }

        if (size > 0)
        {
            _chunkRemaining = size;
            return;
        }

        // 最後のチャンク。トレーラーを空行まで読み捨てる
        _done = true;
        while (true)
        {
            string? trailer = await _reader.ReadLineAsync(PhoneImportLimits.MaxHeaderBytes, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(trailer))
            {
                return;
            }
        }
    }
}
