using System.Net;
using System.Net.Sockets;
using System.Text;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests.PhoneImport;

/// <summary>複数のスレッドから書かれても取りこぼさないログ。</summary>
internal sealed class ConcurrentLogger : MusicSoftware.Core.Logging.IAppLogger
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _messages = new();

    public IReadOnlyList<string> Messages => _messages.ToArray();

    public void Info(string message) => _messages.Enqueue("INFO " + message);

    public void Warn(string message, Exception? ex = null) => _messages.Enqueue("WARN " + message);

    public void Error(string message, Exception? ex = null) => _messages.Enqueue("ERROR " + message);
}

public sealed class PhoneImportServerTests : IDisposable
{
    private const string Key = "0123456789abcdef0123456789abcdef";
    private readonly TempFolder _temp = new();
    private readonly ConcurrentLogger _logger = new();

    public void Dispose() => _temp.Dispose();

    private PhoneImportServer Create(Action<PhoneImportResult>? onResult = null, TimeSpan? idle = null)
    {
        var receiver = new PhoneImportReceiver(_temp.Path, new FakeConverter(), _ => "入れました");
        var handler = new PhoneImportRequestHandler(() => Key, receiver, () => "http://x", onResult ?? (_ => { }));
        return new PhoneImportServer(handler, _logger, idle);
    }

    private static async Task<string> Request(int port, byte[] request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        NetworkStream stream = client.GetStream();
        await stream.WriteAsync(request);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    [Fact]
    public void 作成_引数不正_例外()
    {
        var receiver = new PhoneImportReceiver(_temp.Path, new FakeConverter(), p => p);
        var handler = new PhoneImportRequestHandler(() => Key, receiver, () => "", _ => { });
        Assert.Throws<ArgumentNullException>(() => new PhoneImportServer(null!, _logger));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportServer(handler, null!));
    }

