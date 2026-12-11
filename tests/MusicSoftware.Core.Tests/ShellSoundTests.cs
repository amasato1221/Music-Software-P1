using System.ComponentModel;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>音を出しているモードの表示と「すべての音を止める」のテスト（U-SH-SND-xx、詳細設計書 2.21、Issue #121）。</summary>
public class ShellSoundTests
{
    private readonly FakeSoundMode _player = new("player", 10);
    private readonly FakeMode _synth = new("synth", 20);
    private readonly FakeSoundMode _seq = new("sequencer", 30);
    private readonly FakeSoundMode _edit = new("audioedit", 40);
    private readonly ImmediateDispatcher _dispatcher = new();
    private readonly RecordingLogger _logger = new();

    private ShellViewModel Create(bool initialize = true)
    {
        var shell = new ShellViewModel(
            new IModeModule[] { _player, _synth, _seq, _edit }, new MemorySettingsStore(), new UpdateCoordinator(new FakeUpdateClient()),
            _dispatcher, _logger, "1.0.0");
        if (initialize)
        {
            shell.Initialize();
        }

        return shell;
    }

    private static List<string> Watch(INotifyPropertyChanged vm)
    {
        var names = new List<string>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName ?? string.Empty);
        return names;
    }

    private static KeyInput CtrlPeriod(bool isDown) => new("OemPeriod", isDown, false, true, false, false);

    // ───────────── 再生中の表示 ─────────────

    [Fact]
    public void U_SH_SND_01_どれも鳴っていなければ空で_モードへ移るは押せない()
    {
        ShellViewModel shell = Create();
        Assert.Equal(string.Empty, shell.SoundingText);
        Assert.False(shell.HasSoundingMode);
        Assert.Empty(shell.SoundingModes);
        Assert.False(shell.ShowSoundingModeCommand.CanExecute(null));
    }

    [Fact]
    public void U_SH_SND_02_1つ鳴ると再生中を出し_画面スレッドへ回して通知する()
    {
        ShellViewModel shell = Create();
        List<string> changed = Watch(shell);
        int posts = _dispatcher.PostCount;
        bool canExecuteChanged = false;
        shell.ShowSoundingModeCommand.CanExecuteChanged += (_, _) => canExecuteChanged = true;

        _seq.SetSounding(true);

        Assert.Equal(posts + 1, _dispatcher.PostCount);
        Assert.Equal("再生中: 名前sequencer", shell.SoundingText);
        Assert.True(shell.HasSoundingMode);
        Assert.Contains(nameof(ShellViewModel.SoundingText), changed);
        Assert.Contains(nameof(ShellViewModel.HasSoundingMode), changed);
        Assert.True(canExecuteChanged);
        Assert.True(shell.ShowSoundingModeCommand.CanExecute(null));
    }

    [Fact]
    public void U_SH_SND_03_2つ鳴るとタブの並び順で読点区切り()
    {
        ShellViewModel shell = Create();
        _seq.SetSounding(true);
        _player.SetSounding(true);
        Assert.Equal("再生中: 名前player、名前sequencer", shell.SoundingText);
        Assert.Equal(new[] { "player", "sequencer" }, shell.SoundingModes.Select(m => m.Id));
    }

    [Fact]
    public void U_SH_SND_04_表示が変わらなければ通知しない()
    {
        ShellViewModel shell = Create();
        _seq.SetSounding(true);
        List<string> changed = Watch(shell);

        _seq.RaiseSoundingChanged();   // 状態は同じまま知らせが来た

        Assert.DoesNotContain(nameof(ShellViewModel.SoundingText), changed);
        Assert.DoesNotContain(nameof(ShellViewModel.HasSoundingMode), changed);
    }

    [Fact]
    public void U_SH_SND_05_止まると空に戻る()
    {
        ShellViewModel shell = Create();
        _seq.SetSounding(true);
        _seq.SetSounding(false);
        Assert.Equal(string.Empty, shell.SoundingText);
        Assert.False(shell.HasSoundingMode);
        Assert.False(shell.ShowSoundingModeCommand.CanExecute(null));
    }

    // ───────────── 音を出しているモードへ移る ─────────────

    [Fact]
    public void U_SH_SND_06_鳴っていなければ移らない()
    {
        ShellViewModel shell = Create();
        Assert.False(shell.ShowSoundingMode());
        Assert.Equal("player", shell.CurrentModeId);
    }

    [Fact]
    public void U_SH_SND_07_今のモードだけが鳴っていれば移らない()
    {
        ShellViewModel shell = Create();
        _player.SetSounding(true);
        Assert.False(shell.ShowSoundingMode());
        Assert.Equal("player", shell.CurrentModeId);
    }

    [Fact]
    public void U_SH_SND_08_鳴っていないモードは飛ばして鳴っているモードへ移る()
    {
        ShellViewModel shell = Create();
        _seq.SetSounding(true);   // synth（音を出さないモード）と並びの途中を飛ばす

        shell.ShowSoundingModeCommand.Execute(null);

        Assert.Equal("sequencer", shell.CurrentModeId);
    }

    [Fact]
    public void U_SH_SND_09_今より後ろを先に探し_端では先頭へ回る()
    {
        ShellViewModel shell = Create();
        _player.SetSounding(true);
        _seq.SetSounding(true);
        shell.SwitchTo("sequencer");
        _edit.SetSounding(false);

        Assert.True(shell.ShowSoundingMode());   // sequencer の後ろ（audioedit は鳴っていない）→ 先頭へ回って player
        Assert.Equal("player", shell.CurrentModeId);

        Assert.True(shell.ShowSoundingMode());   // player の後ろの sequencer
        Assert.Equal("sequencer", shell.CurrentModeId);
    }

    [Fact]
    public void U_SH_SND_10_タブを選ぶ前は先頭から探す()
    {
        ShellViewModel shell = Create(initialize: false);
        _player.SetSounding(true);

        Assert.True(shell.ShowSoundingMode());
        Assert.Equal("player", shell.CurrentModeId);
    }

    // ───────────── すべての音を止める ─────────────

    [Fact]
    public void U_SH_SND_11_すべてのモードの音を止めて表示を消し_ステータスに出す()
    {
        ShellViewModel shell = Create();
        _player.SetSounding(true);
        _seq.SetSounding(true);
        _player.StopKeepsSounding = true;   // 止めても知らせが来ないモードでも表示は作り直す

        Assert.True(shell.StopAllSound());

        Assert.Equal(1, _player.StopCount);
        Assert.Equal(1, _seq.StopCount);
        Assert.Equal(1, _edit.StopCount);
        Assert.Equal("再生中: 名前player", shell.SoundingText);
        Assert.Equal("すべての音を止めました", shell.StatusMessage);
    }

    [Fact]
    public void U_SH_SND_12_1つのモードで失敗してもほかは止めて記録する()
    {
        ShellViewModel shell = Create();
        _player.ThrowOnStop = true;

        Assert.True(shell.StopAllSound());

        Assert.Equal(1, _seq.StopCount);
        Assert.Equal(1, _edit.StopCount);
        Assert.Contains(_logger.Messages, m => m.StartsWith("ERROR モード「名前player」の音を止められませんでした", StringComparison.Ordinal));
    }

    [Fact]
    public void U_SH_SND_13_音を出すモードが1つもなくても動く()
    {
        var plain = new FakeMode("player", 10);
        var shell = new ShellViewModel(new IModeModule[] { plain }, new MemorySettingsStore(), new UpdateCoordinator(new FakeUpdateClient()),
            _dispatcher, _logger, "1.0.0");
        shell.Initialize();

        Assert.True(shell.StopAllSound());
        Assert.False(shell.ShowSoundingMode());
        Assert.Equal(string.Empty, shell.SoundingText);
    }

    [Fact]
    public void U_SH_SND_14_コマンドとMIDIコマンドからも止められる()
    {
        ShellViewModel shell = Create();
        shell.StopAllSoundCommand.Execute(null);
        Assert.Equal(1, _seq.StopCount);

        Assert.True(shell.ExecuteShortcut("App.StopAllSound"));
        Assert.Equal(2, _seq.StopCount);
    }

    // ───────────── キー（Ctrl+.） ─────────────

    [Fact]
    public void U_SH_SND_15_Ctrlピリオドはモードへ渡さず先に止める()
    {
        ShellViewModel shell = Create();
        _player.KeyHandler = _ => true;   // モードがキーを使うと答えても、先にシェルが止める

        Assert.True(shell.HandleKey(CtrlPeriod(isDown: true)));

        Assert.Equal(1, _seq.StopCount);
        Assert.DoesNotContain("Key:OemPeriod", _player.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void U_SH_SND_16_離したときはモードへそのまま渡し_止めない(bool modeHandles)
    {
        ShellViewModel shell = Create();
        _player.KeyHandler = _ => modeHandles;

        Assert.Equal(modeHandles, shell.HandleKey(CtrlPeriod(isDown: false)));

        Assert.Equal(0, _seq.StopCount);
        Assert.Contains("Key:OemPeriod", _player.Calls);
    }

    [Fact]
    public void U_SH_SND_17_ほかのアプリ全体のコマンドは今までどおりモードへ先に渡す()
    {
        ShellViewModel shell = Create();
        _player.KeyHandler = _ => true;

        Assert.True(shell.HandleKey(new KeyInput("Tab", true, false, true, false, false)));   // Ctrl+Tab（次のモードへ）

        Assert.Contains("Key:Tab", _player.Calls);
        Assert.Equal("player", shell.CurrentModeId);
        Assert.Equal(0, _seq.StopCount);
    }

    [Fact]
    public void U_SH_SND_18_キー割り当てで付け替えた先のキーで止まる()
    {
        ShellViewModel shell = Create();
        ShortcutBindings bindings = shell.Shortcuts.Clone();
        bindings.SetKeys("App.StopAllSound", new[] { new KeyChord("F12") });
        shell.ApplyShortcuts(bindings);

        Assert.True(shell.HandleKey(new KeyInput("F12", true, false, false, false, false)));
        Assert.Equal(1, _seq.StopCount);
    }

    // ───────────── ツールチップ ─────────────

    [Fact]
    public void U_SH_SND_19_ツールチップに今のキーを添える_キーがなければ名前だけ()
    {
        ShellViewModel shell = Create();
        Assert.Equal("すべての音を止める（Ctrl+.）", shell.StopAllSoundToolTip);

        List<string> changed = Watch(shell);
        ShortcutBindings bindings = shell.Shortcuts.Clone();
        bindings.SetKeys("App.StopAllSound", Array.Empty<KeyChord>());
        shell.ApplyShortcuts(bindings);

        Assert.Equal("すべての音を止める", shell.StopAllSoundToolTip);
        Assert.Contains(nameof(ShellViewModel.StopAllSoundToolTip), changed);
    }

    [Fact]
    public void U_SH_SND_20_初期のキー割り当てはアプリ全体のCtrlピリオド()
    {
        ShortcutCommand command = ShortcutCatalog.Create(new[] { ("player", "プレイヤー") }).Find("App.StopAllSound")!;
        Assert.Equal(ModeIds.App, command.Scope);
        Assert.Equal("すべての音を止める", command.Name);
        Assert.Equal(new KeyChord("OemPeriod", Ctrl: true), Assert.Single(command.DefaultKeys));
        Assert.Equal("Ctrl+.", command.DefaultKeys[0].DisplayText);
    }
}

/// <summary>音を出すモードの代わり。鳴っているかを自由に変えられる。</summary>
public sealed class FakeSoundMode : IModeModule, ISoundSourceMode
{
    private readonly FakeMode _inner;

    public FakeSoundMode(string id, int order) => _inner = new FakeMode(id, order);

    public string Id => _inner.Id;
    public string DisplayName => _inner.DisplayName;
    public string Description => _inner.Description;
    public int Order => _inner.Order;
    public bool IsAvailable => true;
    public object ViewModel => _inner.ViewModel;
    public List<string> Calls => _inner.Calls;
    public Func<KeyInput, bool> KeyHandler { get => _inner.KeyHandler; set => _inner.KeyHandler = value; }
    public bool IsSounding { get; private set; }
    public int StopCount { get; private set; }
    public bool ThrowOnStop { get; set; }
    public bool StopKeepsSounding { get; set; }

    public event EventHandler? SoundingChanged;

    public void SetSounding(bool value)
    {
        IsSounding = value;
        RaiseSoundingChanged();
    }

    public void RaiseSoundingChanged() => SoundingChanged?.Invoke(this, EventArgs.Empty);

    public void StopSound()
    {
        StopCount++;
        if (ThrowOnStop) throw new InvalidOperationException("停止失敗");
        if (!StopKeepsSounding) IsSounding = false;   // 知らせは送らない（シェルが作り直すことを確かめる）
    }

    public void OnActivated() => _inner.OnActivated();
    public void OnDeactivated() => _inner.OnDeactivated();
    public bool HandleKey(KeyInput key) => _inner.HandleKey(key);
    public Task<bool> CanCloseAsync() => _inner.CanCloseAsync();
    public void SaveState() => _inner.SaveState();
    public void Dispose() => _inner.Dispose();
}
