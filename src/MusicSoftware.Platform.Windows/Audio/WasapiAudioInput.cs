using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Audio;

/// <summary>WASAPI による IAudioInput の実装。受け取ったサンプルは float に変換して通知する。</summary>
public sealed class WasapiAudioInput : IAudioInputDevice
{
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private WasapiRecorder? _capture;
    private float[] _buffer = Array.Empty<float>();

    /// <summary>作成する。</summary>
    public WasapiAudioInput(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public event EventHandler<AudioInputEventArgs>? DataAvailable;

    /// <inheritdoc />
    public event EventHandler<Exception?>? Stopped;

    /// <inheritdoc />
    public bool IsRunning => _capture is not null;

    /// <inheritdoc />
    public WaveFormat? CurrentFormat { get; private set; }

    /// <inheritdoc />
    public TimeSpan Latency
    {
        get
        {
            lock (_lock)
            {
                int ms = _capture?.LatencyMilliseconds ?? 0;
                return TimeSpan.FromMilliseconds(Math.Max(0, ms));
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices()
    {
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
