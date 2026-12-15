using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Audio.Midi;

/// <summary>
/// MIDI 入力の受け口。元の入力のメッセージを、MIDI コマンドに使ったものを除いてモードへ渡す（詳細設計書 2.9）。
/// モードにはこちらを渡し、デバイスの一覧・開閉は元の入力へそのまま回す。
/// </summary>
public sealed class FilteringMidiInput : IMidiInput, IDisposable
{
    private readonly IMidiInput _inner;
    private bool _disposed;

    /// <summary>作成する。</summary>
    /// <param name="inner">元の MIDI 入力</param>
    public FilteringMidiInput(IMidiInput inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _inner.MessageReceived += OnInnerMessage;
    }

    /// <inheritdoc />
    public event EventHandler<MidiMessage>? MessageReceived;

    /// <summary>MIDI コマンドの判定（null なら全部そのまま渡す）</summary>
    public MidiShortcutFilter? Filter { get; set; }

    /// <inheritdoc />
    public string? CurrentDevice => _inner.CurrentDevice;

    /// <inheritdoc />
    public IReadOnlyList<string> OpenDevices => _inner.OpenDevices;

    /// <summary>つないだ・外れたの知らせ（元の入力のものをそのまま渡す）</summary>
    public event EventHandler<MidiDevicesChangedEventArgs>? DevicesChanged
    {
        add => _inner.DevicesChanged += value;
        remove => _inner.DevicesChanged -= value;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetDevices() => _inner.GetDevices();

    /// <inheritdoc />
    public void Open(string? deviceName) => _inner.Open(deviceName);

    /// <inheritdoc />
    public void Close() => _inner.Close();

    /// <summary>MIDI メッセージの種類を MIDI コマンドの判定用に変える。</summary>
    public static MidiShortcutEventKind ToShortcutKind(MidiMessageType type) => type switch
    {
        MidiMessageType.NoteOn => MidiShortcutEventKind.NoteOn,
        MidiMessageType.NoteOff => MidiShortcutEventKind.NoteOff,
        MidiMessageType.ControlChange => MidiShortcutEventKind.ControlChange,
        _ => MidiShortcutEventKind.Other,
    };

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _inner.MessageReceived -= OnInnerMessage;
    }

    private void OnInnerMessage(object? sender, MidiMessage message)
    {
        MidiShortcutFilter? filter = Filter;
        if (filter is not null && filter.Process(ToShortcutKind(message.Type), message.Channel, message.Data1, message.Data2))
        {
            return;
        }

        MessageReceived?.Invoke(this, message);
    }
}
