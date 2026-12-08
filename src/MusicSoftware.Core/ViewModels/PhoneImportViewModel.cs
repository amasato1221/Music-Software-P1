using System.Collections.ObjectModel;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.ViewModels;

/// <summary>受け取り一覧の1行。</summary>
/// <param name="Time">時刻（表示用）</param>
/// <param name="Name">ファイル名</param>
/// <param name="Message">結果</param>
/// <param name="Success">うまくいったか</param>
public sealed record PhoneImportResultItem(string Time, string Name, string Message, bool Success)
{
    /// <summary>結果の記号（○ または ×）</summary>
    public string Mark => Success ? "○" : "×";
}

/// <summary>「スマホから取り込み」画面の状態。</summary>
public sealed class PhoneImportViewModel : ObservableObject, IDisposable
{
    private readonly PhoneImportService _service;
    private readonly PhoneImportCoordinator _coordinator;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly Func<string, string, bool> _confirm;
    private readonly Action<string> _copy;
    private DateTimeOffset? _deadline;
    private string _remainingText = string.Empty;
    private string _statusText = string.Empty;
    private bool _disposed;

    /// <summary>作成する。</summary>
    /// <param name="service">受け付けの本体</param>
    /// <param name="coordinator">設定との連携</param>
    /// <param name="dispatcher">UI スレッドへの受け渡し</param>
    /// <param name="time">時刻</param>
    /// <param name="confirm">確認（タイトル, 本文）→ はいなら true</param>
    /// <param name="copy">クリップボードへのコピー</param>
    public PhoneImportViewModel(
        PhoneImportService service,
        PhoneImportCoordinator coordinator,
        IUiDispatcher dispatcher,
        TimeProvider time,
        Func<string, string, bool> confirm,
        Action<string> copy)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        _copy = copy ?? throw new ArgumentNullException(nameof(copy));

        StartCommand = new RelayCommand(Start, () => !_service.IsRunning);
        StopCommand = new RelayCommand(Stop, () => _service.IsRunning);
        RegenerateKeyCommand = new RelayCommand(RegenerateKey);
        CopyShortcutUrlCommand = new RelayCommand(() => Copy(ShortcutUrl));
        CopyShortcutUrlByAddressCommand = new RelayCommand(() => Copy(ShortcutUrlByAddress!), () => ShortcutUrlByAddress is not null);

        _service.FileReceived += OnFileReceived;
        _service.StateChanged += OnStateChanged;
    }

    /// <summary>受け取った結果（新しいものが上）</summary>
    public ObservableCollection<PhoneImportResultItem> Received { get; } = new();

    /// <summary>受け付け中か</summary>
    public bool IsRunning => _service.IsRunning;

    /// <summary>受け取りページの URL（QR コードにする）。PC のアドレスが見つからなければ null。</summary>
    public string? PageUrl => _service.PageUrl;

    /// <summary>ショートカット用の URL（PC 名）</summary>
    public string ShortcutUrl => _service.ShortcutUrl;

    /// <summary>ショートカット用の URL（IP アドレス）</summary>
    public string? ShortcutUrlByAddress => _service.ShortcutUrlByAddress;

    /// <summary>取り込み先の表示名</summary>
    public string DestinationName => PhoneImportDestinationChoice.Find(_coordinator.Destination).Name;

    /// <summary>常に受け付ける設定か</summary>
    public bool AlwaysOn => _coordinator.AlwaysOn;

    /// <summary>状態の説明</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>自動で止まるまでの残り時間（常に受け付ける設定・停止中は空）</summary>
    public string RemainingText
    {
        get => _remainingText;
        private set => SetProperty(ref _remainingText, value);
    }

    /// <summary>受け付けを始める</summary>
    public RelayCommand StartCommand { get; }

    /// <summary>受け付けを止める</summary>
    public RelayCommand StopCommand { get; }

    /// <summary>合言葉を作り直す</summary>
    public RelayCommand RegenerateKeyCommand { get; }

    /// <summary>ショートカット用の URL（PC 名）をコピーする</summary>
    public RelayCommand CopyShortcutUrlCommand { get; }

    /// <summary>ショートカット用の URL（IP アドレス）をコピーする</summary>
    public RelayCommand CopyShortcutUrlByAddressCommand { get; }

    /// <summary>画面を開いた：受け付けを始める。</summary>
    public void Open()
    {
        _coordinator.WindowOpen = true;
        _coordinator.EnsureKey();
        Start();
    }

    /// <summary>1秒ごとに呼ぶ：残り時間を更新し、時間が来たら止める。</summary>
    public void Tick()
    {
        if (_deadline is not { } deadline || !_service.IsRunning || _coordinator.AlwaysOn)
        {
            RemainingText = string.Empty;
            return;
        }

        TimeSpan left = deadline - _time.GetUtcNow();
        if (left <= TimeSpan.Zero)
        {
            Stop();
            StatusText = $"{(int)PhoneImportLimits.SessionLength.TotalMinutes}分たったので受け付けを止めました。続けるときは「受け付けを始める」を押してください。";
            return;
        }

        RemainingText = $"あと {(int)left.TotalMinutes}:{left.Seconds:00} で自動的に止まります";
    }

    /// <summary>画面を閉じた：常に受け付ける設定でなければ止める。</summary>
    public void Close()
    {
        _coordinator.WindowOpen = false;
        if (!_coordinator.AlwaysOn)
        {
            _service.Stop();
        }

        Dispose();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _service.FileReceived -= OnFileReceived;
        _service.StateChanged -= OnStateChanged;
    }

    private void Start()
    {
        _deadline = _time.GetUtcNow() + PhoneImportLimits.SessionLength;
        _service.Start();
        RefreshState();
        Tick();
    }

    private void Stop()
    {
        _deadline = null;
        _service.Stop();
        RefreshState();
    }

    private void RegenerateKey()
    {
        if (!_confirm("合言葉を作り直す", "合言葉を作り直すと、今の QR コードと、作ったショートカットの URL が使えなくなります。ショートカットの URL は貼り直してください。\n作り直しますか？"))
        {
            return;
        }

        _coordinator.RegenerateKey();
        OnPropertyChanged(nameof(PageUrl));
        OnPropertyChanged(nameof(ShortcutUrl));
        OnPropertyChanged(nameof(ShortcutUrlByAddress));
        StatusText = "合言葉を作り直しました。QR コードを読み直し、ショートカットの URL を貼り直してください。";
    }

    private void Copy(string text)
    {
        _copy(text);
        StatusText = "URL をコピーしました。";
    }

    private void RefreshState()
    {
        StatusText = _service.IsRunning
            ? $"受け付け中です。iPhone のカメラで QR コードを読むか、ショートカットで送ってください。受け取った録音は「{DestinationName}」に入ります。"
            : _service.LastError ?? "受け付けを止めています。";
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(PageUrl));
        OnPropertyChanged(nameof(ShortcutUrl));
        OnPropertyChanged(nameof(ShortcutUrlByAddress));
        StartCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        CopyShortcutUrlByAddressCommand.RaiseCanExecuteChanged();
    }

    private void OnStateChanged(object? sender, EventArgs e) => _dispatcher.Post(RefreshState);

    private void OnFileReceived(object? sender, PhoneImportResult result) => _dispatcher.Post(() =>
        Received.Insert(0, new PhoneImportResultItem(result.Time.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), result.OriginalName, result.Message, result.Success)));
}
