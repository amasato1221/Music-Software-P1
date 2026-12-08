using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>MIDI コマンドの判定と、シェルのキー割り当ての試験。</summary>
public class ShortcutShellTests
{
    private readonly FakeMode _player = new("player", 10);
    private readonly FakeMode _synth = new("synth", 20);
    private readonly FakeMode _seq = new("sequencer", 30);
    private readonly MemorySettingsStore _settings = new();
    private readonly ImmediateDispatcher _dispatcher = new();
    private readonly RecordingLogger _logger = new();

    private ShellViewModel CreateShell()
    {
        var shell = new ShellViewModel(new[] { _player, _synth, _seq }, _settings, new UpdateCoordinator(new FakeUpdateClient()), _dispatcher, _logger, "0.1.0");
        shell.Initialize();
        return shell;
    }

    private static KeyInput Down(string key, bool ctrl = false, bool shift = false) => new(key, true, false, ctrl, shift, false);

    // ───────────── MidiShortcutFilter ─────────────

    private sealed class FilterHarness
    {
        public FilterHarness()
        {
            var catalog = ShortcutCatalog.Create(new[] { ("player", "プレイヤー"), ("synth", "シンセ") });
            Bindings = new ShortcutBindings(catalog);
            Bindings.SetMidi("Player.PlayPause", new MidiTrigger(MidiTriggerKind.ControlChange, 0, 20));
            Bindings.SetMidi("Player.Mute", new MidiTrigger(MidiTriggerKind.Note, 0, 36));
            Filter = new MidiShortcutFilter(() => Mode, () => new ShortcutRouter(Bindings), id => Executed.Add(id));
        }

        public ShortcutBindings Bindings { get; }

        public MidiShortcutFilter Filter { get; }

        public string Mode { get; set; } = "player";

        public List<string> Executed { get; } = new();
    }

    [Fact]
    public void MIDIフィルター_作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new MidiShortcutFilter(null!, () => null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new MidiShortcutFilter(() => "", null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new MidiShortcutFilter(() => "", () => null!, null!));
        Assert.Throws<ArgumentNullException>(() => new FilterHarness().Filter.BeginLearn(null!));
    }

