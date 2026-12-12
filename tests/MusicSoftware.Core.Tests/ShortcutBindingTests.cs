using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.Tests;

/// <summary>キー割り当ての保存値・振り分け・衝突の試験。</summary>
public class ShortcutBindingTests
{
    private static readonly (string, string)[] Modes =
    {
        (ModeIds.Player, "プレイヤー"), (ModeIds.Synth, "シンセ"), (ModeIds.Sequencer, "シーケンサー"),
    };

    private readonly ShortcutCatalog _catalog = ShortcutCatalog.Create(Modes);

    private ShortcutBindings NewBindings() => new(_catalog);

    private static KeyInput Down(string key, bool ctrl = false, bool shift = false, bool alt = false) => new(key, true, false, ctrl, shift, alt);

    // ───────────── ShortcutBindings ─────────────

    [Fact]
    public void 割り当て_作成_nullは例外() => Assert.Throws<ArgumentNullException>(() => new ShortcutBindings(null!));

    [Fact]
    public void 割り当て_初期値()
    {
        ShortcutBindings b = NewBindings();
        Assert.Equal(new[] { new KeyChord("Space") }, b.KeysOf("Player.PlayPause"));
        Assert.Empty(b.KeysOf("Nothing"));
        Assert.Null(b.MidiOf("Player.PlayPause"));
        Assert.False(b.IsKeyCustomized("Player.PlayPause"));
        Assert.False(b.IsMidiCustomized("Player.PlayPause"));
        Assert.Empty(b.ExportKeys());
        Assert.Empty(b.ExportMidi());
    }

    [Fact]
    public void 割り当て_読み込み_nullは何もしない() => Assert.Equal(0, NewBindings().Load(null, null));

    [Fact]
    public void 割り当て_読み込み_正しい値_なし_知らないID_読めない値()
    {
        ShortcutBindings b = NewBindings();
        int invalid = b.Load(
            new Dictionary<string, string>
            {
                ["Player.PlayPause"] = "P|Ctrl+P|P",     // 重なりは1つにまとめる
                ["Player.Mute"] = string.Empty,          // なし
                ["Future.Command"] = "Ctrl+Q",           // 一覧にないIDは残す
                ["Player.Next"] = "Ctrl+Right|Win+X",    // 読めない
            },
            new Dictionary<string, string>
            {
                ["Player.PlayPause"] = "CC:0:20",
                ["Player.Mute"] = string.Empty,          // なし（初期値と同じ）
                ["Future.Command"] = "Note:0:1",         // 一覧にないIDは残す
                ["Player.Next"] = "Bad",                 // 読めない
            });

        Assert.Equal(2, invalid);
        Assert.Equal(new[] { new KeyChord("P"), new KeyChord("P", Ctrl: true) }, b.KeysOf("Player.PlayPause"));
        Assert.Empty(b.KeysOf("Player.Mute"));
        Assert.Equal(new[] { new KeyChord("Right", Ctrl: true) }, b.KeysOf("Player.Next"));
        Assert.Equal(new MidiTrigger(MidiTriggerKind.ControlChange, 0, 20), b.MidiOf("Player.PlayPause"));
        Assert.False(b.IsMidiCustomized("Player.Mute"));

        Assert.Equal(
            new Dictionary<string, string> { ["Player.PlayPause"] = "P|Ctrl+P", ["Player.Mute"] = string.Empty, ["Future.Command"] = "Ctrl+Q" },
            b.ExportKeys());
        Assert.Equal(
            new Dictionary<string, string> { ["Player.PlayPause"] = "CC:0:20", ["Future.Command"] = "Note:0:1" },
            b.ExportMidi());
    }

    [Fact]
    public void 割り当て_キーの設定_初期値と同じなら変更なしに戻る()
    {
        ShortcutBindings b = NewBindings();
        b.SetKeys("Player.PlayPause", new[] { new KeyChord("P"), new KeyChord("P") });
        Assert.True(b.IsKeyCustomized("Player.PlayPause"));
        Assert.Equal(new[] { new KeyChord("P") }, b.KeysOf("Player.PlayPause"));

        b.SetKeys("Player.PlayPause", new[] { new KeyChord("Space") });
        Assert.False(b.IsKeyCustomized("Player.PlayPause"));

        b.SetKeys("Player.PlayPause", Array.Empty<KeyChord>());
        b.ResetKeys("Player.PlayPause");
        Assert.False(b.IsKeyCustomized("Player.PlayPause"));
        Assert.Throws<ArgumentException>(() => b.SetKeys("Nothing", Array.Empty<KeyChord>()));
    }

