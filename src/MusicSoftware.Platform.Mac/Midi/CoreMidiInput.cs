using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Mac.Native;

namespace MusicSoftware.Platform.Mac.Midi;

/// <summary>Mac の CoreMIDI による MIDI 入力。</summary>
public sealed unsafe class CoreMidiInput : IMidiInputDevice
{
    /// <summary>CoreMIDI から呼ばれたときに相手を探す表（閉じた後に届いた呼び出しは見つからずに捨てる）</summary>
    private static readonly ConcurrentDictionary<nint, CoreMidiInput> Instances = new();
    private static long _nextId;

    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private readonly object _decodeLock = new();
    private readonly MidiByteStreamDecoder _decoder = new();
    private readonly Stopwatch _clock = new();
    private readonly bool _alignTo4 = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
    private nint _id;
    private uint _client;
    private uint _port;

    /// <summary>作成する（デバイスはまだ開かない）。</summary>
    public CoreMidiInput(IAppLogger logger)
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
        nuint count = CoreMidi.MIDIGetNumberOfSources();
        for (nuint i = 0; i < count; i++)
        {
            list.Add(CoreMidi.GetDisplayName(CoreMidi.MIDIGetSource(i)) ?? $"MIDI 入力 {i + 1}");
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
            int index = MidiDeviceChoice.IndexOf(devices, deviceName);
            if (index < 0)
            {
                _logger.Info(devices.Count == 0 ? "MIDI 入力デバイスがありません" : $"MIDI 入力デバイスが見つかりません: {deviceName}");
                return;
            }

            try
            {
                OpenInternal((nuint)index);
                CurrentDevice = devices[index];
                _logger.Info($"MIDI 入力デバイスを開きました: {CurrentDevice}");
            }
            catch (Exception ex)
            {
                CloseInternal();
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

    [UnmanagedCallersOnly]
    private static void OnPackets(IntPtr packetList, IntPtr readProcRefCon, IntPtr sourceRefCon)
    {
        if (Instances.TryGetValue(readProcRefCon, out CoreMidiInput? self))
        {
            self.Receive((byte*)packetList);
        }
    }

    private void Receive(byte* packetList)
    {
        long now = _clock.ElapsedMilliseconds;
        // 分解の途中の状態を守る（開閉の lock とは分けて、閉じる処理と待ち合わない）
        lock (_decodeLock)
        {
            MidiPacketList.Read(packetList, _alignTo4, data => _decoder.Feed(data, raw => Raise(raw, now)));
        }
    }

    private void Raise(int raw, long timestampMs)
    {
        if (MidiMessageParser.Parse(raw, timestampMs) is { } message)
        {
            MessageReceived?.Invoke(this, message);
        }
    }

    private void OpenInternal(nuint sourceIndex)
    {
        _id = (nint)Interlocked.Increment(ref _nextId);
        Instances[_id] = this;
        IntPtr name = CoreMidi.CreateString("Music Software P1");
        try
        {
            Check(CoreMidi.MIDIClientCreate(name, IntPtr.Zero, IntPtr.Zero, out _client), "MIDIClientCreate");
            Check(CoreMidi.MIDIInputPortCreate(_client, name, &OnPackets, _id, out _port), "MIDIInputPortCreate");
            Check(CoreMidi.MIDIPortConnectSource(_port, CoreMidi.MIDIGetSource(sourceIndex), IntPtr.Zero), "MIDIPortConnectSource");
        }
        finally
        {
            CoreMidi.CFRelease(name);
        }

        _clock.Restart();
    }

    private void CloseInternal()
    {
        if (_port != 0)
        {
            CoreMidi.MIDIPortDispose(_port);
            _port = 0;
        }

        if (_client != 0)
        {
            CoreMidi.MIDIClientDispose(_client);
            _client = 0;
        }

        if (_id != 0)
        {
            Instances.TryRemove(_id, out _);
            _id = 0;
        }

        CurrentDevice = null;
    }

    private static void Check(int status, [CallerArgumentExpression(nameof(status))] string? call = null)
    {
        if (status != 0)
        {
            throw new InvalidOperationException($"CoreMIDI の呼び出しに失敗しました（{call}、コード {status}）。");
        }
    }
}

/// <summary>開くデバイスの選び方（Windows 版と同じ決まり）。</summary>
internal static class MidiDeviceChoice
{
    /// <summary>
    /// 開くデバイスの番号。名前の指定がなければ最初のデバイス、指定があればその名前のデバイス。
    /// デバイスがない・見つからないときは -1。
    /// </summary>
    public static int IndexOf(IReadOnlyList<string> devices, string? deviceName)
    {
        if (devices.Count == 0)
        {
            return -1;
        }

        return deviceName is null ? 0 : devices.ToList().IndexOf(deviceName);
    }
}
