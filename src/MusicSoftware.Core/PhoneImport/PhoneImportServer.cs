using System.Net;
using System.Net.Sockets;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>
/// スマホからの接続を待ち受ける小さな Web サーバー（TcpListener を使う。HttpListener は管理者の URL 予約が要るため使わない）。
/// 接続ごとに1回のリクエストを処理して閉じる。
/// </summary>
public sealed class PhoneImportServer : IDisposable
{
    private readonly PhoneImportRequestHandler _handler;
    private readonly IAppLogger _logger;
    private readonly TimeSpan _idleTimeout;
    private readonly SemaphoreSlim _slots = new(PhoneImportLimits.MaxConnections, PhoneImportLimits.MaxConnections);
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    /// <summary>作成する。</summary>
    /// <param name="handler">リクエストの処理</param>
    /// <param name="logger">ログ</param>
    /// <param name="idleTimeout">通信が止まってから切るまでの時間（省略時は60秒）</param>
    public PhoneImportServer(PhoneImportRequestHandler handler, IAppLogger logger, TimeSpan? idleTimeout = null)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _idleTimeout = idleTimeout ?? PhoneImportLimits.IdleTimeout;
    }

    /// <summary>待ち受け中か</summary>
    public bool IsRunning => _listener is not null;

    /// <summary>待ち受けているポート（止まっていれば 0）</summary>
    public int Port => _listener?.LocalEndpoint is IPEndPoint ep ? ep.Port : 0;

    /// <summary>待ち受けを始める。すでに動いていれば何もしない。ポートが使えなければ SocketException。</summary>
    /// <param name="port">ポート番号（0 なら空いている番号）</param>
    public void Start(int port)
    {
        if (_listener is not null)
        {
            return;
        }

        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        _listener = listener;
        _cts = new CancellationTokenSource();
        _loop = AcceptLoopAsync(listener, _cts.Token);
        _logger.Info($"スマホからの取り込みの受け付けを始めました（ポート {Port}）");
    }

    /// <summary>待ち受けを止める。止まっていれば何もしない。</summary>
    public void Stop()
    {
        if (_listener is null)
        {
            return;
        }

        _cts!.Cancel();
        _listener.Stop();
        _listener = null;
        // 受け付けのループは例外を外に出さずに終わる
        _loop!.Wait(TimeSpan.FromSeconds(2));

        _cts.Dispose();
        _cts = null;
        _loop = null;
        _logger.Info("スマホからの取り込みの受け付けを止めました");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop();
        _slots.Dispose();
    }

    internal async Task AcceptLoopAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        // 止めると AcceptTcpClientAsync が例外で終わるので、そこでループを抜ける。
        // 接続を閉じて次の待ち受けに戻る間に止められると、止まったリスナーで待ち受けを始めて
        // InvalidOperationException（Not listening）になるので、それも終わりとして扱う。
        while (true)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException or InvalidOperationException)
            {
                return;
            }

            if (!_slots.Wait(0))
            {
                // 同時の接続が多すぎる。すぐ閉じる
                client.Dispose();
                continue;
            }

            _ = HandleClientAsync(client, cancellationToken);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        try
        {
            using (client)
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                IPAddress remote = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
                var stream = new IdleTimeoutStream(client.GetStream(), cts, _idleTimeout);
                await _handler.HandleAsync(stream, remote, cts.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            _logger.Warn("スマホとの通信が途中で切れました", ex);
        }
        catch (Exception ex)
        {
            _logger.Error("スマホからの受け取りでエラーが発生しました", ex);
        }
        finally
        {
            _slots.Release();
        }
    }
}
