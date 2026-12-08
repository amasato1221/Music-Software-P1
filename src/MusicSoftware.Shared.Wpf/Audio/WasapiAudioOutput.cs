using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Mixing;
using MusicSoftware.Core.Logging;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MusicSoftware.Shared.Wpf.Audio;

/// <summary>
/// 共通ミキサーを WASAPI（共有モード）で鳴らす IAudioOutput の実装。
/// デバイスが外れて止まった場合は、少し待ってから既定のデバイスで開き直す。
/// </summary>
public sealed class WasapiAudioOutput : IAudioOutput, IDisposable
{
    private static readonly TimeSpan RecoveryDelay = TimeSpan.FromSeconds(1);

    private readonly AudioMixer _mixer = new();
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private WasapiPlayer? _output;
    private string? _deviceId;
    private int _bufferMs = 50;
    private bool _disposed;

    /// <summary>作成する（デバイスはまだ開かない）。</summary>
    public WasapiAudioOutput(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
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
    public string DeviceName { get; private set; } = "（未接続）";

    /// <inheritdoc />
    public TimeSpan Latency => TimeSpan.FromMilliseconds(_bufferMs);

    /// <inheritdoc />
    public bool IsDeviceOpen
    {
        get
        {
            lock (_lock)
            {
                return _output is not null;
            }
        }
    }

    /// <summary>出力デバイスの一覧</summary>
    public static IReadOnlyList<AudioDeviceInfo> GetDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out MMDevice? d) ? d?.ID : null;
        return enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Select(x => new AudioDeviceInfo(x.ID, x.FriendlyName, x.ID == defaultId))
            .ToList();
    }

    /// <inheritdoc />
    public IDisposable AddSource(ISampleProvider source, string name) => _mixer.AddSource(source, name);

    /// <summary>
    /// デバイスを開いて鳴らし始める（開き直しにも使う）。失敗した場合は既定のデバイスで再試行する。
    /// </summary>
    /// <param name="deviceId">デバイスID（null は既定のデバイス）</param>
    /// <param name="bufferMs">バッファ（ミリ秒）</param>
    public void Start(string? deviceId, int bufferMs)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _deviceId = deviceId;
            _bufferMs = bufferMs;
            StopInternal();
            try
            {
                OpenInternal(deviceId);
            }
            catch (Exception ex) when (deviceId is not null)
            {
                _logger.Warn($"出力デバイス（{deviceId}）を開けないため、既定のデバイスを使います", ex);
                OpenInternal(null);
            }
        }

        DeviceChanged?.Invoke(this, EventArgs.Empty);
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

    private void OpenInternal(string? deviceId)
    {
        var builder = new WasapiPlayerBuilder().WithSharedMode().WithEventSync().WithLatency(_bufferMs);
        if (deviceId is null)
        {
            // 既定のデバイスが変わったら自動で追従する
            builder = builder.WithDefaultDeviceStreamRouting();
        }
        else
        {
            using var enumerator = new MMDeviceEnumerator();
            builder = builder.WithDevice(enumerator.GetDevice(deviceId));
        }

        WasapiPlayer output = builder.Build();
        output.Init(_mixer.ToWaveProvider());
        output.PlaybackStopped += OnPlaybackStopped;
        output.Play();
        _output = output;
        DeviceName = output.DeviceFriendlyName ?? "既定のデバイス";
        _logger.Info($"出力デバイスを開きました: {DeviceName}（バッファ {_bufferMs}ms）");
    }

    private void StopInternal()
    {
        if (_output is null)
        {
            return;
        }

        _output.PlaybackStopped -= OnPlaybackStopped;
        _output.Stop();
        _output.Dispose();
        _output = null;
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
