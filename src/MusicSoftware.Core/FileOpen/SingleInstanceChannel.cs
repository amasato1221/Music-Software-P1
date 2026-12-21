using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace MusicSoftware.Core.FileOpen;

/// <summary>
/// アプリを1つだけ起動するための仕組み。最初に起動したアプリが名前付きミューテックスを作り、名前付きパイプで待ち受ける。
/// 2つ目に起動したアプリは開くファイルをパイプで渡して終了する（<see cref="TrySend"/>）。
/// パイプは今のユーザーだけがつなげる（<see cref="PipeOptions.CurrentUserOnly"/>）。
/// </summary>
public sealed class SingleInstanceChannel : IDisposable
{
    /// <summary>待ち受けに失敗したとき、次に試すまでの間</summary>
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(200);

    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cancel = new();
    private Task? _listening;
    private bool _disposed;

    private SingleInstanceChannel(Mutex mutex, string pipeName)
    {
        _mutex = mutex;
        _pipeName = pipeName;
    }

    /// <summary>アプリの置き場所とユーザーから、ミューテックス・パイプの名前を作る（インストール先ごと・ユーザーごとに別になる）。</summary>
    public static string NameFor(string appFolder, string userName)
    {
        ArgumentNullException.ThrowIfNull(appFolder);
        ArgumentNullException.ThrowIfNull(userName);
        string key = appFolder.TrimEnd('\\', '/').ToUpperInvariant() + "|" + userName.ToUpperInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return "MusicSoftwareP1-" + Convert.ToHexString(hash, 0, 8);
    }

    /// <summary>
    /// 最初の起動なら待ち受け役を作って返す。すでに起動しているアプリがあれば null（ファイルは <see cref="TrySend"/> で渡す）。
    /// </summary>
    public static SingleInstanceChannel? TryCreate(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var mutex = new Mutex(false, MutexName(name), out bool createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }

        return new SingleInstanceChannel(mutex, name);
    }

    /// <summary>
    /// 先に起動しているアプリへファイルを渡す。渡せたら true。
    /// 相手がまだ待ち受けを始めていないときは、<paramref name="timeout"/> まで待つ。
    /// </summary>
    public static bool TrySend(string name, IReadOnlyList<string> files, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(files);
        return TrySendRequest(name, new LaunchRequest(files, null), timeout);
    }

    /// <summary>
    /// 先に起動しているアプリへ「開く」頼み（ファイルとモードの指定）を渡す。渡せたら true。
    /// 相手がまだ待ち受けを始めていないときは、<paramref name="timeout"/> まで待つ。
    /// </summary>
    public static bool TrySendRequest(string name, LaunchRequest request, TimeSpan timeout)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            using var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect((int)Math.Clamp(timeout.TotalMilliseconds, 0, int.MaxValue));
            byte[] data = Encoding.UTF8.GetBytes(SingleInstanceMessage.EncodeRequest(request));
            client.Write(data, 0, data.Length);
            client.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// 待ち受けを始める。届いたファイル（0個なら「前に出す」だけ）を <paramref name="received"/> へ渡す。
    /// <paramref name="received"/> は裏のスレッドから呼ばれるので、画面の操作は呼ぶ側で UI スレッドへ移す。
    /// </summary>
    public void StartListening(Action<IReadOnlyList<string>> received)
    {
        ArgumentNullException.ThrowIfNull(received);
        StartListeningForRequests(request => received(request.Files));
    }

    /// <summary>
    /// 待ち受けを始める。届いた「開く」頼み（ファイルとモードの指定）を <paramref name="received"/> へ渡す。
    /// <paramref name="received"/> は裏のスレッドから呼ばれるので、画面の操作は呼ぶ側で UI スレッドへ移す。
    /// </summary>
    public void StartListeningForRequests(Action<LaunchRequest> received)
    {
        ArgumentNullException.ThrowIfNull(received);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_listening is not null)
        {
            throw new InvalidOperationException("すでに待ち受けています");
        }

        CancellationToken token = _cancel.Token;
        _listening = Task.Run(() => ListenAsync(received, token), CancellationToken.None);
    }

    private async Task ListenAsync(Action<LaunchRequest> received, CancellationToken token)
    {
        while (true)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    _pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                string text = await ReadLimitedAsync(server, token).ConfigureAwait(false);
                if (SingleInstanceMessage.DecodeRequest(text) is { } request)
                {
                    received(request);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 相手が途中で切れた・同じ名前のパイプが使われているなど。少し待ってから次の知らせを待つ
                if (!await DelayAsync(token).ConfigureAwait(false))
                {
                    return;
                }
            }
        }
    }

    /// <summary>失敗のあと少し待つ。やめるよう言われたら false。</summary>
    private static async Task<bool> DelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(RetryDelay, token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>上限（<see cref="SingleInstanceMessage.MaxLength"/>）を超えない範囲で読む。超えたら空にして読み捨てる。</summary>
    internal static async Task<string> ReadLimitedAsync(Stream stream, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > SingleInstanceMessage.MaxLength * 4L)
            {
                return string.Empty;
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static string MutexName(string name) => "Local\\" + name;

    /// <summary>待ち受けをやめ、ミューテックスを閉じる（ほかのアプリが待ち受け役になれる）。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // 待ち受けは止めるよう知らせるだけで、終わるのは待たない（アプリの終了を遅らせないため）
        _cancel.Cancel();
        _mutex.Dispose();
    }
}
