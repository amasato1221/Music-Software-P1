using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Audio;

/// <summary>
/// WASAPI による IAudioInput の実装。受け取ったサンプルは float に変換して通知する。
/// 出力が ASIO のあいだは、同じ ASIO 装置の入力チャンネルから受け取る（ASIO は入出力を同じ装置で扱うため）。
/// </summary>
public sealed class WasapiAudioInput : IAudioInputDevice, IAsioInputSink
{
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private readonly AsioEngine? _asio;
    private WasapiRecorder? _capture;
    private bool _asioAttached;
    private float[] _buffer = Array.Empty<float>();

    /// <summary>作成する。</summary>
    public WasapiAudioInput(IAppLogger logger)
        : this(logger, null)
    {
    }

    /// <summary>出力と共有する ASIO を指定して作成する。</summary>
    internal WasapiAudioInput(IAppLogger logger, AsioEngine? asio)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _asio = asio;
        if (_asio is not null)
        {
            _asio.Stopped += OnAsioStopped;
        }
    }

    /// <inheritdoc />
    public event EventHandler<AudioInputEventArgs>? DataAvailable;

    /// <inheritdoc />
    public event EventHandler<Exception?>? Stopped;

    /// <inheritdoc />
    public bool IsRunning => _capture is not null || _asioAttached;

    /// <inheritdoc />
    public WaveFormat? CurrentFormat { get; private set; }

    /// <inheritdoc />
    public TimeSpan Latency
    {
        get
        {
            lock (_lock)
            {
                double ms = _asioAttached ? _asio!.InputLatencyMs : _capture?.LatencyMilliseconds ?? 0;
                return TimeSpan.FromMilliseconds(Math.Max(0, ms));
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices()
    {
        if (_asio is { IsOpen: true })
        {
            return AsioRouting.InputChoices(_asio.InputChannelNames);
        }

        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = enumerator.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications, out MMDevice? d) ? d?.ID : null;
        return enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Select(x => new AudioDeviceInfo(x.ID, x.FriendlyName, x.ID == defaultId))
            .ToList();
    }

    /// <inheritdoc />
    public void Start(string? deviceId, WaveFormat requestedFormat)
    {
        ArgumentNullException.ThrowIfNull(requestedFormat);
        lock (_lock)
        {
            StopInternal();
            if (_asio is { IsOpen: true } && _asio.InputChannelNames.Count > 0)
            {
                // 出力が ASIO のときは同じ装置の入力（保存していた ID が WASAPI のものなら既定のチャンネル）
                (int first, int count) = AsioRouting.ParseInput(deviceId, _asio.InputChannelNames.Count);
                CurrentFormat = WaveFormat.CreateIeeeFloatWaveFormat(AsioEngine.SampleRate, count);
                _asio.Attach(this, first, count);
                _asioAttached = true;
                _logger.Info($"ASIO の入力を開きました: {_asio.DriverName}（入力 {first + 1}{(count == 2 ? $"+{first + 2}" : string.Empty)}）");
                return;
            }

            if (deviceId is not null && deviceId.StartsWith(AsioRouting.InputIdPrefix, StringComparison.Ordinal))
            {
                // ASIO をやめたあとに ASIO の入力 ID が残っていたら既定のデバイスにする
                deviceId = null;
            }

            using var enumerator = new MMDeviceEnumerator();
            MMDevice device = deviceId is null
                ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)
                : enumerator.GetDevice(deviceId);

            // 希望の形式（float）で受け取る。共有モードでは Windows 側で自動変換される
            WasapiRecorder capture = new WasapiRecorderBuilder()
                .WithDevice(device)
                .WithSharedMode()
                .WithFormat(WaveFormat.CreateIeeeFloatWaveFormat(requestedFormat.SampleRate, requestedFormat.Channels))
                .Build();

            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnRecordingStopped;
            capture.StartRecording();
            CurrentFormat = capture.WaveFormat;
            _capture = capture;
            _logger.Info($"録音デバイスを開きました: {device.FriendlyName}（{CurrentFormat}、遅れ {capture.LatencyMilliseconds}ms）");
        }
    }

    /// <inheritdoc />
    public void Stop()
    {
        lock (_lock)
        {
            StopInternal();
        }
    }

    /// <inheritdoc />
    public void Dispose() => Stop();

    private void StopInternal()
    {
        if (_asioAttached)
        {
            _asio!.Detach(this);
            _asioAttached = false;
            CurrentFormat = null;
        }

        if (_capture is null)
        {
            return;
        }

        _capture.DataAvailable -= OnDataAvailable;
        _capture.StopRecording();
        _capture.Dispose();
        _capture = null;
        CurrentFormat = null;
    }

    /// <inheritdoc />
    void IAsioInputSink.OnInput(float[] samples, int count) =>
        DataAvailable?.Invoke(this, new AudioInputEventArgs(samples, count));

    /// <summary>出力の ASIO が閉じた・止まったら、ASIO の入力も止める。</summary>
    private void OnAsioStopped(object? sender, Exception? e)
    {
        lock (_lock)
        {
            if (!_asioAttached)
            {
                return;
            }

            _asioAttached = false;
            CurrentFormat = null;
        }

        Stopped?.Invoke(this, e);
    }

    private void OnDataAvailable(ReadOnlySpan<byte> data, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        WaveFormat? format = CurrentFormat;
        if (format is null)
        {
            return;
        }

        int samples = data.Length / Math.Max(1, format.BitsPerSample / 8);
        if (_buffer.Length < samples)
        {
            _buffer = new float[samples];
        }

        int count = SampleConverter.ToFloat(data, format, _buffer);
        DataAvailable?.Invoke(this, new AudioInputEventArgs(_buffer, count));
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
        {
            _logger.Warn("録音デバイスが停止しました", e.Exception);
            lock (_lock)
            {
                _capture?.Dispose();
                _capture = null;
                CurrentFormat = null;
            }
        }

        Stopped?.Invoke(this, e.Exception);
    }
}
