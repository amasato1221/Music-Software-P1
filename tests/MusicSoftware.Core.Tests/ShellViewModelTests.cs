using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

public class ShellViewModelTests
{
    private readonly FakeMode _player = new("player", 10);
    private readonly FakeMode _synth = new("synth", 20);
    private readonly FakeMode _seq = new("sequencer", 30);
    private readonly MemorySettingsStore _settings = new();
    private readonly FakeUpdateClient _client = new();
    private readonly ImmediateDispatcher _dispatcher = new();
    private readonly RecordingLogger _logger = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero));

    private ShellViewModel Create(bool initialize = true)
    {
        // わざと順番を崩して渡し、Order 順に並ぶことを確かめる
        var shell = new ShellViewModel(new[] { _seq, _player, _synth }, _settings, new UpdateCoordinator(_client), _dispatcher, _logger, "0.1.0", _time);
        if (initialize)
        {
            shell.Initialize();
        }

        return shell;
    }

    private static KeyInput Key(string key, bool down = true, bool ctrl = true, bool shift = false, bool alt = false) =>
        new(key, down, false, ctrl, shift, alt);

    /// <summary>タイトルの判定「開発者版の版数か」の真・偽。</summary>
    [Theory]
    [InlineData("0.11.0", "Music Software P1  v0.11.0")]
    [InlineData("0.11.0-beta.1", "Music Software P1  v0.11.0-beta.1（開発者版）")]
    public void タイトル_開発者版なら開発者版と付ける(string version, string expected)
    {
        var shell = new ShellViewModel(new[] { _player }, _settings, new UpdateCoordinator(_client), _dispatcher, _logger, version, _time);
        Assert.Equal(expected, shell.WindowTitle);
    }

    [Fact]
    public void 作成_Order順に並ぶ_タイトルにバージョン()
    {
        ShellViewModel shell = Create(initialize: false);
        Assert.Equal(new[] { "player", "synth", "sequencer" }, shell.Modes.Select(m => m.Id));
        Assert.Equal("Music Software P1  v0.1.0", shell.WindowTitle);
        Assert.Equal("0.1.0", shell.AppVersion);
        Assert.Equal(-1, shell.SelectedIndex);
        Assert.Equal("player", shell.SelectedMode.Id);
    }

    [Fact]
    public void 出力デバイス名_変更を通知_更新情報なしならnull()
    {
        ShellViewModel shell = Create();
        var names = new List<string?>();
        shell.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        shell.OutputDeviceName = "スピーカー";
        Assert.Equal("スピーカー", shell.OutputDeviceName);
        Assert.Contains("OutputDeviceName", names);
        Assert.Null(shell.AvailableVersion);
        Assert.Null(shell.ReleaseNotes);
    }

    [Fact]
    public void 作成_モードなし_例外()
    {
        Assert.Throws<ArgumentException>(() => new ShellViewModel(Array.Empty<IModeModule>(), _settings, new UpdateCoordinator(_client), _dispatcher, _logger, "1"));
    }

    [Fact]
    public void 作成_引数null_例外()
    {
        var u = new UpdateCoordinator(_client);
        var modes = new[] { _player };
        Assert.Throws<ArgumentNullException>(() => new ShellViewModel(null!, _settings, u, _dispatcher, _logger, "1"));
        Assert.Throws<ArgumentNullException>(() => new ShellViewModel(modes, null!, u, _dispatcher, _logger, "1"));
        Assert.Throws<ArgumentNullException>(() => new ShellViewModel(modes, _settings, null!, _dispatcher, _logger, "1"));
        Assert.Throws<ArgumentNullException>(() => new ShellViewModel(modes, _settings, u, null!, _logger, "1"));
        Assert.Throws<ArgumentNullException>(() => new ShellViewModel(modes, _settings, u, _dispatcher, null!, "1"));
        Assert.NotNull(new ShellViewModel(modes, _settings, u, _dispatcher, _logger, "1"));
    }

    [Fact]
    public void 初期化_前回のタブを選ぶ()
    {
        _settings.Save(ModeIds.App, new AppSettings { LastModeId = "sequencer" });
        ShellViewModel shell = Create();
        Assert.Equal(2, shell.SelectedIndex);
        Assert.Equal("sequencer", shell.CurrentModeId);
        Assert.Contains("Activated", _seq.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    public void 初期化_前回のタブがない_先頭(string? last)
    {
        _settings.Save(ModeIds.App, new AppSettings { LastModeId = last });
        ShellViewModel shell = Create();
        Assert.Equal(0, shell.SelectedIndex);
    }

    [Fact]
    public void タブ切替_前のモードにDeactivated_新しいモードにActivated()
    {
        ShellViewModel shell = Create();
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        shell.SelectedIndex = 1;
        Assert.Equal(new[] { "Activated", "Deactivated" }, _player.Calls);
        Assert.Equal(new[] { "Activated" }, _synth.Calls);
        Assert.Contains("SelectedIndex", changed);
        Assert.Contains("CurrentModeId", changed);
    }

    [Fact]
    public void タブ切替_同じタブ_何もしない()
    {
        ShellViewModel shell = Create();
        shell.SelectedIndex = 0;
        Assert.Equal(new[] { "Activated" }, _player.Calls);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(99, 2)]
    public void タブ切替_範囲外_丸める(int value, int expected)
    {
        ShellViewModel shell = Create();
        shell.SelectedIndex = value;
        Assert.Equal(expected, shell.SelectedIndex);
    }

    [Fact]
    public void SwitchTo_IDで切り替える_ないIDは無視()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("synth");
        Assert.Equal(1, shell.SelectedIndex);
        shell.SwitchTo("none");
        Assert.Equal(1, shell.SelectedIndex);
        shell.SwitchModeCommand.Execute("sequencer");
        Assert.Equal(2, shell.SelectedIndex);
        shell.SwitchModeCommand.Execute(123);
        Assert.Equal(2, shell.SelectedIndex);
    }

    [Fact]
    public void ステータス_表示して5秒後に消える()
    {
        ShellViewModel shell = Create();
        shell.Report("保存しました");
        Assert.Equal("保存しました", shell.StatusMessage);
        _time.Advance(TimeSpan.FromSeconds(4));
        shell.ClearExpiredStatus();
        Assert.Equal("保存しました", shell.StatusMessage);
        _time.Advance(TimeSpan.FromSeconds(1));
        shell.ClearExpiredStatus();
        Assert.Equal(string.Empty, shell.StatusMessage);
    }

    [Fact]
    public void ステータス_空のとき_消去は何もしない_nullは空文字()
    {
        ShellViewModel shell = Create();
        _time.Advance(TimeSpan.FromSeconds(10));
        shell.ClearExpiredStatus();
        Assert.Equal(string.Empty, shell.StatusMessage);
        shell.Report((string)null!);
        Assert.Equal(string.Empty, shell.StatusMessage);
    }

    [Fact]
    public void キー_モードが処理したらシェルは処理しない()
    {
        _player.KeyHandler = _ => true;
        ShellViewModel shell = Create();
        Assert.True(shell.HandleKey(Key("D2")));
        Assert.Equal(0, shell.SelectedIndex);
        Assert.Contains("Key:D2", _player.Calls);
    }

    /// <summary>
    /// 判定「!IsDown || !Ctrl || Alt」（真ならシェルのショートカットを処理しない）の複数条件網羅（8通り）。
    /// Ctrl+2 を基準に、押した/離した・Ctrl・Alt の組み合わせを確かめる。
    /// </summary>
    [Theory]
    [InlineData(true, true, false, true)]    // 押した・Ctrl・Altなし → 処理する
    [InlineData(true, true, true, false)]    // Alt あり → 処理しない
    [InlineData(true, false, false, false)]  // Ctrl なし → 処理しない
    [InlineData(true, false, true, false)]   // Ctrl なし・Alt あり → 処理しない
    [InlineData(false, true, false, false)]  // 離した → 処理しない（後ろの条件は評価されない）
    [InlineData(false, true, true, false)]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, false)]
    public void キー_ショートカットの条件の組み合わせ(bool down, bool ctrl, bool alt, bool handled)
    {
        ShellViewModel shell = Create();
        Assert.Equal(handled, shell.HandleKey(Key("D2", down, ctrl, false, alt)));
        Assert.Equal(handled ? 1 : 0, shell.SelectedIndex);
    }

    [Theory]
    [InlineData("D1", 0)]
    [InlineData("D3", 2)]
    [InlineData("NumPad2", 1)]
    public void キー_Ctrlと数字_そのタブへ(string key, int expected)
    {
        ShellViewModel shell = Create();
        shell.SelectedIndex = 1;
        Assert.True(shell.HandleKey(Key(key)));
        Assert.Equal(expected, shell.SelectedIndex);
    }

    /// <summary>判定「digit &gt;= 1 &amp;&amp; digit &lt;= Modes.Count」の各条件。</summary>
    [Theory]
    [InlineData("D0")]   // 1未満
    [InlineData("D4")]   // モード数（3）を超える
    [InlineData("A")]    // 数字キーでない（-1）
    public void キー_範囲外の数字や対象外のキー_処理しない(string key)
    {
        ShellViewModel shell = Create();
        Assert.False(shell.HandleKey(Key(key)));
    }

    [Theory]
    [InlineData(false, 0, 1)]
    [InlineData(false, 2, 0)]   // 最後から先頭へ回る
    [InlineData(true, 0, 2)]    // 先頭から最後へ回る
    [InlineData(true, 2, 1)]
    public void キー_CtrlTab_次や前のタブへ回る(bool shift, int from, int to)
    {
        ShellViewModel shell = Create();
        shell.SelectedIndex = from;
        Assert.True(shell.HandleKey(Key("Tab", shift: shift)));
        Assert.Equal(to, shell.SelectedIndex);
    }

    [Fact]
    public void キー_Ctrlカンマ_設定画面を開く要求()
    {
        ShellViewModel shell = Create();
        int count = 0;
        shell.SettingsRequested += (_, _) => count++;
        Assert.True(shell.HandleKey(Key("OemComma")));
        Assert.Equal(1, count);
    }

    [Fact]
    public void キー_Ctrlカンマ_購読者なしでも例外にならない()
    {
        Assert.True(Create().HandleKey(Key("OemComma")));
    }

    [Fact]
    public void キー_null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => Create().HandleKey(null!));
    }

    [Fact]
    public void 各コマンド_要求イベントが出る()
    {
        ShellViewModel shell = Create();
        var events = new List<string>();
        shell.SettingsRequested += (_, _) => events.Add("settings");
        shell.AboutRequested += (_, _) => events.Add("about");
        shell.ExitRequested += (_, _) => events.Add("exit");
        shell.ReleaseNotesRequested += (_, _) => events.Add("notes");
        shell.OpenSettingsCommand.Execute(null);
        shell.OpenAboutCommand.Execute(null);
        shell.ExitCommand.Execute(null);
        Assert.False(shell.ShowReleaseNotesCommand.CanExecute(null));
        Assert.Equal(new[] { "settings", "about", "exit" }, events);
    }

    [Fact]
    public void 各コマンド_購読者なしでも例外にならない()
    {
        ShellViewModel shell = Create();
        shell.OpenSettingsCommand.Execute(null);
        shell.OpenAboutCommand.Execute(null);
        shell.ExitCommand.Execute(null);
    }

    [Fact]
    public async Task 更新_起動時はOFFなら確認しない()
    {
        _settings.Save(ModeIds.App, new AppSettings { AutoUpdate = false });
        ShellViewModel shell = Create();
        Assert.Equal(UpdateState.Disabled, await shell.CheckForUpdateAsync(manual: false));
        Assert.Equal(0, _client.CheckCount);
    }

    [Fact]
    public async Task 更新_ダウンロード完了_再起動ボタンと更新内容が使える()
    {
        _client.Result = new UpdateCheckResult("0.2.0", "変更点");
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: false);
        Assert.True(shell.CanApplyUpdate);
        Assert.True(shell.HasReleaseNotes);
        Assert.True(shell.ApplyUpdateCommand.CanExecute(null));
        Assert.Equal("0.2.0", shell.AvailableVersion);
        Assert.Equal("変更点", shell.ReleaseNotes);
        Assert.Contains("0.2.0", shell.UpdateStatus);
        int notes = 0;
        shell.ReleaseNotesRequested += (_, _) => notes++;
        shell.ShowReleaseNotesCommand.Execute(null);
        Assert.Equal(1, notes);
        int exits = 0;
        shell.ExitRequested += (_, _) => exits++;
        shell.ApplyUpdateCommand.Execute(null);

        // すぐには再起動しない。画面を閉じる依頼を出し、終了処理のあとで適用・再起動する
        Assert.Equal(0, _client.ApplyAndRestartCount);
        Assert.Equal(0, _client.ApplyOnExitCount);
        Assert.Equal(1, exits);
        Assert.True(shell.RestartAfterExit);
        Assert.True(shell.CanApplyUpdate);
    }

    [Fact]
    public void 再起動して更新_準備ができていなければ何もしない()
    {
        ShellViewModel shell = Create();
        int exits = 0;
        shell.ExitRequested += (_, _) => exits++;
        Assert.False(shell.ApplyUpdateCommand.CanExecute(null));
        shell.ApplyUpdateCommand.Execute(null);
        Assert.Equal(0, exits);
        Assert.False(shell.RestartAfterExit);
    }

    [Fact]
    public async Task 再起動して更新_購読者なしでも例外にならない()
    {
        _client.Result = new UpdateCheckResult("0.2.0", null);
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: false);
        shell.ApplyUpdateCommand.Execute(null);
        Assert.True(shell.RestartAfterExit);
    }

    [Fact]
    public async Task 再起動して更新_閉じられたら保存してから適用して再起動する()
    {
        _client.Result = new UpdateCheckResult("0.2.0", null);
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: false);
        shell.ApplyUpdateCommand.Execute(null);

        Assert.True(await shell.CanCloseAsync());
        Assert.True(shell.RestartAfterExit);
        Assert.DoesNotContain("Save", _player.Calls);
        shell.Shutdown(null);

        Assert.Contains("Save", _player.Calls);   // プレイリストなどの保存を通る
        Assert.Equal(1, _client.ApplyOnExitCount);
        Assert.True(_client.LastApplyOnExitRestart);
        Assert.Equal(0, _client.ApplyAndRestartCount);
    }

    [Fact]
    public async Task 再起動して更新_閉じるのをやめたら取りやめ_次に閉じても再起動しない()
    {
        _client.Result = new UpdateCheckResult("0.2.0", null);
        _seq.CanClose = false;
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: false);
        shell.ApplyUpdateCommand.Execute(null);

        Assert.False(await shell.CanCloseAsync());
        Assert.False(shell.RestartAfterExit);

        // あとで × で閉じたときは、終了後に適用するだけで起動し直さない
        _seq.CanClose = true;
        Assert.True(await shell.CanCloseAsync());
        shell.Shutdown(null);
        Assert.Equal(1, _client.ApplyOnExitCount);
        Assert.False(_client.LastApplyOnExitRestart);
    }

    [Fact]
    public async Task 再起動して更新_確認中に例外なら取りやめて例外を伝える()
    {
        _client.Result = new UpdateCheckResult("0.2.0", null);
        _seq.CanCloseException = new InvalidOperationException("確認失敗");
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: false);
        shell.ApplyUpdateCommand.Execute(null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => shell.CanCloseAsync());
        Assert.False(shell.RestartAfterExit);
    }

    /// <summary>判定「再起動して更新を押したか」×「閉じてよいか」の組み合わせ（複数条件網羅）。</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task 再起動して更新_押したかと閉じてよいかの組み合わせ(bool pressed, bool canClose, bool expectedRestart)
    {
        _client.Result = new UpdateCheckResult("0.2.0", null);
        _seq.CanClose = canClose;
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: false);
        if (pressed)
        {
            shell.ApplyUpdateCommand.Execute(null);
        }

        Assert.Equal(canClose, await shell.CanCloseAsync());
        Assert.Equal(expectedRestart, shell.RestartAfterExit);
    }

    [Fact]
    public async Task 更新内容_購読者なしでも例外にならない()
    {
        _client.Result = new UpdateCheckResult("0.2.0", "変更点");
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: false);
        shell.ShowReleaseNotesCommand.Execute(null);
    }

    /// <summary>判定「CanApplyUpdate &amp;&amp; リリースノートが空でない」の組み合わせ。</summary>
    [Theory]
    [InlineData(true, "変更点", true)]
    [InlineData(true, "  ", false)]
    [InlineData(true, null, false)]
    [InlineData(false, "変更点", false)]
    public async Task 更新内容ボタンの表示条件(bool ready, string? notes, bool expected)
    {
        _client.Result = ready ? new UpdateCheckResult("0.2.0", notes) : null;
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: true);
        Assert.Equal(expected, shell.HasReleaseNotes);
    }

    [Fact]
    public async Task 手動確認コマンド_確認する()
    {
        ShellViewModel shell = Create();
        shell.CheckUpdateCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(1, _client.CheckCount);
        Assert.Equal("最新版を使用しています", shell.UpdateStatus);
    }

    [Fact]
    public void 設定の反映_保存して書き出す()
    {
        ShellViewModel shell = Create();
        shell.ApplySettings(new AppSettings { BufferMs = 100 });
        Assert.Equal(100, shell.AppSettings.BufferMs);
        Assert.Equal(1, _settings.FlushCount);
        Assert.Equal("設定を保存しました", shell.StatusMessage);
        Assert.Throws<ArgumentNullException>(() => shell.ApplySettings(null!));
    }

    [Fact]
    public void 出力デバイスの切り替え_変わったら保存して通知()
    {
        ShellViewModel shell = Create();
        Assert.True(shell.ChangeOutputDevice("id-a"));
        Assert.Equal("id-a", shell.AppSettings.OutputDeviceId);
        Assert.Equal("id-a", _settings.Load<AppSettings>(ModeIds.App).OutputDeviceId);
        Assert.Equal(1, _settings.FlushCount);
        Assert.Equal("出力デバイスを切り替えました", shell.StatusMessage);

        // 既定のデバイス（null）へ戻す
        Assert.True(shell.ChangeOutputDevice(null));
        Assert.Null(shell.AppSettings.OutputDeviceId);
        Assert.Equal(2, _settings.FlushCount);
    }

    [Fact]
    public void 出力デバイスの切り替え_同じなら何もしない()
    {
        ShellViewModel shell = Create();
        Assert.False(shell.ChangeOutputDevice(null));
        Assert.Equal(0, _settings.FlushCount);
        Assert.Equal(string.Empty, shell.StatusMessage);

        shell.ChangeOutputDevice("id-a");
        Assert.False(shell.ChangeOutputDevice("id-a"));
        Assert.Equal(1, _settings.FlushCount);
    }

    [Fact]
    public async Task 終了確認_全モードがOKならtrue()
    {
        Assert.True(await Create().CanCloseAsync());
    }

    [Fact]
    public async Task 終了確認_拒否したモードがあればfalse_そのタブへ移る()
    {
        _seq.CanClose = false;
        ShellViewModel shell = Create();
        Assert.False(await shell.CanCloseAsync());
        Assert.Equal("sequencer", shell.CurrentModeId);
    }

    [Fact]
    public async Task 終了処理_各モード保存_設定保存_更新予約_解放()
    {
        _client.Result = new UpdateCheckResult("0.2.0", null);
        ShellViewModel shell = Create();
        await shell.CheckForUpdateAsync(manual: true);
        shell.SelectedIndex = 1;
        var placement = new WindowPlacement { Left = 1, Top = 2, Width = 900, Height = 700 };
        shell.Shutdown(placement);
        Assert.Contains("Save", _player.Calls);
        Assert.Contains("Dispose", _seq.Calls);
        var saved = (AppSettings)_settings.Sections[ModeIds.App];
        Assert.Equal("synth", saved.LastModeId);
        Assert.Same(placement, saved.Window);
        Assert.Equal(1, _client.ApplyOnExitCount);
        Assert.False(_client.LastApplyOnExitRestart);   // × で閉じたときは起動し直さない
    }

    [Fact]
    public void 終了処理_保存や解放で例外_ログに残して続行_位置nullは前の値()
    {
        var previous = new WindowPlacement { Width = 1000 };
        _settings.Save(ModeIds.App, new AppSettings { Window = previous });
        _player.ThrowOnSave = true;
        _synth.ThrowOnDispose = true;
        ShellViewModel shell = Create();
        shell.Shutdown(null);
        Assert.Contains("Save", _seq.Calls);
        Assert.Contains("Dispose", _seq.Calls);
        Assert.Equal(2, _logger.Messages.Count(m => m.StartsWith("ERROR")));
        Assert.Same(previous, ((AppSettings)_settings.Sections[ModeIds.App]).Window);
    }
}

