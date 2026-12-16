using MusicSoftware.Core.DataStorage;
using static MusicSoftware.Core.Tests.DataStorage.FreeSpaceCheckTests;

namespace MusicSoftware.Core.Tests.DataStorage;

/// <summary>録音中の空き容量の見張り（テスト仕様書 3.11）。</summary>
public class RecordingSpaceMonitorTests
{
    private const long MB = FreeSpaceCheck.MB;

    /// <summary>1 秒 1 MB（5 分で 300 MB）</summary>
    private const long Rate = MB;

    private static TimeSpan Sec(double s) => TimeSpan.FromSeconds(s);

    [Fact]
    public void 作るときの引数を確かめる()
    {
        var probe = new FixedProbe(0);

        Assert.Throws<ArgumentNullException>(() => new RecordingSpaceMonitor(null!, "/rec", Rate));
        Assert.Throws<ArgumentException>(() => new RecordingSpaceMonitor(probe, " ", Rate));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RecordingSpaceMonitor(probe, "/rec", 0));
    }

    [Fact]
    public void LowBytes_止める量と5分ぶん()
    {
        var monitor = new RecordingSpaceMonitor(new FixedProbe(0), "/rec", Rate);

        Assert.Equal(RecordingSpaceMonitor.CriticalBytes + (300 * MB), monitor.LowBytes);
    }

    [Fact]
    public void LowBytes_とても大きい速さでもあふれない()
    {
        var monitor = new RecordingSpaceMonitor(new FixedProbe(0), "/rec", long.MaxValue);

        Assert.Equal(long.MaxValue, monitor.LowBytes);
    }

    [Fact]
    public void 十分にあれば何も出さない()
    {
        var probe = new FixedProbe(10_000 * MB);
        var monitor = new RecordingSpaceMonitor(probe, "/rec/a.wav", Rate);

        Assert.Equal(RecordingSpaceSignal.None, monitor.Check(TimeSpan.Zero));
        Assert.Equal(new[] { "/rec/a.wav" }, probe.Paths);
        Assert.Equal(10_000 * MB, monitor.LastFree);
    }

    [Fact]
    public void 間隔より短いあいだは調べ直さない()
    {
        var probe = new FixedProbe(10_000 * MB);
        var monitor = new RecordingSpaceMonitor(probe, "/rec", Rate);

        monitor.Check(Sec(1));
        probe.Free = 50 * MB;                                          // 急に減っても
        Assert.Equal(RecordingSpaceSignal.None, monitor.Check(Sec(5.9))); // 前から 4.9 秒なので調べない
        Assert.Single(probe.Paths);
        Assert.Equal(RecordingSpaceSignal.Critical, monitor.Check(Sec(6))); // ちょうど 5 秒で調べる
        Assert.Equal(2, probe.Paths.Count);
    }

    [Fact]
    public void 分からなければ何も出さない()
    {
        var monitor = new RecordingSpaceMonitor(new FixedProbe(null), "/rec", Rate);

        Assert.Equal(RecordingSpaceSignal.None, monitor.Check(TimeSpan.Zero));
        Assert.Null(monitor.LastFree);
        Assert.Null(monitor.Remaining);
    }

    [Fact]
    public void 少なくなったら1回だけ知らせる()
    {
        var probe = new FixedProbe(RecordingSpaceMonitor.CriticalBytes + (300 * MB)); // ちょうど知らせる量
        var monitor = new RecordingSpaceMonitor(probe, "/rec", Rate);

        Assert.Equal(RecordingSpaceSignal.Low, monitor.Check(TimeSpan.Zero));
        Assert.Equal(Sec(300), monitor.Remaining);
        Assert.Equal(RecordingSpaceSignal.None, monitor.Check(Sec(5)));   // 2 回目は出さない
    }

    [Fact]
    public void 知らせる量より1バイト多ければ知らせない()
    {
        var probe = new FixedProbe(RecordingSpaceMonitor.CriticalBytes + (300 * MB) + 1);
        var monitor = new RecordingSpaceMonitor(probe, "/rec", Rate);

        Assert.Equal(RecordingSpaceSignal.None, monitor.Check(TimeSpan.Zero));
    }

    [Fact]
    public void ほとんど無くなったら1回だけ止める_そのあとは調べない()
    {
        var probe = new FixedProbe(RecordingSpaceMonitor.CriticalBytes);   // ちょうど止める量
        var monitor = new RecordingSpaceMonitor(probe, "/rec", Rate);

        Assert.Equal(RecordingSpaceSignal.Critical, monitor.Check(TimeSpan.Zero));
        Assert.Equal(TimeSpan.Zero, monitor.Remaining);
        Assert.Equal(RecordingSpaceSignal.None, monitor.Check(Sec(60)));
        Assert.Single(probe.Paths);
    }

    [Fact]
    public void 知らせたあとでも減れば止める()
    {
        var probe = new FixedProbe(200 * MB);
        var monitor = new RecordingSpaceMonitor(probe, "/rec", Rate);

        Assert.Equal(RecordingSpaceSignal.Low, monitor.Check(TimeSpan.Zero));
        probe.Free = (RecordingSpaceMonitor.CriticalBytes) + 1;
        Assert.Equal(RecordingSpaceSignal.None, monitor.Check(Sec(5)));   // まだ止める量より多い（もう知らせた）
        probe.Free = 10 * MB;
        Assert.Equal(RecordingSpaceSignal.Critical, monitor.Check(Sec(10)));
    }

    [Fact]
    public void Remaining_止める量より少なければ0()
    {
        var monitor = new RecordingSpaceMonitor(new FixedProbe(1), "/rec", Rate);

        monitor.Check(TimeSpan.Zero);
        Assert.Equal(TimeSpan.Zero, monitor.Remaining);
    }

    [Theory]
    [InlineData(400L, "あと約 5 分")]   // 300 MB ＝ 5 分
    [InlineData(130L, "あと約 1 分")]   // 30 MB ＝ 30 秒 → 1 分より短くても「約 1 分」
    public void LowMessage_残りの分を書く(long freeMb, string expected)
    {
        var monitor = new RecordingSpaceMonitor(new FixedProbe(freeMb * MB), "/rec", Rate);
        monitor.Check(TimeSpan.Zero);

        string text = monitor.LowMessage("録音");

        Assert.Contains($"録音は{expected}で止まります", text);
    }

    [Fact]
    public void LowMessage_調べる前は0分()
    {
        var monitor = new RecordingSpaceMonitor(new FixedProbe(null), "/rec", Rate);

        Assert.Contains("あと約 0 分", monitor.LowMessage("録音"));
    }

    [Fact]
    public void CriticalMessage_止めて保存したことと対処を書く()
    {
        string text = RecordingSpaceMonitor.CriticalMessage("ループ録音");

        Assert.Contains("ループ録音を止めて、そこまでを保存しました", text);
        Assert.Contains("データと容量", text);
    }
}
