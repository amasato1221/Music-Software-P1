using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using NAudio.Midi;
using IMidiInput = MusicSoftware.Audio.Midi.IMidiInput;
using MidiMessage = MusicSoftware.Audio.Midi.MidiMessage;

namespace MusicSoftware.Platform.Windows.Midi;

/// <summary>NAudio（WinMM）による IMidiInput の実装。</summary>
public sealed class NAudioMidiInput : IMidiInputDevice
{
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private MidiIn? _midiIn;

    /// <summary>作成する。</summary>
    public NAudioMidiInput(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public event EventHandler<MidiMessage>? MessageReceived;

    /// <inheritdoc />
    public string? CurrentDevice { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<string> GetDevices()
    {
        var list = new List<string>();
        for (int i = 0; i < MidiIn.NumberOfDevices; i++)
        {
            list.Add(MidiIn.DeviceInfo(i).ProductName);
        }

        return list;
    }

    /// <inheritdoc />
    public void Open(string? deviceName)
    {
        lock (_lock)
        {
            CloseInternal();
            IReadOnlyList<string> devices = GetDevices();
            int index = deviceName is null ? 0 : devices.ToList().IndexOf(deviceName);
            if (devices.Count == 0 || index < 0)
            {
                _logger.Info(devices.Count == 0 ? "MIDI 入力デバイスがありません" : $"MIDI 入力デバイスが見つかりません: {deviceName}");
                return;
            }

            try
            {
                var midiIn = new MidiIn(index);
                midiIn.MessageReceived += OnMessageReceived;
                midiIn.Start();
                _midiIn = midiIn;
                CurrentDevice = devices[index];
                _logger.Info($"MIDI 入力デバイスを開きました: {CurrentDevice}");
            }
            catch (Exception ex)
            {
                // 他のアプリが使っている場合など
                _logger.Warn($"MIDI 入力デバイスを開けませんでした: {devices[index]}", ex);
            }
        }
    }

    /// <inheritdoc />
    public void Close()
    {
        lock (_lock)
        {
            CloseInternal();
        }
    }

    /// <inheritdoc />
    public void Dispose() => Close();

    private void CloseInternal()
    {
        if (_midiIn is null)
        {
            return;
        }

        _midiIn.MessageReceived -= OnMessageReceived;
        _midiIn.Stop();
        _midiIn.Dispose();
        _midiIn = null;
        CurrentDevice = null;
    }

    private void OnMessageReceived(object? sender, MidiInMessageEventArgs e)
    {
        MidiMessage? message = MidiMessageParser.Parse(e.RawMessage, (long)e.Timestamp.TotalMilliseconds);
        if (message is { } m)
        {
            MessageReceived?.Invoke(this, m);
        }
    }
}
