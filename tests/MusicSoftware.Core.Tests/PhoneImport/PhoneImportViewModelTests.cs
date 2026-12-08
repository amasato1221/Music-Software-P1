using System.Net;
using System.Net.Sockets;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests.PhoneImport;

public sealed class PhoneImportViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly AppSettings _settings = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 6, 0, 0, TimeSpan.Zero));
    private readonly ImmediateDispatcher _dispatcher = new();
    private readonly List<string> _copied = new();
    private readonly PhoneImportCoordinator _coordinator;
    private readonly PhoneImportService _service;
    private IEnumerable<IPAddress> _addresses = new[] { IPAddress.Parse("192.168.0.9") };
    private bool _confirm = true;
    private int _port;

    public PhoneImportViewModelTests()
    {
        _coordinator = new PhoneImportCoordinator(() => _settings, () => { });
        _service = new PhoneImportService(
            () => _coordinator.Key,
            new PhoneImportReceiver(_temp.Path, new FakeConverter(), p => p),
            new RecordingLogger(),
            () => _addresses,
            "pc",
            port: 0);
        _coordinator.Service = _service;
    }

    public void Dispose()
    {
        _service.Dispose();
        _temp.Dispose();
    }

    private PhoneImportViewModel Create() =>
        new(_service, _coordinator, _dispatcher, _time, (_, _) => _confirm, _copied.Add);

    [Fact]
    public void 作成_引数不正_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PhoneImportViewModel(null!, _coordinator, _dispatcher, _time, (_, _) => true, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportViewModel(_service, null!, _dispatcher, _time, (_, _) => true, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportViewModel(_service, _coordinator, null!, _time, (_, _) => true, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportViewModel(_service, _coordinator, _dispatcher, null!, (_, _) => true, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportViewModel(_service, _coordinator, _dispatcher, _time, null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportViewModel(_service, _coordinator, _dispatcher, _time, (_, _) => true, null!));
    }

    [Fact]
    public void 開く_合言葉を作って受け付けを始める_残り時間()
    {
        using PhoneImportViewModel vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.True(vm.StartCommand.CanExecute(null));

        vm.Open();

        Assert.True(_coordinator.WindowOpen);
        Assert.True(vm.IsRunning);
        Assert.True(PairingKey.IsValid(_coordinator.Key));
        Assert.Contains("受け付け中です", vm.StatusText);
        Assert.Contains("録音・エフェクト（録音一覧）", vm.StatusText);
        Assert.Equal("録音・エフェクト（録音一覧）", vm.DestinationName);
        Assert.Equal("あと 10:00 で自動的に止まります", vm.RemainingText);
        Assert.False(vm.StartCommand.CanExecute(null));
        Assert.True(vm.StopCommand.CanExecute(null));
        Assert.Contains(nameof(vm.PageUrl), changed);
        Assert.StartsWith("http://192.168.0.9:", vm.PageUrl);
        Assert.StartsWith("http://pc.local:", vm.ShortcutUrl);
        Assert.NotNull(vm.ShortcutUrlByAddress);
        Assert.False(vm.AlwaysOn);

        _time.Advance(TimeSpan.FromSeconds(75));
        vm.Tick();
        Assert.Equal("あと 8:45 で自動的に止まります", vm.RemainingText);
    }

    [Fact]
    public void 時間が来たら止める()
    {
        using PhoneImportViewModel vm = Create();
        vm.Open();
        _time.Advance(PhoneImportLimits.SessionLength);
        vm.Tick();
        Assert.False(vm.IsRunning);
        Assert.Contains("10分たったので受け付けを止めました", vm.StatusText);
        vm.Tick(); // 止まった後は空
        Assert.Equal(string.Empty, vm.RemainingText);
    }

    // 判定条件・条件網羅：期限なし／止まっている／常に受け付ける
    [Fact]
    public void 残り時間を出さない場合()
    {
        using PhoneImportViewModel vm = Create();
        vm.Tick(); // 期限なし（開く前）
        Assert.Equal(string.Empty, vm.RemainingText);

        vm.Open();
        _service.Stop(); // 期限はあるが止まっている
        vm.Tick();
        Assert.Equal(string.Empty, vm.RemainingText);

        vm.StartCommand.Execute(null);
        _settings.PhoneImportAlwaysOn = true; // 期限があり動いているが、常に受け付ける
        vm.Tick();
        Assert.Equal(string.Empty, vm.RemainingText);
        Assert.True(vm.AlwaysOn);
    }

    [Fact]
    public void 止めるボタン_再開ボタン()
    {
        using PhoneImportViewModel vm = Create();
        vm.Open();
        vm.StopCommand.Execute(null);
        Assert.False(vm.IsRunning);
        Assert.Equal("受け付けを止めています。", vm.StatusText);
        vm.StartCommand.Execute(null);
        Assert.True(vm.IsRunning);
    }

    [Fact]
    public void 始められない_理由を表示()
    {
        using var blocker = new TcpListener(IPAddress.Any, 0);
        blocker.Start();
        _port = ((IPEndPoint)blocker.LocalEndpoint).Port;
        using var service = new PhoneImportService(() => _coordinator.Key, new PhoneImportReceiver(_temp.Path, new FakeConverter(), p => p), new RecordingLogger(), () => _addresses, "pc", _port);
        using var vm = new PhoneImportViewModel(service, _coordinator, _dispatcher, _time, (_, _) => true, _ => { });
        vm.Open();
        Assert.False(vm.IsRunning);
        Assert.Contains($"ポート {_port} がほかのアプリで使われている", vm.StatusText);
        blocker.Stop();
    }

    // 複数条件網羅：閉じるとき 常に受け付ける × 動いている
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void 閉じる_常に受け付ける設定でなければ止める(bool alwaysOn, bool runningAfter)
    {
        PhoneImportViewModel vm = Create();
        vm.Open();
        _settings.PhoneImportAlwaysOn = alwaysOn;
        vm.Close();
        Assert.False(_coordinator.WindowOpen);
        Assert.Equal(runningAfter, _service.IsRunning);
        vm.Dispose(); // 2回目は何もしない

        // 閉じた後の通知は画面に届かない
        _service.Stop();
        Assert.Empty(vm.Received);
    }

    [Fact]
    public void 受け取った_一覧の先頭に入る()
    {
        using PhoneImportViewModel vm = Create();
        vm.Open();
        RaiseReceived(new PhoneImportResult(new DateTimeOffset(2026, 12, 8, 15, 4, 5, TimeSpan.Zero), "a.m4a", "/x/a.wav", true, "入れました"));
        RaiseReceived(new PhoneImportResult(new DateTimeOffset(2026, 12, 8, 15, 4, 6, TimeSpan.Zero), "b.exe", null, false, "だめ"));
        Assert.Equal(2, vm.Received.Count);
        Assert.Equal(new PhoneImportResultItem("15:04:06", "b.exe", "だめ", false), vm.Received[0]);
        Assert.Equal("×", vm.Received[0].Mark);
        Assert.Equal("○", vm.Received[1].Mark);
    }

    [Fact]
    public void 合言葉を作り直す_確認_いいえなら何もしない()
    {
        using PhoneImportViewModel vm = Create();
        vm.Open();
        string before = _coordinator.Key;
        _confirm = false;
        vm.RegenerateKeyCommand.Execute(null);
        Assert.Equal(before, _coordinator.Key);

        _confirm = true;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.RegenerateKeyCommand.Execute(null);
        Assert.NotEqual(before, _coordinator.Key);
        Assert.Contains(nameof(vm.ShortcutUrl), changed);
        Assert.Contains("合言葉を作り直しました", vm.StatusText);
    }

    [Fact]
    public void URLをコピー_IPアドレス版はアドレスがなければ押せない()
    {
        using PhoneImportViewModel vm = Create();
        vm.Open();
        vm.CopyShortcutUrlCommand.Execute(null);
        vm.CopyShortcutUrlByAddressCommand.Execute(null);
        Assert.Equal(new[] { vm.ShortcutUrl, vm.ShortcutUrlByAddress }, _copied);
        Assert.Equal("URL をコピーしました。", vm.StatusText);

        _addresses = Array.Empty<IPAddress>();
        Assert.False(vm.CopyShortcutUrlByAddressCommand.CanExecute(null));
        Assert.Null(vm.PageUrl);
    }

    private void RaiseReceived(PhoneImportResult result)
    {
        // サービスの FileReceived は通信スレッドから呼ばれる。ここでは実際に送って起こす代わりにリフレクションで呼ぶ
        var field = typeof(PhoneImportService).GetField("FileReceived", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var handler = (EventHandler<PhoneImportResult>?)field.GetValue(_service);
        handler!.Invoke(_service, result);
    }
}

public class PhoneImportSettingsViewModelTests
{
    [Fact]
    public void 設定画面_取り込み先と常に受け付けるを読み書き_合言葉は引き継ぐ()
    {
        var current = new AppSettings
        {
            PhoneImportDestination = PhoneImportDestination.Player,
            PhoneImportAlwaysOn = true,
            PhoneImportKey = "0123456789abcdef0123456789abcdef",
        };
        var vm = new SettingsViewModel(current, Array.Empty<DeviceChoice>(), Array.Empty<string>());
        Assert.Equal(3, vm.PhoneImportDestinations.Count);
        Assert.Equal(PhoneImportDestination.Player, vm.PhoneImportDestination.Value);
        Assert.True(vm.PhoneImportAlwaysOn);

        vm.PhoneImportDestination = PhoneImportDestinationChoice.Find(PhoneImportDestination.Sampler);
        vm.PhoneImportAlwaysOn = false;
        AppSettings updated = vm.ToSettings();
        Assert.Equal(PhoneImportDestination.Sampler, updated.PhoneImportDestination);
        Assert.False(updated.PhoneImportAlwaysOn);
        Assert.Equal(current.PhoneImportKey, updated.PhoneImportKey);

        vm.PhoneImportDestination = null!;
        Assert.Equal(PhoneImportDestination.Recorder, vm.PhoneImportDestination.Value);
    }
}
