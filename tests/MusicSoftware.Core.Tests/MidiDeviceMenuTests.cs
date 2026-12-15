using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// ステータスバーの MIDI 表示・機器の一覧・信号の印（詳細設計書 2.25、Issue #175）の試験。
/// 複合条件の MCC 表は docs/tests/共通基盤_テスト仕様書.md 3.30。
/// </summary>
public class MidiDeviceMenuTests
{
    private static readonly string[] Devices = { "鍵盤", "パッド" };

    [Fact]
    public void 引数のnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => MidiDeviceMenu.Build(null!, null));
        Assert.Throws<ArgumentNullException>(() => MidiDeviceMenu.SettingsChoices(null!, null));
        Assert.Throws<ArgumentNullException>(() => MidiDeviceMenu.StatusText(null!));
        Assert.Throws<ArgumentNullException>(() => MidiDeviceMenu.ToolTip(null!));
        Assert.Throws<ArgumentNullException>(() => MidiDeviceMenu.ChangeMessage(null!, Array.Empty<string>()));
        Assert.Throws<ArgumentNullException>(() => MidiDeviceMenu.ChangeMessage(Array.Empty<string>(), null!));
    }

    [Fact]
    public void 一覧_すべてを選択中_先頭に印_機器が並ぶ()
    {
        IReadOnlyList<MidiDeviceMenuItem> items = MidiDeviceMenu.Build(Devices, null);
        Assert.Equal(
            new[]
            {
                new MidiDeviceMenuItem(null, MidiDeviceMenu.AllDevicesName, true, true),
                new MidiDeviceMenuItem("鍵盤", "鍵盤", false, true),
                new MidiDeviceMenuItem("パッド", "パッド", false, true),
            },
            items);
    }

    [Fact]
    public void 一覧_つながっている機器を選択中_その機器に印()
    {
        IReadOnlyList<MidiDeviceMenuItem> items = MidiDeviceMenu.Build(Devices, "パッド");
        Assert.Equal(new[] { false, false, true }, items.Select(i => i.IsSelected));
        Assert.Equal(3, items.Count);
    }

    /// <summary>判定「選んだ機器がある &amp;&amp; 一覧にない」の複数条件網羅（選んでいない／一覧にある／一覧にない）と「一覧が空」。</summary>
    [Fact]
    public void 一覧_選んだ機器が抜かれている_つながっていないと付けて残す_空なら案内も出す()
    {
        IReadOnlyList<MidiDeviceMenuItem> items = MidiDeviceMenu.Build(Array.Empty<string>(), "鍵盤");
        Assert.Equal(
            new[]
            {
                new MidiDeviceMenuItem(null, MidiDeviceMenu.AllDevicesName, false, true),
                new MidiDeviceMenuItem("鍵盤", "鍵盤" + MidiDeviceMenu.NotConnectedSuffix, true, true),
                new MidiDeviceMenuItem(null, MidiDeviceMenu.NoDeviceText, false, false),
            },
            items);

        IReadOnlyList<MidiDeviceMenuItem> some = MidiDeviceMenu.Build(Devices, "ペダル");
        Assert.Equal("ペダル（つながっていません）", some[^1].Text);
        Assert.DoesNotContain(some, i => !i.IsEnabled);
    }

    [Fact]
    public void 一覧_機器がなくすべてを選択中_案内だけを足す_同じ名前は1つにまとめる()
    {
        IReadOnlyList<MidiDeviceMenuItem> empty = MidiDeviceMenu.Build(Array.Empty<string>(), null);
        Assert.Equal(2, empty.Count);
        Assert.False(empty[1].IsEnabled);

        Assert.Equal(2, MidiDeviceMenu.Build(new[] { "鍵盤", "鍵盤" }, null).Count);
    }

    [Fact]
    public void 設定画面の選択肢_先頭はすべて_抜かれた機器は残す()
    {
        Assert.Equal(
            new[] { new DeviceChoice(null, MidiDeviceMenu.AllDevicesName), new DeviceChoice("鍵盤", "鍵盤"), new DeviceChoice("パッド", "パッド") },
            MidiDeviceMenu.SettingsChoices(new[] { "鍵盤", "パッド", "鍵盤" }, "鍵盤"));
        Assert.Equal(2, MidiDeviceMenu.SettingsChoices(Devices, null).Count - 1);
        Assert.Equal(
            new DeviceChoice("ペダル", "ペダル（つながっていません）"),
            MidiDeviceMenu.SettingsChoices(Devices, "ペダル")[^1]);
    }

    [Theory]
    [InlineData(new string[0], "MIDI: 未接続")]
    [InlineData(new[] { "鍵盤" }, "MIDI: 鍵盤")]
    [InlineData(new[] { "鍵盤", "パッド", "ペダル" }, "MIDI: 鍵盤 ほか2台")]
    public void 表示_台数で変える(string[] open, string expected) => Assert.Equal(expected, MidiDeviceMenu.StatusText(open));

    [Fact]
    public void ヒント_未接続なら案内_使っている機器を並べる()
    {
        Assert.StartsWith("MIDI キーボードがつながっていません", MidiDeviceMenu.ToolTip(Array.Empty<string>()), StringComparison.Ordinal);
        Assert.StartsWith("使っている MIDI 機器: 鍵盤、パッド", MidiDeviceMenu.ToolTip(Devices), StringComparison.Ordinal);
    }

    /// <summary>「つないだ機器がある」「外れた機器がある」の複数条件網羅（4通り）。</summary>
    [Theory]
    [InlineData(false, false, null)]
    [InlineData(true, false, "MIDI キーボードをつなぎました: 鍵盤、パッド")]
    [InlineData(false, true, "MIDI キーボードが外れました: ペダル")]
    [InlineData(true, true, "MIDI キーボードをつなぎました: 鍵盤、パッド／MIDI キーボードが外れました: ペダル")]
    public void 知らせ_つないだ外れたの組み合わせ(bool added, bool removed, string? expected)
    {
        string[] a = added ? Devices : Array.Empty<string>();
        string[] r = removed ? new[] { "ペダル" } : Array.Empty<string>();
        Assert.Equal(expected, MidiDeviceMenu.ChangeMessage(a, r));
    }

    /// <summary>判定「前に知らせた || 間隔が足りない」の条件網羅。</summary>
    [Fact]
    public void 印_最初は知らせ_間隔より短いと間引き_間隔を過ぎたらまた知らせる()
    {
        var lamp = new MidiActivityLamp();
        Assert.True(lamp.Pulse(1000));
        Assert.False(lamp.Pulse(1000 + MidiActivityLamp.NotifyIntervalMs - 1));
        Assert.True(lamp.Pulse(1000 + MidiActivityLamp.NotifyIntervalMs));
        Assert.True(MidiActivityLamp.LitMilliseconds > MidiActivityLamp.NotifyIntervalMs);
    }
}