    [Fact]
    public void MIDIフィルター_そのほかの種類と割り当てのないメッセージ_そのまま渡す()
    {
        var h = new FilterHarness();
        Assert.False(h.Filter.Process(MidiShortcutEventKind.Other, 0, 20, 127));
        Assert.False(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 21, 127));
        h.Mode = "synth";
        Assert.False(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 20, 127));   // ほかのモードのコマンド
        Assert.Empty(h.Executed);
    }

    [Fact]
    public void MIDIフィルター_ノート_押したときだけ動かす_離したときも渡さない()
    {
        var h = new FilterHarness();
        Assert.True(h.Filter.Process(MidiShortcutEventKind.NoteOn, 0, 36, 100));
        Assert.True(h.Filter.Process(MidiShortcutEventKind.NoteOff, 0, 36, 0));
        Assert.Equal(new[] { "Player.Mute" }, h.Executed);
    }

    /// <summary>「前の値 < 64 && 今の値 >= 64」の複数条件網羅（4通り）と境界。</summary>
    [Fact]
    public void MIDIフィルター_CC_64をまたいで上がったときだけ動かす()
    {
        var h = new FilterHarness();
        Assert.True(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 20, 63));   // 前0<64 真・63>=64 偽
        Assert.Empty(h.Executed);
        Assert.True(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 20, 64));   // 真・真（境界）
        Assert.Single(h.Executed);
        Assert.True(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 20, 127));  // 偽・真
        Assert.True(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 20, 0));    // 偽・偽
        Assert.Single(h.Executed);
        Assert.True(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 20, 127));
        Assert.Equal(new[] { "Player.PlayPause", "Player.PlayPause" }, h.Executed);
    }

    [Fact]
    public void MIDIフィルター_登録_ノートオフは捨てて次のノートオンを受け取る_1回で終わる()
    {
        var h = new FilterHarness();
        var learned = new List<MidiTrigger>();
        h.Filter.BeginLearn(learned.Add);
        Assert.True(h.Filter.IsLearning);
        Assert.True(h.Filter.Process(MidiShortcutEventKind.NoteOff, 0, 36, 0));
        Assert.True(h.Filter.IsLearning);
        Assert.True(h.Filter.Process(MidiShortcutEventKind.NoteOn, 2, 36, 100));
        Assert.False(h.Filter.IsLearning);
        Assert.Equal(new[] { new MidiTrigger(MidiTriggerKind.Note, 2, 36) }, learned);
        Assert.Empty(h.Executed);   // 登録中はコマンドを動かさない
    }

    [Fact]
    public void MIDIフィルター_登録_CCを受け取る_やめると受け取らない()
    {
        var h = new FilterHarness();
        var learned = new List<MidiTrigger>();
        h.Filter.BeginLearn(learned.Add);
        Assert.True(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 7, 10));
        Assert.Equal(new MidiTrigger(MidiTriggerKind.ControlChange, 0, 7), learned.Single());

        h.Filter.BeginLearn(learned.Add);
        h.Filter.CancelLearn();
        Assert.False(h.Filter.IsLearning);
        Assert.False(h.Filter.Process(MidiShortcutEventKind.ControlChange, 0, 7, 10));
        Assert.Single(learned);
    }

    // ───────────── ShellViewModel ─────────────

    [Fact]
    public void シェル_保存した割り当てを読む_読めない値は警告して初期値()
    {
        _settings.Sections[ModeIds.App] = new AppSettings
        {
            KeyBindings = new Dictionary<string, string> { ["Player.PlayPause"] = "P", ["Player.Mute"] = "Bad+" },
        };
        ShellViewModel shell = CreateShell();
        Assert.Equal(new[] { new KeyChord("P") }, shell.Shortcuts.KeysOf("Player.PlayPause"));
        Assert.Contains(_logger.Messages, m => m.StartsWith("WARN キー割り当ての保存値を 1 件", StringComparison.Ordinal));
    }

    [Fact]
    public void シェル_読めない値がなければ警告しない()
    {
        CreateShell();
        Assert.DoesNotContain(_logger.Messages, m => m.Contains("キー割り当て", StringComparison.Ordinal));
    }

    [Fact]
    public void シェル_キー_付け替えたキーは元のキーでモードへ_元のキーは渡さない()
    {
        ShellViewModel shell = CreateShell();
        ShortcutBindings b = shell.Shortcuts.Clone();
        b.SetKeys("Player.PlayPause", new[] { new KeyChord("P") });
        shell.ApplyShortcuts(b);
        _player.KeyHandler = k => k.Key == "Space";

        Assert.True(shell.HandleKey(Down("P")));
        Assert.Equal("Key:Space", _player.Calls.Last());

        int calls = _player.Calls.Count;
        Assert.False(shell.HandleKey(Down("Space")));
        Assert.Equal(calls, _player.Calls.Count);   // モードへ渡していない
    }

    [Fact]
    public void シェル_キー_アプリ全体のコマンドを付け替える()
    {
        ShellViewModel shell = CreateShell();
        int opened = 0;
        shell.SettingsRequested += (_, _) => opened++;
        ShortcutBindings b = shell.Shortcuts.Clone();
        b.SetKeys("App.Settings", new[] { new KeyChord("F12") });
        shell.ApplyShortcuts(b);

        Assert.True(shell.HandleKey(Down("F12")));
        Assert.False(shell.HandleKey(new KeyInput("F12", false, false, false, false, false)));   // 離したときは動かない
        Assert.False(shell.HandleKey(Down("OemComma", ctrl: true)));
        Assert.Equal(1, opened);
        Assert.Equal("F12", shell.KeyTextOf("App.Settings"));
    }

    [Fact]
    public void シェル_割り当ての保存_設定へ書き_変更を知らせる()
    {
        ShellViewModel shell = CreateShell();
        int changed = 0;
        shell.ShortcutsChanged += (_, _) => changed++;
        ShortcutBindings b = shell.Shortcuts.Clone();
        b.SetMidi("Player.Mute", new MidiTrigger(MidiTriggerKind.Note, 0, 1));
        shell.ApplyShortcuts(b);

        var saved = (AppSettings)_settings.Sections[ModeIds.App];
        Assert.Equal("Note:0:1", saved.MidiBindings!["Player.Mute"]);
        Assert.Empty(saved.KeyBindings!);
        Assert.Equal(1, changed);
        Assert.Same(b, shell.Shortcuts);
        Assert.Equal("キー割り当てを保存しました", shell.StatusMessage);
        Assert.Throws<ArgumentNullException>(() => shell.ApplyShortcuts(null!));
    }

    [Fact]
    public void シェル_メニューの表記()
    {
        ShellViewModel shell = CreateShell();
        Assert.Equal("Ctrl+,", shell.KeyTextOf("App.Settings"));
        Assert.Equal("Ctrl+2", shell.KeyTextOf("App.Mode.synth"));
        Assert.Equal(string.Empty, shell.KeyTextOf("App.KeyAssign"));
    }

    [Fact]
    public void シェル_コマンドの実行_モードのコマンドは元のキーを押して離す()
    {
        ShellViewModel shell = CreateShell();
        var keys = new List<KeyInput>();
        _player.KeyHandler = k =>
        {
            keys.Add(k);
            return true;
        };

        Assert.True(shell.ExecuteShortcut("Player.Next"));
        Assert.Equal(new[] { new KeyInput("Right", true, false, true, false, false), new KeyInput("Right", false, false, true, false, false) }, keys);

        Assert.False(shell.ExecuteShortcut("Sequencer.PlayStop"));   // 表示中でないモード
        Assert.False(shell.ExecuteShortcut("Nothing"));
    }

    [Fact]
    public void シェル_コマンドの実行_アプリ全体()
    {
        ShellViewModel shell = CreateShell();
        Assert.True(shell.ExecuteShortcut("App.NextMode"));
        Assert.Equal(1, shell.SelectedIndex);
        Assert.True(shell.ExecuteShortcut("App.PreviousMode"));
        Assert.True(shell.ExecuteShortcut("App.PreviousMode"));
        Assert.Equal(2, shell.SelectedIndex);
        Assert.True(shell.ExecuteShortcut("App.Mode.player"));
        Assert.Equal(0, shell.SelectedIndex);

        // 購読者なしでも例外にならない
        Assert.True(shell.ExecuteShortcut("App.Settings"));
        Assert.True(shell.ExecuteShortcut("App.KeyAssign"));
        shell.OpenKeyAssignCommand.Execute(null);
        int opened = 0;
        shell.KeyAssignRequested += (_, _) => opened++;
        Assert.True(shell.ExecuteShortcut("App.KeyAssign"));
        shell.OpenKeyAssignCommand.Execute(null);
        Assert.Equal(2, opened);

        Assert.False(shell.ExecuteAppCommand("App.Unknown"));
    }

    [Fact]
    public void シェル_MIDIコマンド_画面スレッドへ回して実行()
    {
        ShellViewModel shell = CreateShell();
        ShortcutBindings b = shell.Shortcuts.Clone();
        b.SetMidi("App.NextMode", new MidiTrigger(MidiTriggerKind.Note, 0, 60));
        shell.ApplyShortcuts(b);
        int posts = _dispatcher.PostCount;

        Assert.True(shell.MidiShortcuts.Process(MidiShortcutEventKind.NoteOn, 0, 60, 100));
        Assert.Equal(1, shell.SelectedIndex);
        Assert.Equal(posts + 1, _dispatcher.PostCount);
    }

    [Fact]
    public void 設定画面_OKでもキー割り当てを消さない()
    {
        var original = new AppSettings
        {
            KeyBindings = new Dictionary<string, string> { ["A"] = "B" },
            MidiBindings = new Dictionary<string, string> { ["C"] = "D" },
        };
        AppSettings updated = new SettingsViewModel(original, Array.Empty<DeviceChoice>(), Array.Empty<string>()).ToSettings();
        Assert.Same(original.KeyBindings, updated.KeyBindings);
        Assert.Same(original.MidiBindings, updated.MidiBindings);
    }
}