    [Fact]
    public void 割り当て_MIDIの設定とnullで解除()
    {
        ShortcutBindings b = NewBindings();
        var trigger = new MidiTrigger(MidiTriggerKind.Note, 0, 36);
        b.SetMidi("Player.Mute", trigger);
        Assert.Equal(trigger, b.MidiOf("Player.Mute"));
        Assert.True(b.IsMidiCustomized("Player.Mute"));
        b.SetMidi("Player.Mute", null);
        Assert.Null(b.MidiOf("Player.Mute"));
        Assert.Throws<ArgumentException>(() => b.SetMidi("Nothing", trigger));
    }

    [Fact]
    public void 割り当て_複製は別物_すべて初期値で知らないIDも消える()
    {
        ShortcutBindings b = NewBindings();
        b.Load(new Dictionary<string, string> { ["Future.A"] = "Q" }, new Dictionary<string, string> { ["Future.B"] = "CC:0:1" });
        b.SetKeys("Player.Mute", new[] { new KeyChord("N") });
        b.SetMidi("Player.Mute", new MidiTrigger(MidiTriggerKind.Note, 0, 1));

        ShortcutBindings copy = b.Clone();
        copy.SetKeys("Player.Mute", new[] { new KeyChord("B") });
        Assert.Equal(new[] { new KeyChord("N") }, b.KeysOf("Player.Mute"));
        Assert.Equal(b.ExportMidi(), copy.ExportMidi());
        Assert.Equal("Q", copy.ExportKeys()["Future.A"]);

        copy.ResetAll();
        Assert.Empty(copy.ExportKeys());
        Assert.Empty(copy.ExportMidi());
        Assert.NotEmpty(b.ExportKeys());
    }

    [Fact]
    public void 割り当て_キーの表示()
    {
        Assert.Equal("（なし）", ShortcutBindings.FormatKeys(Array.Empty<KeyChord>()));
        Assert.Equal("Ctrl+Y, Ctrl+Shift+Z", ShortcutBindings.FormatKeys(new[] { new KeyChord("Y", true), new KeyChord("Z", true, true) }));
    }

    // ───────────── ShortcutRouter ─────────────

