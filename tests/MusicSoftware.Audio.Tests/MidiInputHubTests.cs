using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.Audio.Tests;

/// <summary>
/// 複数の MIDI 機器を束ね、抜き差しを見張る <see cref="MidiInputHub"/> の試験（詳細設計書 2.27、Issue #175）。
/// 複合条件の MCC 表は docs/tests/共通基盤_テスト仕様書.md 3.33。
/// </summary>
public class MidiInputHubTests
{
    /// <summary>OS の MIDI 機器の代わり。つながっている機器・開けない機器・失敗を指定できる。</summary>
    internal sealed class FakeMidiWorld
    {
        public List<string> Devices { get; } = new();

        /// <summary>他のアプリが使っている（開いても CurrentDevice が null のまま）</summary>
        public HashSet<string> Busy { get; } = new();

        public HashSet<string> ThrowOnOpen { get; } = new();

        public HashSet<string> ThrowOnClose { get; } = new();

        public bool ThrowOnList { get; set; }

        public int ListCount { get; private set; }

        public List<FakeDevice> Created { get; } = new();

        public IReadOnlyList<string> List()
        {
            ListCount++;
            if (ThrowOnList)
            {
                throw new InvalidOperationException("一覧の失敗");
            }

            return Devices.ToList();
        }

        public FakeDevice Create()
        {
            var device = new FakeDevice(this);
            Created.Add(device);
            return device;
        }
    }

    internal sealed class FakeDevice : IMidiInputDevice
    {
        private readonly FakeMidiWorld _world;

        public FakeDevice(FakeMidiWorld world) => _world = world;

        public event EventHandler<MidiMessage>? MessageReceived;

        public string? CurrentDevice { get; private set; }

        public bool Disposed { get; private set; }

        public string? OpenedName { get; private set; }

        public IReadOnlyList<string> GetDevices() => _world.List();

        public void Open(string? deviceName)
        {
            OpenedName = deviceName;
            if (deviceName is not null && _world.ThrowOnOpen.Contains(deviceName))
            {
                throw new InvalidOperationException("開けない");
            }

            if (deviceName is not null && _world.Devices.Contains(deviceName) && !_world.Busy.Contains(deviceName))
            {
                CurrentDevice = deviceName;
            }
        }

        public void Close() => CurrentDevice = null;

        public void Dispose()
        {
            Disposed = true;
            if (CurrentDevice is not null && _world.ThrowOnClose.Contains(CurrentDevice))
            {
                throw new InvalidOperationException("閉じられない");
            }

            Close();
        }

        public void Raise(MidiMessage message) => MessageReceived?.Invoke(this, message);
    }

    internal sealed class RecordingLogger : IAppLogger
    {
        public List<string> Warnings { get; } = new();

        public void Info(string message)
        {
        }

        public void Warn(string message, Exception? ex = null) => Warnings.Add(message);

        public void Error(string message, Exception? ex = null) => Warnings.Add(message);
    }

    private static MidiMessage Note(int note) => new(MidiMessageType.NoteOn, 0, note, 100, 0, 0);

    private static (MidiInputHub Hub, FakeMidiWorld World, RecordingLogger Logger, List<MidiDevicesChangedEventArgs> Events) Create(params string[] devices)
    {
        var world = new FakeMidiWorld();
        world.Devices.AddRange(devices);
        var logger = new RecordingLogger();
        var hub = new MidiInputHub(world.Create, logger);
        var events = new List<MidiDevicesChangedEventArgs>();
        hub.DevicesChanged += (_, e) => events.Add(e);
        return (hub, world, logger, events);
    }

    // 開いている子（一覧用の1つ目を除く）
    private static List<FakeDevice> Children(FakeMidiWorld world) => world.Created.Skip(1).ToList();