/// <summary>元に戻す・やり直し（Edit.Undo / Edit.Redo）とキー割り当ての組み合わせの試験。</summary>
public class ShortcutUndoTests
{
    private readonly FakeUndoableMode _seq = new("sequencer", 10);
    private readonly FakeMode _player = new("player", 20);
    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel CreateShell()
    {
        var shell = new ShellViewModel(new IModeModule[] { _seq, _player }, _settings, new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), new RecordingLogger(), "0.1.0");
        shell.Initialize();
        return shell;
    }

    private void PushEdit(string name)
    {
        int value = 0;
        _seq.History.RecordChange(name, 0, 1, v => value = v);
    }

    [Fact]
    public void 付け替えたキーで元に戻す_元のCtrlZは渡さない()
    {
        ShellViewModel shell = CreateShell();
        ShortcutBindings b = shell.Shortcuts.Clone();
        b.SetKeys("Edit.Undo", new[] { new KeyChord("F2") });
        shell.ApplyShortcuts(b);
        PushEdit("テンポの変更");

        Assert.False(shell.HandleKey(new KeyInput("Z", true, false, true, false, false)));
        Assert.True(_seq.History.CanUndo);
        Assert.True(shell.HandleKey(new KeyInput("F2", true, false, false, false, false)));
        Assert.False(_seq.History.CanUndo);
        Assert.Equal("元に戻しました：テンポの変更", shell.StatusMessage);
        Assert.Equal("F2", shell.KeyTextOf("Edit.Undo"));
    }

    /// <summary>「押した && 履歴あり」の複数条件網羅（4通り）。</summary>
    [Fact]
    public void 元に戻すキー_押したときで履歴のあるモードだけシェルで処理()
    {
        ShellViewModel shell = CreateShell();
        var up = new KeyInput("Z", false, false, true, false, false);
        var down = up with { IsDown = true };

        Assert.True(shell.HandleKey(down));                  // 真・真：戻すものがなくてもモードへ渡さない
        Assert.DoesNotContain("Key:Z", _seq.Calls);
        Assert.False(shell.HandleKey(up));                   // 偽・真：離したときはモードへ
        Assert.Contains("Key:Z", _seq.Calls);

        shell.SelectedIndex = 1;                             // 履歴のないプレイヤー
        _player.KeyHandler = _ => true;
        Assert.True(shell.HandleKey(down));                  // 真・偽：モードへ
        Assert.True(shell.HandleKey(up));                    // 偽・偽：モードへ
        Assert.Equal(2, _player.Calls.Count(c => c == "Key:Z"));
    }

    [Fact]
    public void MIDIなどからのやり直し()
    {
        ShellViewModel shell = CreateShell();
        PushEdit("音量");
        Assert.True(shell.Undo());
        Assert.True(shell.ExecuteShortcut("Edit.Redo"));
        Assert.True(_seq.History.CanUndo);
        Assert.True(shell.ExecuteShortcut("Edit.Undo"));
        Assert.False(shell.ExecuteShortcut("Edit.Undo"));   // もう戻せない
    }
}
