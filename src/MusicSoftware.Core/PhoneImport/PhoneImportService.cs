using System.Net;
using System.Net.Sockets;
using System.Text;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>
/// スマホからの取り込みの窓口。受け付けの開始・停止と、QR コード・ショートカット用の URL を受け持つ。
/// </summary>
public sealed class PhoneImportService : IDisposable
{
    private readonly Func<string> _key;
    private readonly Func<IEnumerable<IPAddress>> _localAddresses;
    private readonly string _machineName;
    private readonly int _port;
    private readonly PhoneImportServer _server;
    private string? _lastError;

    /// <summary>作成する。</summary>
    /// <param name="key">今の合言葉</param>
    /// <param name="receiver">受け取ったファイルの保存</param>
    /// <param name="logger">ログ</param>
    /// <param name="localAddresses">この PC のアドレスの一覧</param>
    /// <param name="machineName">この PC の名前（ショートカット用の URL に使う）</param>
    /// <param name="port">ポート番号（0 なら空いている番号。テスト用）</param>
    /// <param name="idleTimeout">通信が止まってから切るまでの時間（テスト用）</param>
    public PhoneImportService(
        Func<string> key,
        PhoneImportReceiver receiver,
        IAppLogger logger,
        Func<IEnumerable<IPAddress>> localAddresses,
        string machineName,
        int port = PhoneImportLimits.Port,
        TimeSpan? idleTimeout = null)
    {
        _key = key ?? throw new ArgumentNullException(nameof(key));
        ArgumentNullException.ThrowIfNull(receiver);
        ArgumentNullException.ThrowIfNull(logger);
        _localAddresses = localAddresses ?? throw new ArgumentNullException(nameof(localAddresses));
        _machineName = machineName ?? throw new ArgumentNullException(nameof(machineName));
        _port = port;
        var handler = new PhoneImportRequestHandler(_key, receiver, () => ShortcutUrl, r => FileReceived?.Invoke(this, r));
        _server = new PhoneImportServer(handler, logger, idleTimeout);
    }

    /// <summary>ファイルを1つ受け取った（成功・失敗とも）。通信のスレッドから呼ばれる。</summary>
    public event EventHandler<PhoneImportResult>? FileReceived;

    /// <summary>受け付けの開始・停止が変わった。</summary>
    public event EventHandler? StateChanged;

    /// <summary>受け付け中か</summary>
    public bool IsRunning => _server.IsRunning;

    /// <summary>最後に起きた開始の失敗（なければ null）</summary>
    public string? LastError => _lastError;

    /// <summary>待ち受けているポート（止まっていれば設定のポート）</summary>
    public int Port => _server.IsRunning ? _server.Port : _port;

    /// <summary>この PC のアドレス（スマホが届きやすいもの）。見つからなければ null。</summary>
    public IPAddress? LocalAddress => LanAddress.PickBest(_localAddresses());

    /// <summary>受け取りページの URL（QR コードにする）。アドレスが見つからなければ null。</summary>
    public string? PageUrl => LocalAddress is { } ip ? $"http://{ip}:{Port}/?k={_key()}" : null;

    /// <summary>ショートカットに貼る URL（PC 名.local を使うので、IP アドレスが変わっても届きやすい）。</summary>
    public string ShortcutUrl => $"http://{HostName(_machineName)}:{Port}{PhoneImportRequestHandler.UploadPath}?k={_key()}";

    /// <summary>ショートカットに貼る URL の IP アドレス版（PC 名で届かないとき用）。アドレスが見つからなければ null。</summary>
    public string? ShortcutUrlByAddress =>
        LocalAddress is { } ip ? $"http://{ip}:{Port}{PhoneImportRequestHandler.UploadPath}?k={_key()}" : null;

    /// <summary>受け付けを始める。うまくいけば true。失敗した理由は LastError。</summary>
    public bool Start()
    {
        if (_server.IsRunning)
        {
            return true;
        }

        try
        {
            _server.Start(_port);
            _lastError = null;
        }
        catch (SocketException ex)
        {
            _lastError = StartErrorMessage(ex, _port);
            StateChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>受け付けを止める。</summary>
    public void Stop()
    {
        if (!_server.IsRunning)
        {
            return;
        }

        _server.Stop();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Dispose() => _server.Dispose();

    /// <summary>受け付けを始められなかったときの説明。</summary>
    public static string StartErrorMessage(SocketException ex, int port)
    {
        ArgumentNullException.ThrowIfNull(ex);
        return ex.SocketErrorCode == SocketError.AddressAlreadyInUse
            ? $"ポート {port} がほかのアプリで使われているため、受け付けを始められませんでした。"
            : $"受け付けを始められませんでした（{ex.Message}）";
    }

    /// <summary>
    /// PC 名を mDNS（.local）の名前にする。英数字とハイフン以外はハイフンにし、小文字にする。
    /// 何も残らなければ "localhost"。
    /// </summary>
    public static string HostName(string machineName)
    {
        ArgumentNullException.ThrowIfNull(machineName);
        var sb = new StringBuilder();
        foreach (char c in machineName.Trim())
        {
            sb.Append(char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }

        string name = sb.ToString().Trim('-');
        return name.Length == 0 ? "localhost" : name + ".local";
    }
}