public class SettingsViewModelTests
{
    private static readonly DeviceChoice[] Outputs = { new("dev1", "スピーカー"), new("dev2", "ヘッドホン") };
    private static readonly string[] Midis = { "鍵盤A" };

    [Fact]
    public void 作成_既定や自動の選択肢が先頭に入る()
    {
        var vm = new SettingsViewModel(new AppSettings(), Outputs, Midis);
        Assert.Equal(3, vm.OutputDevices.Count);
        Assert.Null(vm.OutputDevices[0].Id);
        Assert.Equal("既定のデバイス", vm.OutputDevices[0].ToString());
        Assert.Equal(2, vm.MidiDevices.Count);
        Assert.Same(vm.OutputDevices[0], vm.SelectedOutput);
        Assert.Same(vm.MidiDevices[0], vm.SelectedMidi);
        Assert.Equal(50, vm.BufferMs);
        Assert.True(vm.AutoUpdate);
        Assert.Equal(AppSettings.BufferChoices, vm.BufferChoices);
        Assert.False(vm.AudioChanged);
        Assert.False(vm.MidiChanged);
    }

    [Fact]
    public void 作成_保存されたデバイスを選ぶ()
    {
        var vm = new SettingsViewModel(new AppSettings { OutputDeviceId = "dev2", MidiInputDevice = "鍵盤A", BufferMs = 100, AutoUpdate = false }, Outputs, Midis);
        Assert.Equal("dev2", vm.SelectedOutput.Id);
        Assert.Equal("鍵盤A", vm.SelectedMidi.Id);
        Assert.Equal(100, vm.BufferMs);
        Assert.False(vm.AutoUpdate);
    }

