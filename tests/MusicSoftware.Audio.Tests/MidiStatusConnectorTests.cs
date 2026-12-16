using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;
using static MusicSoftware.Audio.Tests.MidiInputHubTests;

namespace MusicSoftware.Audio.Tests;

/// <summary>MIDI 入力とステータスバーをつなぐ <see cref="MidiStatusConnector"/> と、IMidiInput の既定の動きの試験（Issue #175）。</summary>
public class MidiStatusConnectorTests
{
    private sealed class QueueDispatcher : IUiDispatcher
    {
        public List<Action> Pending { get; } = new();

        public void Post(Action action) => Pending.Add(action);

        public bool CheckAccess() => true;

        public void RunAll()
        {
            List<Action> actions = Pending.ToList();
            Pending.Clear();
            actions.ForEach(a => a());
        }
    }

    private sealed class MemorySettings : ISettingsStore
    {
        private readonly Dictionary<string, object> _sections = new();

        public T Load<T>(string section) where T : class, new() => _sections.TryGetValue(section, out object? v) ? (T)v : new T();

        public void Save<T>(string section, T value) where T : class => _sections[section] = value;

        public void Flush()
        {
        }
    }

    private sealed class NoUpdate : IUpdateClient
    {
        public bool IsInstalled => false;

        public string? CurrentVersion => null;

        public Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken) => Task.FromResult<UpdateCheckResult?>(null);

        public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) => Task.CompletedTask;

        public void ApplyAndRestart()
        {
        }

        public void ApplyOnExit(bool restart)
        {
        }
    }

    private sealed class OneMode : IModeModule
    {
        public string Id => "player";

        public string DisplayName => "プレイヤー";

        public string Description => "説明";

        public int Order => 1;

        public bool IsAvailable => true;

        public object ViewModel { get; } = new();

        public void OnActivated()
        {
        }

        public void OnDeactivated()
        {
        }

        public bool HandleKey(KeyInput key) => false;

        public Task<bool> CanCloseAsync() => Task.FromResult(true);

        public void SaveState()
        {
        }

        public void Dispose()
        {
        }
    }

    /// <summary>DevicesChanged も OpenDevices も持たない、昔からの1台用の入力。</summary>
    private sealed class PlainMidiInput : IMidiInput
    {
        public event EventHandler<MidiMessage>? MessageReceived;

        public string? CurrentDevice { get; set; }

        public bool HasSubscriber => MessageReceived is not null;

        public IReadOnlyList<string> GetDevices() => Array.Empty<string>();

        public void Open(string? deviceName) => CurrentDevice = deviceName;

        public void Close() => CurrentDevice = null;

        public void Raise() => MessageReceived?.Invoke(this, new MidiMessage(MidiMessageType.NoteOn, 0, 60, 100, 0, 0));
    }

    private static ShellViewModel CreateShell(IUiDispatcher dispatcher) =>
        new(new IModeModule[] { new OneMode() }, new MemorySettings(), new UpdateCoordinator(new NoUpdate()), dispatcher, NullLogger.Instance, "0.15.0");

    [Fact]
    public void 引数のnullは例外()
    {
        var dispatcher = new QueueDispatcher();
        ShellViewModel shell = CreateShell(dispatcher);
        var input = new PlainMidiInput();
        Assert.Throws<ArgumentNullException>(() => MidiStatusConnector.Connect(null!, shell, dispatcher));
        Assert.Throws<ArgumentNullException>(() => MidiStatusConnector.Connect(input, null!, dispatcher));
        Assert.Throws<ArgumentNullException>(() => MidiStatusConnector.Connect(input, shell, null!));
    }

    [Fact]
    public void 束ね役_今の状態を出し_抜き差しを知らせ_外すと見張りを止める()
    {
        var world = new FakeMidiWorld();
        world.Devices.Add("鍵盤");
        using var hub = new MidiInputHub(world.Create, NullLogger.Instance);
        hub.Open(null);
        var dispatcher = new QueueDispatcher();
        ShellViewModel shell = CreateShell(dispatcher);

        IDisposable connection = MidiStatusConnector.Connect(hub, shell, dispatcher);
        // 起動時は表示だけで「つなぎました」は出さない
        Assert.Equal("MIDI: 鍵盤", shell.MidiStatusText);
        Assert.Equal(string.Empty, shell.StatusMessage);
        Assert.True(hub.IsWatching);

        world.Devices.Add("パッド");
        hub.Refresh();
        Assert.Equal("MIDI: 鍵盤", shell.MidiStatusText);   // UI スレッドで反映する
        dispatcher.RunAll();
        Assert.Equal("MIDI: 鍵盤 ほか1台", shell.MidiStatusText);
        Assert.Equal("MIDI キーボードをつなぎました: パッド", shell.StatusMessage);

        // 信号が来たら印を光らせる（UI スレッドで起こす）
        int activity = 0;
        shell.MidiActivity += (_, _) => activity++;
        world.Created[^1].Raise(new MidiMessage(MidiMessageType.NoteOn, 0, 36, 100, 0, 0));
        dispatcher.RunAll();
        Assert.Equal(1, activity);

        connection.Dispose();
        Assert.False(hub.IsWatching);
        world.Devices.Clear();
        hub.Refresh();
        Assert.Empty(dispatcher.Pending);
        // 2回目の Dispose は何もしない
        connection.Dispose();
    }

    [Fact]
    public void 一台用の入力_既定の一覧と知らせで動き_見張りはしない()
    {
        var input = new PlainMidiInput { CurrentDevice = "鍵盤" };
        var dispatcher = new QueueDispatcher();
        ShellViewModel shell = CreateShell(dispatcher);
        using (MidiStatusConnector.Connect(input, shell, dispatcher))
        {
            Assert.Equal("MIDI: 鍵盤", shell.MidiStatusText);
            Assert.True(input.HasSubscriber);
            int activity = 0;
            shell.MidiActivity += (_, _) => activity++;
            input.Raise();
            dispatcher.RunAll();
            Assert.Equal(1, activity);
        }

        Assert.False(input.HasSubscriber);
    }

    [Fact]
    public void 既定の動き_開いている一覧はCurrentDeviceの1台か空_知らせの購読は何もしない()
    {
        IMidiInput input = new PlainMidiInput();
        Assert.Empty(input.OpenDevices);
        ((PlainMidiInput)input).CurrentDevice = "鍵盤";
        Assert.Equal(new[] { "鍵盤" }, input.OpenDevices);
        EventHandler<MidiDevicesChangedEventArgs> handler = (_, _) => { };
        input.DevicesChanged += handler;
        input.DevicesChanged -= handler;
    }

    [Fact]
    public void 受け口_開いている一覧と知らせを元の入力から回す()
    {
        var world = new FakeMidiWorld();
        world.Devices.Add("鍵盤");
        using var hub = new MidiInputHub(world.Create, NullLogger.Instance);
        using var filtering = new FilteringMidiInput(hub);
        var events = new List<MidiDevicesChangedEventArgs>();
        EventHandler<MidiDevicesChangedEventArgs> handler = (_, e) => events.Add(e);
        filtering.DevicesChanged += handler;
        hub.Open(null);
        Assert.Equal(new[] { "鍵盤" }, filtering.OpenDevices);
        Assert.Single(events);
        filtering.DevicesChanged -= handler;
        hub.Close();
        Assert.Single(events);
    }
}
