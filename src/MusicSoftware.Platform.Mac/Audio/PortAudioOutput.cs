using System.Runtime.InteropServices;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Mixing;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using NAudio.Wave;
using PortAudioSharp;
using PaStream = PortAudioSharp.Stream;

namespace MusicSoftware.Platform.Mac.Audio;

/// <summary>共通ミキサーを PortAudio（Mac では Core Audio）で鳴らす IAudioOutput の実装。</summary>
public sealed class PortAudioOutput : IAudioOutputDevice
{
    private readonly AudioMixer _mixer = new();
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private readonly PaStream.Callback _callback;
    private PaStream? _stream;
    private float[] _buffer = new float[4096];
    private int _bufferMs = 50;
    private bool _disposed;

    /// <summary>作成する（デバイスはまだ開かない）。</summary>
    public PortAudioOutput(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        // ネイティブ側から呼ばれる間に片付けられないよう、フィールドで持ち続ける
        _callback = OnCallback;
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
    public TimeSpan Latency => TimeSpan.FromMilliseconds(_bufferMs);

    /// <inheritdoc />
    public bool IsDeviceOpen
    {
        get
        {
            lock (_lock)
            {
                return _stream is not null;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices() =>
        PortAudioDevices.ToInfos(PortAudioDevices.ReadAll(), PortAudio.DefaultOutputDevice, output: true);

    /// <inheritdoc />
    public IDisposable AddSource(ISampleProvider source, string name) => _mixer.AddSource(source, name);

    /// <inheritdoc />
    public void Start(string? deviceId, int bufferMs)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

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
        IReadOnlyList<PortAudioDevice> devices = PortAudioDevices.ReadAll();
        int index = PortAudioDevices.Resolve(devices, deviceId, PortAudio.DefaultOutputDevice, output: true);
        if (index < 0)
        {
            throw new InvalidOperationException(deviceId is null ? "出力デバイスがありません。" : $"出力デバイスが見つかりません: {deviceId}");
        }

        DeviceInfo info = PortAudio.GetDeviceInfo(index);
        var parameters = new StreamParameters
        {
            device = index,
            channelCount = AudioMixer.Channels,
            sampleFormat = SampleFormat.Float32,
            suggestedLatency = Math.Max(info.defaultLowOutputLatency, _bufferMs / 1000.0),
            hostApiSpecificStreamInfo = IntPtr.Zero,
        };
        var stream = new PaStream(null, parameters, AudioMixer.SampleRate, PortAudio.FramesPerBufferUnspecified, StreamFlags.ClipOff, _callback, null);
        try
        {
            stream.Start();
        }
        catch
        {
            stream.Dispose();
            throw;
        }

        _stream = stream;
        DeviceName = info.name;
        _logger.Info($"出力デバイスを開きました: {DeviceName}（バッファ {_bufferMs}ms）");
    }

    private void StopInternal()
    {
        if (_stream is null)
        {
            return;
        }

        _stream.Stop();
        _stream.Dispose();
        _stream = null;
    }

    private StreamCallbackResult OnCallback(
        IntPtr input, IntPtr output, uint frameCount, ref StreamCallbackTimeInfo timeInfo, StreamCallbackFlags statusFlags, IntPtr userData)
    {
        int count = (int)frameCount * AudioMixer.Channels;
        if (_buffer.Length < count)
        {
            _buffer = new float[count];
        }

        Span<float> span = _buffer.AsSpan(0, count);
        try
        {
            int read = _mixer.Read(span);
            span[read..].Clear();
        }
        catch (Exception ex)
        {
            // 音声のスレッドで例外を外へ出すとアプリが落ちるため、無音にして記録する
            span.Clear();
            _logger.Error("音の合成中にエラーが発生しました", ex);
        }

        Marshal.Copy(_buffer, 0, output, count);
        return StreamCallbackResult.Continue;
    }
}