    [Fact]
    public void 振り分け_null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new ShortcutRouter(null!));
        var router = new ShortcutRouter(NewBindings());
        Assert.Throws<ArgumentNullException>(() => router.Resolve(null!, ModeIds.Player));
        Assert.Throws<ArgumentNullException>(() => router.ResolveMidi(null!, ModeIds.Player));
    }

    [Fact]
    public void 振り分け_初期値のキー_そのままモードへ()
    {
        var router = new ShortcutRouter(NewBindings());
        KeyRoute route = router.Resolve(Down("Back"), ModeIds.Sequencer);
        Assert.Equal(KeyRouteKind.Translated, route.Kind);
        Assert.Equal("Sequencer.Delete", route.CommandId);
        Assert.Equal(Down("Back"), route.Key);   // 2つ目の初期値でも読み替えない
    }

    [Fact]
    public void 振り分け_付け替えたキー_元のキーに読み替え_離したときも()
    {
        ShortcutBindings b = NewBindings();
        b.SetKeys("Player.PlayPause", new[] { new KeyChord("P", Ctrl: true) });
        var router = new ShortcutRouter(b);

        KeyRoute up = router.Resolve(new KeyInput("P", false, true, true, false, false), ModeIds.Player);
        Assert.Equal(KeyRouteKind.Translated, up.Kind);
        Assert.Equal(new KeyInput("Space", false, true, false, false, false), up.Key);

        // 使われなくなった Space はプレイヤーへ渡さない
        Assert.Equal(KeyRouteKind.Blocked, router.Resolve(Down("Space"), ModeIds.Player).Kind);

        // ほかのモードの Space はそのまま
        KeyRoute seq = router.Resolve(Down("Space"), ModeIds.Sequencer);
        Assert.Equal(KeyRouteKind.Translated, seq.Kind);
        Assert.Equal("Sequencer.PlayStop", seq.CommandId);
    }

    [Fact]
    public void 振り分け_アプリ全体のコマンド_付け替え後の初期値はどのモードでも渡さない()
    {
        ShortcutBindings b = NewBindings();
        b.SetKeys("App.Settings", new[] { new KeyChord("F12") });
        var router = new ShortcutRouter(b);
        KeyRoute route = router.Resolve(Down("F12"), ModeIds.Synth);
        Assert.Equal(KeyRouteKind.AppCommand, route.Kind);
        Assert.Equal("App.Settings", route.CommandId);
        Assert.Null(route.Key);
        Assert.Equal(KeyRouteKind.Blocked, router.Resolve(Down("OemComma", ctrl: true), ModeIds.Synth).Kind);
    }

    [Fact]
    public void 振り分け_関係ないキー_そのまま()
    {
        var router = new ShortcutRouter(NewBindings());
        KeyInput key = Down("A");
        KeyRoute route = router.Resolve(key, ModeIds.Synth);
        Assert.Equal(KeyRouteKind.PassThrough, route.Kind);
        Assert.Same(key, route.Key);
        Assert.Null(route.CommandId);
    }

    [Fact]
    public void 振り分け_元のキーがないモードのコマンドと_同じ場所の重なりは先のものを使う()
    {
        var catalog = new ShortcutCatalog(
            new[]
            {
                new ShortcutCommand("M.NoKey", "m", "元のキーなし", Array.Empty<KeyChord>()),
                new ShortcutCommand("M.First", "m", "先", new[] { new KeyChord("F1") }),
                new ShortcutCommand("M.Second", "m", "後", new[] { new KeyChord("F2") }),
            },
            Array.Empty<ReservedKeys>(),
            new Dictionary<string, string>());
        var b = new ShortcutBindings(catalog);
        b.SetKeys("M.NoKey", new[] { new KeyChord("F3") });
        b.SetMidi("M.NoKey", new MidiTrigger(MidiTriggerKind.Note, 0, 1));
        b.SetKeys("M.Second", new[] { new KeyChord("F1") });
        var router = new ShortcutRouter(b);

        Assert.Equal(KeyRouteKind.PassThrough, router.Resolve(Down("F3"), "m").Kind);
        Assert.Null(router.ResolveMidi(new MidiTrigger(MidiTriggerKind.Note, 0, 1), "m"));
        Assert.Equal("M.First", router.Resolve(Down("F1"), "m").CommandId);
        Assert.Equal(KeyRouteKind.Blocked, router.Resolve(Down("F2"), "m").Kind);
    }

    [Fact]
    public void 振り分け_MIDI_表示中のモード_アプリ全体_なし()
    {
        ShortcutBindings b = NewBindings();
        var cc = new MidiTrigger(MidiTriggerKind.ControlChange, 0, 20);
        var note = new MidiTrigger(MidiTriggerKind.Note, 0, 36);
        b.SetMidi("Player.PlayPause", cc);
        b.SetMidi("App.NextMode", note);
        var router = new ShortcutRouter(b);

        Assert.Equal("Player.PlayPause", router.ResolveMidi(cc, ModeIds.Player)!.Id);
        Assert.Null(router.ResolveMidi(cc, ModeIds.Synth));
        Assert.Equal("App.NextMode", router.ResolveMidi(note, ModeIds.Synth)!.Id);
    }

    // ───────────── ShortcutConflicts ─────────────

    [Fact]
    public void 衝突_引数の誤り_例外()
    {
        ShortcutBindings b = NewBindings();
        var chord = new KeyChord("F1");
        var trigger = new MidiTrigger(MidiTriggerKind.Note, 0, 1);
        Assert.Throws<ArgumentNullException>(() => ShortcutConflicts.FindKeyConflicts(null!, "Player.Mute", chord));
        Assert.Throws<ArgumentNullException>(() => ShortcutConflicts.FindMidiConflicts(null!, "Player.Mute", trigger));
        Assert.Throws<ArgumentNullException>(() => ShortcutConflicts.FindReserved(null!, "Player.Mute", chord));
        Assert.Throws<ArgumentException>(() => ShortcutConflicts.FindKeyConflicts(b, "Nothing", chord));
    }

    [Fact]
    public void 衝突_キー_同じモードとアプリ全体は重なり_ほかのモードと自分は重ならない()
    {
        ShortcutBindings b = NewBindings();
        Assert.Equal(new[] { "Player.PlayPause" }, ShortcutConflicts.FindKeyConflicts(b, "Player.Mute", new KeyChord("Space")).Select(c => c.Id));
        Assert.Empty(ShortcutConflicts.FindKeyConflicts(b, "Player.PlayPause", new KeyChord("Space")));    // 自分
        Assert.Equal(
            new[] { "Player.PlayPause", "Sequencer.PlayStop", "AudioEdit.PlayStop", "Recorder.PauseResume" },
            ShortcutConflicts.FindKeyConflicts(b, "App.KeyAssign", new KeyChord("Space")).Select(c => c.Id));   // アプリ全体は全モードと
        Assert.Equal(
            new[] { "App.Settings" },
            ShortcutConflicts.FindKeyConflicts(b, "Player.Mute", new KeyChord("OemComma", Ctrl: true)).Select(c => c.Id));
        Assert.Empty(ShortcutConflicts.FindKeyConflicts(b, "Player.Mute", new KeyChord("Q")));   // シーケンサーの Q とは重ならない
    }

    [Fact]
    public void 衝突_MIDI()
    {
        ShortcutBindings b = NewBindings();
        var trigger = new MidiTrigger(MidiTriggerKind.ControlChange, 0, 20);
        b.SetMidi("Player.PlayPause", trigger);
        Assert.Equal(new[] { "Player.PlayPause" }, ShortcutConflicts.FindMidiConflicts(b, "App.NextMode", trigger).Select(c => c.Id));
        Assert.Empty(ShortcutConflicts.FindMidiConflicts(b, "Sequencer.PlayStop", trigger));
        Assert.Empty(ShortcutConflicts.FindMidiConflicts(b, "Player.PlayPause", trigger));
        Assert.Empty(ShortcutConflicts.FindMidiConflicts(b, "Player.Mute", new MidiTrigger(MidiTriggerKind.ControlChange, 1, 20)));
    }

    [Theory]
    [InlineData("Player.Mute", "LeftCtrl", false, false, "Ctrl・Shift・Alt だけでは割り当てられません")]
    [InlineData("Player.Mute", "F4", false, true, "Windows の「閉じる」に使います")]          // アプリ全体の予約はどのモードでも
    [InlineData("Player.Mute", "A", false, false, null)]                                    // プレイヤーに鍵盤はない
    [InlineData("Sequencer.Quantize", "A", false, false, "シーケンサーの鍵盤に使います")]
    [InlineData("Sequencer.Quantize", "A", true, false, null)]                              // Ctrl 付きは鍵盤ではない
    [InlineData("App.KeyAssign", "P", false, false, "シンセの鍵盤に使います")]                // アプリ全体は全モードの鍵盤と
    [InlineData("App.KeyAssign", "C", true, false, null)]
    [InlineData("App.KeyAssign", "C", false, true, null)]
    public void 衝突_使えないキー(string commandId, string key, bool ctrl, bool alt, string? expected)
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(Modes.Append((ShortcutCatalog.SamplerScope, "サンプラー")).ToList());
        Assert.Equal(expected, ShortcutConflicts.FindReserved(new ShortcutBindings(catalog), commandId, new KeyChord(key, ctrl, false, alt)));
    }

    [Fact]
    public void 衝突_使えないキー_サンプラーのパッド()
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(Modes.Append((ShortcutCatalog.SamplerScope, "サンプラー")).ToList());
        Assert.Equal("サンプラーのパッド・鍵盤に使います", ShortcutConflicts.FindReserved(new ShortcutBindings(catalog), "App.KeyAssign", new KeyChord("C")));
    }

    // Issue #123：Mac ではキー割り当て画面で ⌘Q を選ぶと理由が出て、Alt+F4 は使える
    [Theory]
    [InlineData("Player.Mute", "Q", true, false, "Mac の「終了」（⌘Q）に使います")]
    [InlineData("Sequencer.Quantize", "W", true, false, "Mac の「ウィンドウを閉じる」（⌘W）に使います")]
    [InlineData("App.KeyAssign", "H", true, false, "Mac の「隠す」（⌘H）に使います")]
    [InlineData("Player.Mute", "F4", false, true, null)]
    [InlineData("Sequencer.Quantize", "A", false, false, "シーケンサーの鍵盤に使います")]
    public void 衝突_Macの使えないキー(string commandId, string key, bool ctrl, bool alt, string? expected)
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(Modes, OsKind.MacOS);
        Assert.Equal(expected, ShortcutConflicts.FindReserved(new ShortcutBindings(catalog), commandId, new KeyChord(key, ctrl, false, alt)));
    }
}