/// <summary>シェルの MIDI 表示・切り替え（Issue #175）。</summary>
public class ShellMidiTests
{
    private readonly MemorySettingsStore _settings = new();
    private readonly ImmediateDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

    private ShellViewModel Create()
    {
        var shell = new ShellViewModel(new[] { new FakeMode("player", 10) }, _settings, new UpdateCoordinator(new FakeUpdateClient()), _dispatcher, new RecordingLogger(), "0.15.0", _time);
        shell.Initialize();
        return shell;
    }

    [Fact]
    public void 初期_未接続()
    {
        ShellViewModel shell = Create();
        Assert.Empty(shell.MidiDevices);
        Assert.Equal("MIDI: 未接続", shell.MidiStatusText);
        Assert.StartsWith("MIDI キーボードがつながっていません", shell.MidiToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public void 機器の更新_表示を変えて通知し_変化があればステータスバーで知らせる()
    {
        ShellViewModel shell = Create();
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        shell.UpdateMidiDevices(new[] { "鍵盤" }, Array.Empty<string>(), Array.Empty<string>());
        Assert.Equal("MIDI: 鍵盤", shell.MidiStatusText);
        Assert.Equal(string.Empty, shell.StatusMessage);
        Assert.Contains(nameof(ShellViewModel.MidiStatusText), changed);
        Assert.Contains(nameof(ShellViewModel.MidiToolTip), changed);
        Assert.Contains(nameof(ShellViewModel.MidiDevices), changed);

        shell.UpdateMidiDevices(new[] { "鍵盤", "パッド" }, new[] { "パッド" }, Array.Empty<string>());
        Assert.Equal("MIDI キーボードをつなぎました: パッド", shell.StatusMessage);
        Assert.Equal(new[] { "鍵盤", "パッド" }, shell.MidiDevices);

        Assert.Throws<ArgumentNullException>(() => shell.UpdateMidiDevices(null!, Array.Empty<string>(), Array.Empty<string>()));
    }

    [Fact]
    public void 機器の切り替え_変わったら保存して知らせ_同じなら何もしない()
    {
        ShellViewModel shell = Create();
        Assert.False(shell.ChangeMidiInputDevice(null));
        Assert.Equal(0, _settings.FlushCount);

        Assert.True(shell.ChangeMidiInputDevice("鍵盤"));
        Assert.Equal("鍵盤", _settings.Load<AppSettings>(ModeIds.App).MidiInputDevice);
        Assert.Equal(1, _settings.FlushCount);
        Assert.Equal("MIDI 機器を切り替えました: 鍵盤", shell.StatusMessage);

        Assert.False(shell.ChangeMidiInputDevice("鍵盤"));
        Assert.Equal(1, _settings.FlushCount);

        Assert.True(shell.ChangeMidiInputDevice(null));
        Assert.Null(shell.AppSettings.MidiInputDevice);
        Assert.Equal("つないだ MIDI 機器をすべて使います", shell.StatusMessage);
    }

    [Fact]
    public void 信号_間引いてUIスレッドで知らせる_購読者がいなくても例外にならない()
    {
        ShellViewModel shell = Create();
        shell.PulseMidiActivity();
        int count = 0;
        shell.MidiActivity += (sender, _) =>
        {
            Assert.Same(shell, sender);
            count++;
        };
        _time.Advance(TimeSpan.FromSeconds(1));
        int posts = _dispatcher.PostCount;
        shell.PulseMidiActivity();
        shell.PulseMidiActivity();
        Assert.Equal(1, count);
        Assert.Equal(posts + 1, _dispatcher.PostCount);
        _time.Advance(TimeSpan.FromMilliseconds(MidiActivityLamp.NotifyIntervalMs));
        shell.PulseMidiActivity();
        Assert.Equal(2, count);
    }
}
