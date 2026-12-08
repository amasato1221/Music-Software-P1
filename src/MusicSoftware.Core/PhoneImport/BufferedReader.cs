using System.Text;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>区切りを探すときの結果。</summary>
public enum ReadUntilResult
{
    /// <summary>区切りが見つかった（区切りは読み捨て済み）</summary>
    Found,

    /// <summary>区切りより前に上限を超えた</summary>
    TooLarge,

    /// <summary>区切りの前にデータが終わった</summary>
    EndOfStream,
}

/// <summary>
/// ストリームを少しずつ読みながら、行や区切りを探す読み取り役。HTTP の先頭部分とファイル本体の切り出しに使う。
/// </summary>
public sealed class BufferedReader
{
    private readonly Stream _source;
    private readonly byte[] _buffer;
    private int _start;
    private int _end;
    private bool _eof;

    /// <summary>作成する。</summary>
    /// <param name="source">読み取り元</param>
    /// <param name="bufferSize">一度に読む大きさ</param>
    public BufferedReader(Stream source, int bufferSize = 64 * 1024)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        ArgumentOutOfRangeException.ThrowIfLessThan(bufferSize, 16);
        _buffer = new byte[bufferSize];
    }

    /// <summary>
    /// 1行（CRLF または LF まで）を読む。行末の改行は含めない。
    /// データが終わっていれば null、上限を超えたら InvalidDataException。
    /// </summary>
    public async Task<string?> ReadLineAsync(int maxBytes, CancellationToken cancellationToken)
    {
        using var line = new MemoryStream();
        ReadUntilResult result = await ReadUntilAsync("\n"u8.ToArray(), line, maxBytes, cancellationToken).ConfigureAwait(false);
        if (result == ReadUntilResult.TooLarge)
        {
            throw new InvalidDataException("行が長すぎます。");
        }

        if (result == ReadUntilResult.EndOfStream && line.Length == 0)
        {
            return null;
        }

        string text = Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length);
        return text.EndsWith('\r') ? text[..^1] : text;
    }

    /// <summary>
    /// 区切りが出てくるまでを sink へ書き出し、区切りは読み捨てる。
    /// </summary>
    /// <param name="delimiter">区切り（1バイト以上）</param>
    /// <param name="sink">書き出し先</param>
    /// <param name="maxBytes">書き出す上限（区切りを除く）</param>
    /// <param name="cancellationToken">中止</param>
    public async Task<ReadUntilResult> ReadUntilAsync(byte[] delimiter, Stream sink, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(delimiter);
        ArgumentNullException.ThrowIfNull(sink);
        if (delimiter.Length == 0 || delimiter.Length > _buffer.Length / 2)
        {
            throw new ArgumentException("区切りの長さが正しくありません。", nameof(delimiter));
        }

        long written = 0;
        while (true)
        {
            int available = _end - _start;
            int index = available >= delimiter.Length
                ? _buffer.AsSpan(_start, available).IndexOf(delimiter)
                : -1;
            if (index >= 0)
            {
                if (written + index > maxBytes)
                {
                    return ReadUntilResult.TooLarge;
                }

                await sink.WriteAsync(_buffer.AsMemory(_start, index), cancellationToken).ConfigureAwait(false);
                _start += index + delimiter.Length;
                return ReadUntilResult.Found;
            }

            // 区切りの途中かもしれない末尾（区切りの長さ-1）だけ残して書き出す
            int safe = _eof ? available : Math.Max(0, available - (delimiter.Length - 1));
            if (safe > 0)
            {
                if (written + safe > maxBytes)
                {
                    return ReadUntilResult.TooLarge;
                }

                await sink.WriteAsync(_buffer.AsMemory(_start, safe), cancellationToken).ConfigureAwait(false);
                written += safe;
                _start += safe;
            }

            if (_eof)
            {
                return ReadUntilResult.EndOfStream;
            }

            await FillAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 指定したバイト数を読む。途中でデータが終わったら、読めた分だけ返す。
    /// </summary>
    public async Task<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken)
    {
        if (_start == _end && !_eof)
        {
            await FillAsync(cancellationToken).ConfigureAwait(false);
        }

        int count = Math.Min(destination.Length, _end - _start);
        _buffer.AsMemory(_start, count).CopyTo(destination);
        _start += count;
        return count;
    }

    /// <summary>次の数バイトが指定の並びなら読み捨てて true。違えば何も読み捨てず false。</summary>
    public async Task<bool> TrySkipAsync(byte[] expected, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.Length > _buffer.Length / 2)
        {
            throw new ArgumentException("並びが長すぎます。", nameof(expected));
        }

        while (_end - _start < expected.Length && !_eof)
        {
            await FillAsync(cancellationToken).ConfigureAwait(false);
        }

        if (_end - _start < expected.Length || !_buffer.AsSpan(_start, expected.Length).SequenceEqual(expected))
        {
            return false;
        }

        _start += expected.Length;
        return true;
    }

    private async Task FillAsync(CancellationToken cancellationToken)
    {
        // 残りを先頭へ寄せてから続きを読む
        if (_start > 0)
        {
            Buffer.BlockCopy(_buffer, _start, _buffer, 0, _end - _start);
            _end -= _start;
            _start = 0;
        }

        int read = await _source.ReadAsync(_buffer.AsMemory(_end), cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            _eof = true;
        }

        _end += read;
    }
}