    [Fact]
    public async Task 始める_実際の通信でページを返す_止める()
    {
        using PhoneImportServer server = Create();
        Assert.False(server.IsRunning);
        Assert.Equal(0, server.Port);

        server.Start(0);
        server.Start(0); // 2回目は何もしない
        Assert.True(server.IsRunning);
        Assert.True(server.Port > 0);

        string res = await Request(server.Port, Encoding.ASCII.GetBytes($"GET /?k={Key} HTTP/1.1\r\nHost: x\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 200 OK", res);

        server.Stop();
        server.Stop(); // 2回目は何もしない
        Assert.False(server.IsRunning);
        Assert.Contains(_logger.Messages, m => m.Contains("受け付けを始めました"));
        Assert.Contains(_logger.Messages, m => m.Contains("受け付けを止めました"));
    }

    [Fact]
    public async Task 同時接続が多すぎる_すぐ閉じる_止まった接続は時間で切る()
    {
        using PhoneImportServer server = Create(idle: TimeSpan.FromMilliseconds(500));
        server.Start(0);
        var idle = new List<TcpClient>();
        for (int i = 0; i < PhoneImportLimits.MaxConnections; i++)
        {
            var c = new TcpClient();
            await c.ConnectAsync(IPAddress.Loopback, server.Port);
            await c.GetStream().WriteAsync("G"u8.ToArray()); // 送りかけで止める
            idle.Add(c);
        }

        await Task.Delay(150);
        using (var extra = new TcpClient())
        {
            await extra.ConnectAsync(IPAddress.Loopback, server.Port);
            var buf = new byte[16];
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            int read = await extra.GetStream().ReadAsync(buf, cts.Token);
            Assert.Equal(0, read); // すぐ閉じられた
        }

        // 止まっている接続は時間で切られ、警告が記録される
        await WaitUntil(() => _logger.Messages.Count(m => m.Contains("途中で切れました")) >= PhoneImportLimits.MaxConnections);
        idle.ForEach(c => c.Dispose());

        // 枠が空いたので、また受け付けられる
        string res = await Request(server.Port, Encoding.ASCII.GetBytes("GET /none HTTP/1.1\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 404", res);
    }

    [Fact]
    public async Task 受け付けのループ_止まったリスナーで待ち受けても例外を出さずに終わる()
    {
        // 接続を閉じて次の待ち受けに戻る間に Stop された場合（InvalidOperationException: Not listening）
        using PhoneImportServer server = Create();
        var stopped = new TcpListener(IPAddress.Loopback, 0); // Start していない＝止まった状態
        Task loop = server.AcceptLoopAsync(stopped, CancellationToken.None);
        Assert.True(await Task.WhenAny(loop, Task.Delay(5000)) == loop);
        Assert.True(loop.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task 受け付けのループ_取り消し済みなら例外を出さずに終わる()
    {
        using PhoneImportServer server = Create();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            Task loop = server.AcceptLoopAsync(listener, new CancellationToken(canceled: true));
            Assert.True(await Task.WhenAny(loop, Task.Delay(5000)) == loop);
            Assert.True(loop.IsCompletedSuccessfully);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task 処理中の想定外のエラー_ログに残して続ける()
    {
        using PhoneImportServer server = Create(onResult: _ => throw new InvalidOperationException("想定外"));
        server.Start(0);
        byte[] req = Multipart.Request($"/upload?k={Key}", Multipart.Build(("file", "a.wav", "x")));
        string res = await Request(server.Port, req);
        Assert.Equal(string.Empty, res);
        await WaitUntil(() => _logger.Messages.Any(m => m.StartsWith("ERROR", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task 通信が止まったら切るストリーム_読み書きを中継し_対応しない操作は例外()
    {
        var inner = new MemoryStream();
        inner.Write("abc"u8);
        inner.Position = 0;
        using var cts = new CancellationTokenSource();
        var s = new IdleTimeoutStream(inner, cts, TimeSpan.FromSeconds(30));
        Assert.True(s.CanRead);
        Assert.False(s.CanSeek);
        Assert.True(s.CanWrite);
        var buf = new byte[3];
        Assert.Equal(3, await s.ReadAsync(buf.AsMemory()));
        await s.WriteAsync("x"u8.ToArray().AsMemory());
        await s.FlushAsync();
        s.Flush();
        Assert.Throws<NotSupportedException>(() => s.Length);
        Assert.Throws<NotSupportedException>(() => s.Position);
        Assert.Throws<NotSupportedException>(() => s.Position = 1);
        Assert.Throws<NotSupportedException>(() => s.Read(buf, 0, 1));
        Assert.Throws<NotSupportedException>(() => s.Write(buf, 0, 1));
        Assert.Throws<NotSupportedException>(() => s.Seek(0, SeekOrigin.Begin));
        Assert.Throws<NotSupportedException>(() => s.SetLength(0));
    }

    internal static async Task WaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }
}

public sealed class PhoneImportServiceTests : IDisposable
{
    private const string Key = "0123456789abcdef0123456789abcdef";
    private readonly TempFolder _temp = new();
    private readonly RecordingLogger _logger = new();
    private IEnumerable<IPAddress> _addresses = new[] { IPAddress.Parse("192.168.1.5") };

    public void Dispose() => _temp.Dispose();

    private PhoneImportService Create(int port = 0) => new(
        () => Key,
        new PhoneImportReceiver(_temp.Path, new FakeConverter(), _ => "入れました"),
        _logger,
        () => _addresses,
        "DESKTOP-ABC",
        port);

    [Fact]
    public void 作成_引数不正_例外()
    {
        var receiver = new PhoneImportReceiver(_temp.Path, new FakeConverter(), p => p);
        Assert.Throws<ArgumentNullException>(() => new PhoneImportService(null!, receiver, _logger, () => _addresses, "pc"));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportService(() => Key, null!, _logger, () => _addresses, "pc"));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportService(() => Key, receiver, null!, () => _addresses, "pc"));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportService(() => Key, receiver, _logger, null!, "pc"));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportService(() => Key, receiver, _logger, () => _addresses, null!));
    }

    [Fact]
    public void URL_止まっている間は設定のポート()
    {
        using PhoneImportService s = Create(port: PhoneImportLimits.Port);
        Assert.Equal(PhoneImportLimits.Port, s.Port);
        Assert.Equal($"http://192.168.1.5:48321/?k={Key}", s.PageUrl);
        Assert.Equal($"http://desktop-abc.local:48321/upload?k={Key}", s.ShortcutUrl);
        Assert.Equal($"http://192.168.1.5:48321/upload?k={Key}", s.ShortcutUrlByAddress);
    }

    [Fact]
    public void URL_アドレスが見つからない_null()
    {
        _addresses = Array.Empty<IPAddress>();
        using PhoneImportService s = Create();
        Assert.Null(s.LocalAddress);
        Assert.Null(s.PageUrl);
        Assert.Null(s.ShortcutUrlByAddress);
        Assert.NotNull(s.ShortcutUrl);
    }

    [Fact]
    public async Task 始める_止める_状態の通知_受け取りの通知()
    {
        using PhoneImportService s = Create();
        int changes = 0;
        var received = new List<PhoneImportResult>();
        s.StateChanged += (_, _) => changes++;
        s.FileReceived += (_, r) => received.Add(r);

        Assert.True(s.Start());
        Assert.True(s.Start()); // 動いていれば何もしない
        Assert.True(s.IsRunning);
        Assert.Null(s.LastError);
        Assert.NotEqual(0, s.Port);
        Assert.Contains($":{s.Port}/", s.PageUrl);

        using (var client = new TcpClient())
        {
            await client.ConnectAsync(IPAddress.Loopback, s.Port);
            await client.GetStream().WriteAsync(Multipart.Request($"/upload?k={Key}", Multipart.Build(("file", "x.wav", "data"))));
            using var reader = new StreamReader(client.GetStream());
            Assert.StartsWith("HTTP/1.1 200", await reader.ReadToEndAsync());
        }

        Assert.Single(received);
        s.Stop();
        s.Stop();
        Assert.False(s.IsRunning);
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task 通知先がなくても受け取る()
    {
        using PhoneImportService s = Create();
        s.Start();
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, s.Port);
        await client.GetStream().WriteAsync(Multipart.Request($"/upload?k={Key}", Multipart.Build(("file", "y.wav", "data"))));
        using var reader = new StreamReader(client.GetStream());
        Assert.StartsWith("HTTP/1.1 200", await reader.ReadToEndAsync());
        Assert.True(File.Exists(Path.Combine(_temp.Path, "y.wav")));
    }

    [Fact]
    public void 始める_ポートが使われている_失敗の説明()
    {
        using var blocker = new TcpListener(IPAddress.Any, 0);
        blocker.Start();
        int port = ((IPEndPoint)blocker.LocalEndpoint).Port;
        using PhoneImportService s = Create(port);
        int changes = 0;
        s.StateChanged += (_, _) => changes++;

        Assert.False(s.Start());
        Assert.False(s.IsRunning);
        Assert.Equal($"ポート {port} がほかのアプリで使われているため、受け付けを始められませんでした。", s.LastError);
        Assert.Equal(1, changes);

        // 通知先がなくても失敗を返す
        using PhoneImportService other = Create(port);
        Assert.False(other.Start());
        blocker.Stop();
    }

    [Fact]
    public void 始められない説明_そのほかの理由()
    {
        string message = PhoneImportService.StartErrorMessage(new SocketException((int)SocketError.AccessDenied), 1);
        Assert.StartsWith("受け付けを始められませんでした（", message);
        Assert.Throws<ArgumentNullException>(() => PhoneImportService.StartErrorMessage(null!, 1));
    }

    [Theory]
    [InlineData("DESKTOP-ABC", "desktop-abc.local")]
    [InlineData(" My PC ", "my-pc.local")]
    [InlineData("日本語", "localhost")]
    [InlineData("", "localhost")]
    [InlineData("--a_b--", "a-b.local")]
    public void PC名をlocalの名前にする(string name, string expected) => Assert.Equal(expected, PhoneImportService.HostName(name));

    [Fact]
    public void PC名_null_例外() => Assert.Throws<ArgumentNullException>(() => PhoneImportService.HostName(null!));
}

public class PhoneImportRouterTests
{
    private sealed class RecordingTarget : IAudioImportTarget
    {
        public List<string> Files { get; } = new();

        public void ImportAudioFiles(IReadOnlyList<string> filePaths) => Files.AddRange(filePaths);
    }

    private PhoneImportDestination _destination = PhoneImportDestination.Recorder;
    private readonly ImmediateDispatcher _dispatcher = new();
    private readonly RecordingStatus _status = new();
    private readonly RecordingSink _sink = new();
    private readonly RecordingTarget _recorder = new();

    private PhoneImportRouter Create() => new(
        () => _destination,
        _dispatcher,
        _status,
        _sink,
        new Dictionary<PhoneImportDestination, IAudioImportTarget> { [PhoneImportDestination.Recorder] = _recorder });

    [Fact]
    public void 録音へ渡す_UIスレッドで()
    {
        string message = Create().Deliver("/m/スマホから/a.wav");
        Assert.Equal("録音・エフェクト（録音一覧）に入れました", message);
        Assert.Equal("/m/スマホから/a.wav", Assert.Single(_recorder.Files));
        Assert.Equal(1, _dispatcher.PostCount);
        Assert.Equal("スマホから「a.wav」を受け取りました", Assert.Single(_status.Messages));
    }

    [Fact]
    public void プレイヤーへ渡す_再生はしない()
    {
        _destination = PhoneImportDestination.Player;
        string message = Create().Deliver("/m/b.wav");
        Assert.Equal("プレイヤー（プレイリストに追加）に入れました", message);
        var call = Assert.Single(_sink.Calls);
        Assert.Equal(new[] { "/m/b.wav" }, call.Files);
        Assert.False(call.PlayNow);
        Assert.Contains("プレイリストに追加しました", _status.Messages[0]);
    }

    [Fact]
    public void 取り込み先のモードがない_保存だけ()
    {
        _destination = PhoneImportDestination.Sampler;
        string message = Create().Deliver("/m/c.wav");
        Assert.StartsWith("保存しました（サンプラー（選択中のパッド）は今使えないため", message);
        Assert.Equal(0, _dispatcher.PostCount);
    }

    [Fact]
    public void 引数不正_例外()
    {
        var targets = new Dictionary<PhoneImportDestination, IAudioImportTarget>();
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRouter(null!, _dispatcher, _status, _sink, targets));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRouter(() => _destination, null!, _status, _sink, targets));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRouter(() => _destination, _dispatcher, null!, _sink, targets));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRouter(() => _destination, _dispatcher, _status, null!, targets));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportRouter(() => _destination, _dispatcher, _status, _sink, null!));
        Assert.Throws<ArgumentException>(() => Create().Deliver(""));
    }
}

public sealed class PhoneImportCoordinatorTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly AppSettings _settings = new();
    private int _saves;

    public void Dispose() => _temp.Dispose();

    private PhoneImportCoordinator Create(bool withService = true)
    {
        var c = new PhoneImportCoordinator(() => _settings, () => _saves++);
        if (withService)
        {
            c.Service = new PhoneImportService(
                () => c.Key,
                new PhoneImportReceiver(_temp.Path, new FakeConverter(), p => p),
                new RecordingLogger(),
                Array.Empty<IPAddress>,
                "pc",
                port: 0);
        }

        return c;
    }

    [Fact]
    public void 作成_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PhoneImportCoordinator(null!, () => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportCoordinator(() => _settings, null!));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("short", true)]
    [InlineData("0123456789abcdef0123456789abcdef", false)]
    public void 合言葉がなければ作る(string? key, bool created)
    {
        _settings.PhoneImportKey = key;
        PhoneImportCoordinator c = Create(withService: false);
        Assert.Equal(created, c.EnsureKey());
        Assert.True(PairingKey.IsValid(c.Key));
        Assert.Equal(created ? 1 : 0, _saves);
    }

    [Fact]
    public void 合言葉なし_空文字()
    {
        PhoneImportCoordinator c = Create(withService: false);
        Assert.Equal(string.Empty, c.Key);
    }

    [Fact]
    public void 合言葉を作り直す_変わって保存()
    {
        _settings.PhoneImportKey = "0123456789abcdef0123456789abcdef";
        PhoneImportCoordinator c = Create(withService: false);
        c.RegenerateKey();
        Assert.NotEqual("0123456789abcdef0123456789abcdef", c.Key);
        Assert.Equal(1, _saves);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void 起動時_常に受け付ける設定なら始める(bool alwaysOn, bool running)
    {
        _settings.PhoneImportAlwaysOn = alwaysOn;
        PhoneImportCoordinator c = Create();
        c.OnStartup();
        Assert.Equal(running, c.Service!.IsRunning);
        Assert.True(PairingKey.IsValid(c.Key));
        c.Service.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void サービスがなくても動く(bool alwaysOn)
    {
        _settings.PhoneImportAlwaysOn = alwaysOn;
        PhoneImportCoordinator c = Create(withService: false);
        c.OnStartup();
        c.OnSettingsChanged();
        Assert.True(PairingKey.IsValid(c.Key));
    }

    // 複数条件網羅：常に受け付ける × 画面が開いている
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)] // 画面が開いていれば止めない（元から動いている）
    [InlineData(false, false, false)]
    public void 設定が変わった_始めるか止めるか(bool alwaysOn, bool windowOpen, bool running)
    {
        PhoneImportCoordinator c = Create();
        c.Service!.Start();
        _settings.PhoneImportAlwaysOn = alwaysOn;
        c.WindowOpen = windowOpen;
        c.OnSettingsChanged();
        Assert.Equal(running, c.Service.IsRunning);
        Assert.Equal(alwaysOn, c.AlwaysOn);
        c.Service.Dispose();
    }

    [Fact]
    public void 取り込み先は設定の値()
    {
        _settings.PhoneImportDestination = PhoneImportDestination.Sampler;
        Assert.Equal(PhoneImportDestination.Sampler, Create(withService: false).Destination);
    }
}
