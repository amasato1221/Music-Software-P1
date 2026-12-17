using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Mixing;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Audio;

/// <summary>
/// 共通ミキサーを鳴らす IAudioOutput の実装。標準は WASAPI の共有モード、設定で低遅延（排他モード）と ASIO も選べる。
/// 排他モード・ASIO で開けない場合は共有モードで開く。
/// デバイスが外れて止まった場合は、少し待ってから既定のデバイスで開き直す。
/// </summary>
public sealed class WasapiAudioOutput : IAudioOutputDevice
{
    private static readonly TimeSpan RecoveryDelay = TimeSpan.FromSeconds(1);

    private readonly AudioMixer _mixer = new();
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private WasapiPlayer? _output;
    private string? _deviceId;
    private int _bufferMs = 50;
    private AudioOutputMode _mode = AudioOutputMode.Shared;
    private string? _asioDriverName;
    private double _latencyMs = 50;
    private bool _disposed;
    private readonly AsioEngine _asio;

    /// <summary>作成する（デバイスはまだ開かない）。</summary>
    public WasapiAudioOutput(IAppLogger logger)
        : this(logger, new AsioEngine(logger))
    {
    }

    /// <summary>録音の入力と共有する ASIO を指定して作成する。</summary>
    internal WasapiAudioOutput(IAppLogger logger, AsioEngine asio)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _asio = asio ?? throw new ArgumentNullException(nameof(asio));
        _asio.Stopped += OnAsioStopped;
    }

    /// <inheritdoc />
    public event EventHandler? DeviceChanged;

    /// <inheritdoc />
    public WaveFormat MixFormat => _mixer.WaveFormat;

    /// <inheritdoc />
    public float MasterVolume
    {
        get => _mixer.MasterVolume;
        set => _mixer.MasterVolume = value;
    }

    /// <inheritdoc />
    public bool LimiterEnabled
    {
        get => _mixer.LimiterEnabled;
        set => _mixer.LimiterEnabled = value;
    }

    /// <inheritdoc />
    public string DeviceName { get; private set; } = "（未接続）";

    /// <inheritdoc />
    public MusicSoftware.Audio.Mixing.AudioLoadMeter? Load => _mixer.Load;

    /// <inheritdoc />
    public TimeSpan Latency => TimeSpan.FromMilliseconds(ActiveMode == AudioOutputMode.Asio ? _asio.OutputLatencyMs : _latencyMs);

    /// <inheritdoc />
    public bool IsExclusive { get; private set; }

    /// <inheritdoc />
    public AudioOutputMode ActiveMode { get; private set; } = AudioOutputMode.Shared;

    /// <inheritdoc />
    public bool SupportsExclusiveMode => true;

    /// <inheritdoc />
    public bool IsDeviceOpen
    {
        get
        {
            lock (_lock)
            {
                return _output is not null || ActiveMode == AudioOutputMode.Asio;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices() => EnumerateDevices();

    /// <summary>出力デバイスの一覧</summary>
    public static IReadOnlyList<AudioDeviceInfo> EnumerateDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out MMDevice? d) ? d?.ID : null;
        return enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Select(x => new AudioDeviceInfo(x.ID, x.FriendlyName, x.ID == defaultId))
            .ToList();
    }

    /// <inheritdoc />
    public IDisposable AddSource(ISampleProvider source, string name) => _mixer.AddSource(source, name);

    /// <inheritdoc />
    public void Start(string? deviceId, int bufferMs) => Start(deviceId, bufferMs, _mode, _asioDriverName);

    /// <inheritdoc />
    public void Start(string? deviceId, int bufferMs, AudioOutputMode mode) => Start(deviceId, bufferMs, mode, _asioDriverName);

    /// <inheritdoc />
    public IReadOnlyList<string> GetAsioDrivers() => AsioEngine.GetDriverNames();

    /// <inheritdoc />
    public void ShowAsioControlPanel(string driverName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(driverName);
        _asio.ShowControlPanel(driverName);
    }

    /// <inheritdoc />
    public void Start(string? deviceId, int bufferMs, AudioOutputMode mode, string? asioDriverName)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _deviceId = deviceId;
            _bufferMs = bufferMs;
            _mode = mode;
            _asioDriverName = asioDriverName;
            StopInternal();
            if (mode == AudioOutputMode.Asio && TryOpenAsio())
            {
                DeviceName = $"ASIO: {_asio.DriverName}";
            }
            else
            {
                OpenWasapi(deviceId);
            }
        }

        DeviceChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>ASIO で開く。開けなければ false（共有モードで開き直す）。</summary>
    private bool TryOpenAsio()
    {
        try
        {
            _asio.Open(_asioDriverName, _mixer);
            ActiveMode = AudioOutputMode.Asio;
            return true;
        }
        catch (Exception ex)
        {
            // ドライバーがない、ほかのアプリが使っている、48kHz に対応しない、など
            _logger.Warn("ASIO で開けないため、共有モードで開きます", ex);
            return false;
        }
    }

    private void OpenWasapi(string? deviceId)
    {
        try
        {
            OpenWithMode(deviceId);
        }
        catch (Exception ex) when (deviceId is not null)
        {
            _logger.Warn($"出力デバイス（{deviceId}）を開けないため、既定のデバイスを使います", ex);
            OpenWithMode(null);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            StopInternal();
        }
    }

    /// <summary>設定の方式で開く。排他モードで開けなければ共有モードで開き直す。</summary>
    private void OpenWithMode(string? deviceId)
    {
        if (_mode == AudioOutputMode.Exclusive)
        {
            try
            {
                OpenInternal(deviceId, exclusive: true);
                return;
            }
            catch (Exception ex)
            {
                // ほかのアプリが排他で使っている、48kHz に対応していない、など
                _logger.Warn("低遅延（排他モード）で開けないため、共有モードで開きます", ex);
                StopInternal();
            }
        }

        OpenInternal(deviceId, exclusive: false);
    }

    private void OpenInternal(string? deviceId, bool exclusive)
    {
        var builder = new WasapiPlayerBuilder().WithEventSync().WithLatency(_bufferMs);
        builder = exclusive ? builder.WithExclusiveMode() : builder.WithSharedMode();
        if (deviceId is null && !exclusive)
        {
            // 既定のデバイスが変わったら自動で追従する（共有モードのみ）
            builder = builder.WithDefaultDeviceStreamRouting();
        }
        else
        {
            // 排他モードはデバイスを決めて開く（既定のデバイスなら今の既定を使う）
            using var enumerator = new MMDeviceEnumerator();
            MMDevice device = deviceId is null
                ? enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
                : enumerator.GetDevice(deviceId);
            builder = builder.WithDevice(device);
        }

        WasapiPlayer output = builder.Build();
        try
        {
            output.Init(_mixer.ToWaveProvider());
            output.PlaybackStopped += OnPlaybackStopped;
            output.Play();
        }
        catch
        {
            output.PlaybackStopped -= OnPlaybackStopped;
            output.Dispose();
            throw;
        }

        _output = output;
        IsExclusive = exclusive;
        ActiveMode = exclusive ? AudioOutputMode.Exclusive : AudioOutputMode.Shared;

        // 実際に使っている遅れ（取れなければ指定したバッファ）
        int actual = output.LatencyMilliseconds;
        _latencyMs = actual > 0 ? actual : _bufferMs;
        DeviceName = output.DeviceFriendlyName ?? "既定のデバイス";
        string mode = exclusive ? "排他モード" : "共有モード";
        _logger.Info($"出力デバイスを開きました: {DeviceName}（{mode}、バッファ {_bufferMs}ms、遅れ {_latencyMs:0}ms）");
    }

    private void StopInternal()
    {
        if (ActiveMode == AudioOutputMode.Asio)
        {
            ActiveMode = AudioOutputMode.Shared;
            _asio.Close();
        }

        if (_output is null)
        {
            return;
        }

        _output.PlaybackStopped -= OnPlaybackStopped;
        _output.Stop();
        _output.Dispose();
        _output = null;
        IsExclusive = false;
    }

    /// <summary>ASIO が止まった（装置が外れた等）ときは、共有モードの既定のデバイスで開き直す。</summary>
    private void OnAsioStopped(object? sender, Exception? e)
    {
        if (e is null)
        {
            return;
        }

        lock (_lock)
        {
            ActiveMode = AudioOutputMode.Shared;
        }

        DeviceName = "（再接続中）";
        DeviceChanged?.Invoke(this, EventArgs.Empty);
        _ = Task.Delay(RecoveryDelay).ContinueWith(_ =>
        {
            try
            {
                Start(null, _bufferMs, AudioOutputMode.Shared, _asioDriverName);
            }
            catch (Exception ex)
            {
                _logger.Error("ASIO が止まったあと、出力デバイスを開き直せませんでした", ex);
                DeviceName = "（出力デバイスなし）";
                DeviceChanged?.Invoke(this, EventArgs.Empty);
            }
        }, TaskScheduler.Default);
    }

    /// <summary>デバイスが外れるなどで止まったときに、既定のデバイスで開き直す。</summary>
    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null)
        {
            return;
        }

        _logger.Warn("出力デバイスが停止しました。既定のデバイスで開き直します", e.Exception);
        DeviceName = "（再接続中）";
        DeviceChanged?.Invoke(this, EventArgs.Empty);
        _ = Task.Delay(RecoveryDelay).ContinueWith(_ =>
        {
            try
            {
                Start(null, _bufferMs);
            }
            catch (Exception ex)
            {
                _logger.Error("出力デバイスを開き直せませんでした", ex);
                DeviceName = "（出力デバイスなし）";
                DeviceChanged?.Invoke(this, EventArgs.Empty);
            }
        }, TaskScheduler.Default);
    }
}
