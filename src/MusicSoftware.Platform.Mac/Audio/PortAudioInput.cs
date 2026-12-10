using System.Runtime.InteropServices;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using NAudio.Wave;
using PortAudioSharp;
using PaStream = PortAudioSharp.Stream;

namespace MusicSoftware.Platform.Mac.Audio;

/// <summary>PortAudio（Mac では Core Audio）による録音。受け取ったサンプルは float のまま通知する。</summary>
public sealed class PortAudioInput : IAudioInputDevice
{
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private readonly PaStream.Callback _callback;
    private PaStream? _stream;
    private float[] _buffer = new float[4096];
    private int _channels;

    /// <summary>作成する（デバイスはまだ開かない）。</summary>
    public PortAudioInput(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _callback = OnCallback;
    }

    /// <inheritdoc />
    public event EventHandler<AudioInputEventArgs>? DataAvailable;

    /// <inheritdoc />
    public event EventHandler<Exception?>? Stopped;

    /// <inheritdoc />
    public bool IsRunning => _stream is not null;

    /// <inheritdoc />
    public WaveFormat? CurrentFormat { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices() =>
        PortAudioDevices.ToInfos(PortAudioDevices.ReadAll(), PortAudio.DefaultInputDevice, output: false);

    /// <inheritdoc />
    public void Start(string? deviceId, WaveFormat requestedFormat)
    {
        ArgumentNullException.ThrowIfNull(requestedFormat);
        lock (_lock)
        {
            StopInternal();
            IReadOnlyList<PortAudioDevice> devices = PortAudioDevices.ReadAll();
            int index = PortAudioDevices.Resolve(devices, deviceId, PortAudio.DefaultInputDevice, output: false);
            if (index < 0)
            {
                throw new InvalidOperationException(deviceId is null ? "録音デバイスがありません。" : $"録音デバイスが見つかりません: {deviceId}");
            }

            DeviceInfo info = PortAudio.GetDeviceInfo(index);
            int channels = InputChannels(requestedFormat.Channels, info.maxInputChannels);
            int sampleRate = requestedFormat.SampleRate;
            PaStream stream;
            try
            {
                stream = OpenStream(index, channels, sampleRate, info.defaultLowInputLatency);
            }
            catch (PortAudioException ex)
            {
                // 希望の周波数に対応しないデバイスは、デバイスの周波数で受け取る（受け取る側が変換する）
                _logger.Info($"録音デバイスが {sampleRate}Hz に対応しないため {info.defaultSampleRate}Hz で開きます（{ex.Message}）");
                sampleRate = (int)info.defaultSampleRate;
                stream = OpenStream(index, channels, sampleRate, info.defaultLowInputLatency);
            }

            _channels = channels;
            CurrentFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
            _stream = stream;
            _logger.Info($"録音デバイスを開きました: {info.name}（{CurrentFormat}）");
        }
    }

    /// <inheritdoc />
    public void Stop()
    {
        bool wasRunning;
        lock (_lock)
        {
            wasRunning = _stream is not null;
            StopInternal();
        }

        if (wasRunning)
        {
            Stopped?.Invoke(this, null);
        }
    }

    /// <inheritdoc />
    public void Dispose() => Stop();

    /// <summary>開くチャンネル数（希望の数とデバイスの最大の小さいほう。最低 1）</summary>
    internal static int InputChannels(int requested, int deviceMax) => Math.Max(1, Math.Min(requested, deviceMax));

    private PaStream OpenStream(int device, int channels, int sampleRate, double latency)
    {
        var parameters = new StreamParameters
        {
            device = device,
            channelCount = channels,
            sampleFormat = SampleFormat.Float32,
            suggestedLatency = latency,
            hostApiSpecificStreamInfo = IntPtr.Zero,
        };
        var stream = new PaStream(parameters, null, sampleRate, PortAudio.FramesPerBufferUnspecified, StreamFlags.NoFlag, _callback, null);
        try
        {
            stream.Start();
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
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
        CurrentFormat = null;
    }

    private StreamCallbackResult OnCallback(
        IntPtr input, IntPtr output, uint frameCount, ref StreamCallbackTimeInfo timeInfo, StreamCallbackFlags statusFlags, IntPtr userData)
    {
        int count = (int)frameCount * _channels;
        if (input == IntPtr.Zero || count == 0)
        {
            return StreamCallbackResult.Continue;
        }

        if (_buffer.Length < count)
        {
            _buffer = new float[count];
        }

        Marshal.Copy(input, _buffer, 0, count);
        try
        {
            DataAvailable?.Invoke(this, new AudioInputEventArgs(_buffer, count));
        }
        catch (Exception ex)
        {
            // 音声のスレッドで例外を外へ出すとアプリが落ちるため、記録だけする
            _logger.Error("録音データの処理中にエラーが発生しました", ex);
        }

        return StreamCallbackResult.Continue;
    }
}