    [Fact]
    public void 作成_引数のnullと作成元がnullを返すのは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new MidiInputHub(null!, NullLogger.Instance));
        Assert.Throws<ArgumentNullException>(() => new MidiInputHub(() => new FakeMidiWorld().Create(), null!));
        Assert.Throws<ArgumentException>(() => new MidiInputHub(() => null!, NullLogger.Instance));
    }

    [Fact]
    public void 作成直後_何も開かず見張りもしない()
    {
        var (hub, world, _, events) = Create("鍵盤");
        Assert.Null(hub.CurrentDevice);
        Assert.Empty(hub.OpenDevices);
        Assert.Null(hub.Target);
        Assert.False(hub.IsWatching);
        // Open する前は確かめない
        Assert.False(hub.Refresh());
        Assert.Equal(0, world.ListCount);
        Assert.Empty(events);
    }

    [Fact]
    public void すべて_つながっている機器を全部開いて知らせる()
    {
        var (hub, _, _, events) = Create("鍵盤", "パッド");
        hub.Open(null);
        Assert.Equal(new[] { "鍵盤", "パッド" }, hub.OpenDevices);
        Assert.Equal("鍵盤、パッド", hub.CurrentDevice);
        MidiDevicesChangedEventArgs e = Assert.Single(events);
        Assert.Equal(new[] { "鍵盤", "パッド" }, e.Added);
        Assert.Empty(e.Removed);
    }

    [Fact]
    public void すべて_機器がなければ何も開かず知らせない()
    {
        var (hub, _, _, events) = Create();
        hub.Open(null);
        Assert.Null(hub.CurrentDevice);
        Assert.Empty(events);
        Assert.False(hub.Refresh());
    }

    [Fact]
    public void 後からつないだ機器を開き_抜いた機器を閉じる()
    {
        var (hub, world, _, events) = Create();
        hub.Open(null);

        world.Devices.Add("鍵盤");
        Assert.True(hub.Refresh());
        Assert.Equal("鍵盤", hub.CurrentDevice);
        Assert.Equal(new[] { "鍵盤" }, events[^1].Added);

        // 変わっていなければ知らせない
        Assert.False(hub.Refresh());

        FakeDevice child = Assert.Single(Children(world));
        world.Devices.Clear();
        Assert.True(hub.Refresh());
        Assert.Null(hub.CurrentDevice);
        Assert.True(child.Disposed);
        Assert.Equal(new[] { "鍵盤" }, events[^1].Removed);
        Assert.Empty(events[^1].Added);
    }

    [Fact]
    public void 入れ替え_つないだ機器と外れた機器を1回で知らせる()
    {
        var (hub, world, _, events) = Create("鍵盤", "パッド", "ペダル");
        hub.Open(null);
        world.Devices.Remove("鍵盤");
        world.Devices.Remove("ペダル");
        world.Devices.Add("ギター");
        Assert.True(hub.Refresh());
        Assert.Equal(new[] { "鍵盤", "ペダル" }, events[^1].Removed);
        Assert.Equal(new[] { "ギター" }, events[^1].Added);
        Assert.Equal(new[] { "パッド", "ギター" }, hub.OpenDevices);
    }

    [Fact]
    public void 名前の指定_その機器だけを開く()
    {
        var (hub, _, _, _) = Create("鍵盤", "パッド");
        hub.Open("パッド");
        Assert.Equal("パッド", hub.Target);
        Assert.Equal(new[] { "パッド" }, hub.OpenDevices);
    }

    [Fact]
    public void 名前の指定_つながっていなければ開かず_つないだら開く()
    {
        var (hub, world, _, events) = Create("鍵盤");
        hub.Open("パッド");
        Assert.Null(hub.CurrentDevice);
        Assert.Empty(events);

        world.Devices.Add("パッド");
        Assert.True(hub.Refresh());
        Assert.Equal(new[] { "パッド" }, hub.OpenDevices);
    }

    [Fact]
    public void 選び直し_すべてから1台にすると他の機器を閉じる()
    {
        var (hub, _, _, events) = Create("鍵盤", "パッド");
        hub.Open(null);
        hub.Open("鍵盤");
        Assert.Equal(new[] { "鍵盤" }, hub.OpenDevices);
        Assert.Equal(new[] { "パッド" }, events[^1].Removed);
        Assert.Empty(events[^1].Added);

        // 1台からすべてに戻すと、残りを開く
        hub.Open(null);
        Assert.Equal(new[] { "鍵盤", "パッド" }, hub.OpenDevices);
        Assert.Equal(new[] { "パッド" }, events[^1].Added);
    }

    [Fact]
    public void 同じ名前の機器は1台だけ使う()
    {
        var (hub, _, _, _) = Create("鍵盤", "鍵盤");
        Assert.Equal(new[] { "鍵盤" }, hub.GetDevices());
        hub.Open(null);
        Assert.Equal(new[] { "鍵盤" }, hub.OpenDevices);
    }

    [Fact]
    public void 開けない機器_繰り返し試さず_抜き差しか選び直しでもう一度試す()
    {
        var (hub, world, _, events) = Create("鍵盤");
        world.Busy.Add("鍵盤");
        hub.Open(null);
        Assert.Null(hub.CurrentDevice);
        Assert.Empty(events);
        FakeDevice failed = Assert.Single(Children(world));
        Assert.True(failed.Disposed);

        // 開けなかった機器は次の確認では試さない
        int created = world.Created.Count;
        Assert.False(hub.Refresh());
        Assert.Equal(created, world.Created.Count);

        // 抜いて挿し直すともう一度試す
        world.Busy.Clear();
        world.Devices.Clear();
        Assert.False(hub.Refresh());
        world.Devices.Add("鍵盤");
        Assert.True(hub.Refresh());
        Assert.Equal("鍵盤", hub.CurrentDevice);

        // 選び直したときももう一度試す
        world.Busy.Add("パッド");
        world.Devices.Add("パッド");
        Assert.False(hub.Refresh());
        world.Busy.Clear();
        hub.Open(null);
        Assert.Equal(new[] { "鍵盤", "パッド" }, hub.OpenDevices);
    }

    [Fact]
    public void 開くときの例外_ログに残して開けなかった扱いにする()
    {
        var (hub, world, logger, _) = Create("鍵盤", "パッド");
        world.ThrowOnOpen.Add("鍵盤");
        hub.Open(null);
        Assert.Equal(new[] { "パッド" }, hub.OpenDevices);
        Assert.Contains(logger.Warnings, w => w.Contains("開けませんでした: 鍵盤", StringComparison.Ordinal));
        Assert.True(Children(world)[0].Disposed);
    }

    [Fact]
    public void 部品を作るときの例外_ログに残して開けなかった扱いにする()
    {
        var world = new FakeMidiWorld();
        world.Devices.Add("鍵盤");
        var logger = new RecordingLogger();
        int calls = 0;
        using var hub = new MidiInputHub(
            () => calls++ == 0 ? world.Create() : throw new InvalidOperationException("作れない"),
            logger);
        hub.Open(null);
        Assert.Null(hub.CurrentDevice);
        Assert.Contains(logger.Warnings, w => w.Contains("開けませんでした: 鍵盤", StringComparison.Ordinal));
    }

    [Fact]
    public void 閉じるときの例外_ログに残して続ける()
    {
        var (hub, world, logger, events) = Create("鍵盤", "パッド");
        world.ThrowOnClose.Add("鍵盤");
        hub.Open(null);
        world.Devices.Clear();
        Assert.True(hub.Refresh());
        Assert.Null(hub.CurrentDevice);
        Assert.Equal(new[] { "鍵盤", "パッド" }, events[^1].Removed);
        Assert.Contains(logger.Warnings, w => w.Contains("閉じるときに失敗", StringComparison.Ordinal));
    }

    [Fact]
    public void 一覧の失敗_空として扱い_開いている機器は閉じない()
    {
        var (hub, world, logger, events) = Create("鍵盤");
        hub.Open(null);
        world.ThrowOnList = true;
        Assert.Empty(hub.GetDevices());
        Assert.False(hub.Refresh());
        Assert.Equal("鍵盤", hub.CurrentDevice);
        Assert.Single(events);
        Assert.Contains(logger.Warnings, w => w.Contains("一覧を取得できません", StringComparison.Ordinal));
    }

    [Fact]
    public void メッセージ_開いているすべての機器から届き_閉じた機器からは届かない()
    {
        var (hub, world, _, _) = Create("鍵盤", "パッド");
        var received = new List<int>();
        hub.Open(null);
        // 購読者がいなくても例外にならない
        Children(world)[0].Raise(Note(1));
        hub.MessageReceived += (sender, m) =>
        {
            Assert.Same(hub, sender);
            received.Add(m.Data1);
        };
        List<FakeDevice> children = Children(world);
        children[0].Raise(Note(60));
        children[1].Raise(Note(36));
        hub.Open("パッド");
        children[0].Raise(Note(61));
        children[1].Raise(Note(37));
        Assert.Equal(new[] { 60, 36, 37 }, received);
    }

    [Fact]
    public void 閉じる_全部閉じて知らせ_その後は確かめない()
    {
        var (hub, world, _, events) = Create("鍵盤", "パッド");
        hub.Open(null);
        hub.Close();
        Assert.Null(hub.CurrentDevice);
        Assert.Equal(new[] { "鍵盤", "パッド" }, events[^1].Removed);
        Assert.All(Children(world), c => Assert.True(c.Disposed));

        // 開いていないときに閉じても知らせない
        int count = events.Count;
        hub.Close();
        Assert.Equal(count, events.Count);

        world.Devices.Add("ペダル");
        Assert.False(hub.Refresh());
    }

    [Fact]
    public void 破棄_全部閉じて一覧用も破棄し_2回目と破棄後の操作は何もしない()
    {
        var (hub, world, _, events) = Create("鍵盤");
        hub.Open(null);
        hub.StartWatching(TimeSpan.FromHours(1));
        hub.Dispose();
        Assert.All(world.Created, c => Assert.True(c.Disposed));
        Assert.False(hub.IsWatching);
        Assert.Null(hub.CurrentDevice);
        hub.Dispose();

        int created = world.Created.Count;
        hub.Open(null);
        hub.StartWatching(TimeSpan.FromHours(1));
        Assert.False(hub.IsWatching);
        Assert.False(hub.Refresh());
        Assert.Equal(created, world.Created.Count);
        Assert.Single(events);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void 見張り_間隔が0以下は例外(int ms)
    {
        var (hub, _, _, _) = Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => hub.StartWatching(TimeSpan.FromMilliseconds(ms)));
    }

    [Fact]
    public void 見張り_一定間隔で確かめて後からつないだ機器を開く()
    {
        var (hub, world, _, _) = Create();
        using var connected = new ManualResetEventSlim();
        hub.DevicesChanged += (_, _) => connected.Set();
        hub.Open(null);
        lock (world)
        {
            world.Devices.Add("鍵盤");
        }

        // 2回目の開始は間隔を変える（前のタイマーは止める）
        hub.StartWatching(TimeSpan.FromHours(1));
        hub.StartWatching(TimeSpan.FromMilliseconds(20));
        Assert.True(hub.IsWatching);
        Assert.True(connected.Wait(TimeSpan.FromSeconds(10)));
        hub.StopWatching();
        Assert.False(hub.IsWatching);
        Assert.Equal("鍵盤", hub.CurrentDevice);
        hub.Dispose();
    }

    [Fact]
    public void タイマーからの確認_例外はログに残し_確認中に呼ばれたら飛ばす()
    {
        var (hub, world, logger, _) = Create();
        hub.Open(null);
        int nested = -1;
        hub.DevicesChanged += (_, _) =>
        {
            // 確認の途中にもう一度呼ばれても、一覧を取り直さない
            int before = world.ListCount;
            hub.RefreshFromTimer();
            nested = world.ListCount - before;
            throw new InvalidOperationException("知らせ先の失敗");
        };
        world.Devices.Add("鍵盤");
        hub.RefreshFromTimer();
        Assert.Equal(0, nested);
        Assert.Contains(logger.Warnings, w => w.Contains("確認に失敗", StringComparison.Ordinal));

        // 失敗の後も続けて確かめられる
        world.Devices.Clear();
        int listed = world.ListCount;
        hub.RefreshFromTimer();
        Assert.Equal(listed + 1, world.ListCount);
    }

    [Fact]
    public void 停止_見張っていなくても例外にならない()
    {
        var (hub, _, _, _) = Create();
        hub.StopWatching();
        Assert.False(hub.IsWatching);
    }

    [Fact]
    public void 変化の内容_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new MidiDevicesChangedEventArgs(null!, Array.Empty<string>()));
        Assert.Throws<ArgumentNullException>(() => new MidiDevicesChangedEventArgs(Array.Empty<string>(), null!));
    }
}