    [Fact]
    public void 作成_保存されたデバイスがない_出力は既定を選ぶ_MIDIはつながっていないまま残す_バッファが選択肢外なら50()
    {
        var vm = new SettingsViewModel(new AppSettings { OutputDeviceId = "消えた", MidiInputDevice = "消えた", BufferMs = 33 }, Outputs, Midis);
        Assert.Null(vm.SelectedOutput.Id);
        // 抜いている間に設定を保存しても「すべての機器」に変わらないよう、選んでいた MIDI 機器を残す（Issue #175）
        Assert.Equal("消えた", vm.SelectedMidi.Id);
        Assert.Equal("消えた（つながっていません）", vm.SelectedMidi.ToString());
        Assert.False(vm.MidiChanged);
        Assert.Equal(50, vm.BufferMs);
    }

    /// <summary>判定「出力デバイスが変わった || バッファが変わった || 出力の方式が変わった」の複数条件網羅（8通り）。</summary>
    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(true, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, true)]
    public void 音声出力の変更判定(bool changeDevice, bool changeBuffer, bool changeMode, bool expected)
    {
        var vm = new SettingsViewModel(new AppSettings(), Outputs, Midis);
        if (changeDevice) vm.SelectedOutput = vm.OutputDevices[1];
        if (changeBuffer) vm.BufferMs = 100;
        if (changeMode) vm.OutputMode = vm.OutputModes[1];
        Assert.Equal(expected, vm.AudioChanged);
    }

    [Fact]
    public void 出力の方式_保存値を選ぶ_nullは標準_設定に戻す()
    {
        var vm = new SettingsViewModel(new AppSettings(), Outputs, Midis);
        Assert.Equal(AudioOutputMode.Shared, vm.OutputMode.Value);
        Assert.Equal(new[] { AudioOutputMode.Shared, AudioOutputMode.Exclusive }, vm.OutputModes.Select(c => c.Value));   // ASIO ドライバーなし

        vm = new SettingsViewModel(new AppSettings { OutputMode = AudioOutputMode.Exclusive }, Outputs, Midis);
        Assert.Equal(AudioOutputMode.Exclusive, vm.OutputMode.Value);
        Assert.Equal(AudioOutputMode.Exclusive, vm.ToSettings().OutputMode);
        Assert.False(vm.AudioChanged);

        vm.OutputMode = null!;
        Assert.Equal(AudioOutputMode.Shared, vm.OutputMode.Value);
        Assert.Equal(AudioOutputMode.Shared, vm.ToSettings().OutputMode);
        Assert.True(vm.AudioChanged);
    }

    private static readonly string[] Asio = { "ASIO4ALL v2", "Focusrite USB ASIO" };

    /// <summary>
    /// 判定の最後の項「ASIO を選んでいる && ドライバーが変わった」の真・真／真・偽（前の 3 項はすべて偽）。
    /// 偽・真／偽・偽は次のテスト。
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void 音声出力の変更判定_ASIOドライバー(bool changeDriver, bool expected)
    {
        var vm = new SettingsViewModel(new AppSettings { OutputMode = AudioOutputMode.Asio, AsioDriverName = Asio[0] }, Outputs, Midis, Asio);
        Assert.True(vm.IsAsioSelected);
        if (changeDriver) vm.SelectedAsioDriver = Asio[1];
        Assert.Equal(expected, vm.AudioChanged);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 音声出力の変更判定_ASIO以外ではドライバーを変えても開き直さない(bool changeDriver)
    {
        var vm = new SettingsViewModel(new AppSettings { OutputMode = AudioOutputMode.Shared, AsioDriverName = Asio[0] }, Outputs, Midis, Asio);
        Assert.False(vm.IsAsioSelected);
        if (changeDriver) vm.SelectedAsioDriver = Asio[1];
        Assert.False(vm.AudioChanged);              // 偽・真／偽・偽
        Assert.Equal(changeDriver ? Asio[1] : Asio[0], vm.ToSettings().AsioDriverName);
    }

    [Fact]
    public void ASIO_ドライバーがあれば選択肢に出る_保存したドライバーを選ぶ()
    {
        var vm = new SettingsViewModel(new AppSettings { OutputMode = AudioOutputMode.Asio, AsioDriverName = Asio[1] }, Outputs, Midis, new[] { Asio[0], Asio[1], Asio[1] });
        Assert.Equal(3, vm.OutputModes.Count);
        Assert.Equal(AudioOutputMode.Asio, vm.OutputMode.Value);
        Assert.Equal(Asio, vm.AsioDrivers);         // 重複は 1 つにする
        Assert.Equal(Asio[1], vm.SelectedAsioDriver);
        Assert.True(vm.IsAsioSelected);
        Assert.False(vm.AudioChanged);
        AppSettings s = vm.ToSettings();
        Assert.Equal((AudioOutputMode.Asio, Asio[1]), (s.OutputMode, s.AsioDriverName));
    }

    [Fact]
    public void ASIO_保存したドライバーがなければ最初のドライバー_nullを選ぶと最初に戻す()
    {
        var vm = new SettingsViewModel(new AppSettings { OutputMode = AudioOutputMode.Asio, AsioDriverName = "消えた" }, Outputs, Midis, Asio);
        Assert.Equal(Asio[0], vm.SelectedAsioDriver);
        Assert.True(vm.AudioChanged);               // ドライバー名が変わったので開き直す
        vm.SelectedAsioDriver = Asio[1];
        vm.SelectedAsioDriver = null;
        Assert.Equal(Asio[0], vm.SelectedAsioDriver);
    }

    [Fact]
    public void ASIO_ドライバーがなければ選択肢に出さず_保存値がASIOなら標準に戻す_ドライバー名は残す()
    {
        var vm = new SettingsViewModel(new AppSettings { OutputMode = AudioOutputMode.Asio, AsioDriverName = "外した装置" }, Outputs, Midis);
        Assert.Equal(2, vm.OutputModes.Count);
        Assert.Equal(AudioOutputMode.Shared, vm.OutputMode.Value);
        Assert.Empty(vm.AsioDrivers);
        Assert.Null(vm.SelectedAsioDriver);
        Assert.True(vm.AudioChanged);               // 方式が変わった
        Assert.Equal("外した装置", vm.ToSettings().AsioDriverName);
    }

    [Fact]
    public void ASIO_方式を変えるとドライバー欄の表示が変わる()
    {
        var vm = new SettingsViewModel(new AppSettings(), Outputs, Midis, Asio);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.OutputMode = vm.OutputModes[0];          // 同じ値では通知しない
        Assert.Empty(changed);
        vm.OutputMode = vm.OutputModes[2];
        Assert.True(vm.IsAsioSelected);
        Assert.Equal(new[] { nameof(vm.OutputMode), nameof(vm.IsAsioSelected) }, changed);
    }

    /// <summary>ドライバー設定のボタン「開く処理がある && ドライバーを選んでいる」の複数条件網羅（4通り）。</summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void ASIO_ドライバーの設定ボタン(bool hasAction, bool hasDriver, bool expected)
    {
        string? opened = null;
        var vm = new SettingsViewModel(new AppSettings(), Outputs, Midis, hasDriver ? Asio : null)
        {
            AsioControlPanel = hasAction ? d => opened = d : null,
        };
        Assert.Equal(expected, vm.ShowAsioControlPanelCommand.CanExecute(null));
        if (expected)
        {
            int raised = 0;
            vm.ShowAsioControlPanelCommand.CanExecuteChanged += (_, _) => raised++;
            vm.SelectedAsioDriver = Asio[1];
            Assert.Equal(1, raised);
            vm.SelectedAsioDriver = Asio[1];          // 同じ値では通知しない
            Assert.Equal(1, raised);
            vm.ShowAsioControlPanelCommand.Execute(null);
            Assert.Equal(Asio[1], opened);
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("出力 50ms（共有モード）", true)]
    public void 今の遅れ_文字があるときだけ表示する(string? text, bool expected)
    {
        var vm = new SettingsViewModel(new AppSettings(), Outputs, Midis) { LatencyText = text };
        Assert.Equal(text, vm.LatencyText);
        Assert.Equal(expected, vm.HasLatencyText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 出力の方式_選べるかは作る側が決める_既定は選べない(bool supported)
    {
        Assert.False(new SettingsViewModel(new AppSettings(), Outputs, Midis).IsOutputModeSupported);
        Assert.Equal(supported, new SettingsViewModel(new AppSettings(), Outputs, Midis) { IsOutputModeSupported = supported }.IsOutputModeSupported);
    }

    [Fact]
    public void MIDIの変更判定_とnullの選択は先頭に戻す()
    {
        var vm = new SettingsViewModel(new AppSettings(), Outputs, Midis);
        vm.SelectedMidi = vm.MidiDevices[1];
        Assert.True(vm.MidiChanged);
        vm.SelectedMidi = null!;
        Assert.False(vm.MidiChanged);
        vm.SelectedOutput = null!;
        Assert.Null(vm.SelectedOutput.Id);
    }

    [Fact]
    public void 設定へ反映_画面の値と元の値を引き継ぐ()
    {
        var window = new WindowPlacement();
        var vm = new SettingsViewModel(new AppSettings { LastModeId = "synth", Window = window, LastSeenVersion = "0.1.0" }, Outputs, Midis)
        {
            BufferMs = 80,
            AutoUpdate = false,
            SendCrashReports = true,
        };
        vm.SelectedOutput = vm.OutputDevices[2];
        vm.SelectedMidi = vm.MidiDevices[1];
        AppSettings s = vm.ToSettings();
        Assert.Equal(("synth", "dev2", 80, "鍵盤A", false), (s.LastModeId, s.OutputDeviceId, s.BufferMs, s.MidiInputDevice, s.AutoUpdate));
        Assert.Same(window, s.Window);
        Assert.Equal("0.1.0", s.LastSeenVersion);
        Assert.True(s.SendCrashReports);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void 不具合の送信_未回答はOFFで表示(bool? saved, bool expected)
    {
        Assert.Equal(expected, new SettingsViewModel(new AppSettings { SendCrashReports = saved }, Outputs, Midis).SendCrashReports);
    }

    [Fact]
    public void 引数null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SettingsViewModel(null!, Outputs, Midis));
        Assert.Throws<ArgumentNullException>(() => new SettingsViewModel(new AppSettings(), null!, Midis));
        Assert.Throws<ArgumentNullException>(() => new SettingsViewModel(new AppSettings(), Outputs, null!));
    }
}
