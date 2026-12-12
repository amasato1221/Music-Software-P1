using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.Tests;

/// <summary>キー割り当ての部品（KeyChord・MidiTrigger・ReservedKeys・ShortcutCatalog）の試験。</summary>
public class ShortcutModelTests
{
    private static readonly (string, string)[] Modes =
    {
        (ModeIds.Player, "プレイヤー"), (ModeIds.Synth, "シンセ"), (ModeIds.Sequencer, "シーケンサー"),
    };

    // ───────────── KeyChord ─────────────

    [Theory]
    [InlineData("LeftCtrl", true)]
    [InlineData("RightAlt", true)]
    [InlineData("System", true)]
    [InlineData("A", false)]
    public void KeyChord_修飾キーの判定(string key, bool expected) => Assert.Equal(expected, KeyChord.IsModifierKey(key));

    [Fact]
    public void KeyChord_キー入力から作る_nullは例外()
    {
        Assert.Equal(new KeyChord("Z", true, true, false), KeyChord.From(new KeyInput("Z", true, false, true, true, false)));
        Assert.Throws<ArgumentNullException>(() => KeyChord.From(null!));
    }

    [Theory]
    [InlineData("A", "A", false, false, false)]
    [InlineData("Ctrl+Shift+Alt+F5", "F5", true, true, true)]
    [InlineData(" ctrl + shift + Z ", "Z", true, true, false)]  // 大文字小文字・空白を問わない
    [InlineData("Alt+Space", "Space", false, false, true)]
    public void KeyChord_読める(string text, string key, bool ctrl, bool shift, bool alt)
    {
        Assert.True(KeyChord.TryParse(text, out KeyChord chord));
        Assert.Equal(new KeyChord(key, ctrl, shift, alt), chord);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl+")]           // キーが空（判定の左側が真）
    [InlineData("Ctrl+LeftShift")]  // 修飾キーだけ（左側が偽・右側が真）
    [InlineData("Win+A")]           // 知らない修飾キー
    public void KeyChord_読めない(string? text)
    {
        Assert.False(KeyChord.TryParse(text, out KeyChord chord));
        Assert.Equal(string.Empty, chord.Key);
    }

    /// <summary>「キー・Ctrl・Shift・Alt がすべて同じ」の条件網羅（1つずつ違う場合とすべて同じ場合）。</summary>
    [Theory]
    [InlineData("A", true, true, true, true)]
    [InlineData("B", true, true, true, false)]
    [InlineData("A", false, true, true, false)]
    [InlineData("A", true, false, true, false)]
    [InlineData("A", true, true, false, false)]
    public void KeyChord_キー入力と一致するか(string key, bool ctrl, bool shift, bool alt, bool expected)
    {
        var chord = new KeyChord("A", true, true, true);
        Assert.Equal(expected, chord.Matches(new KeyInput(key, true, false, ctrl, shift, alt)));
    }

    [Fact]
    public void KeyChord_一致_nullは例外() => Assert.Throws<ArgumentNullException>(() => new KeyChord("A").Matches(null!));

    [Fact]
    public void KeyChord_キー入力に戻す_押した離した繰り返しは指定どおり()
    {
        KeyInput input = new KeyChord("Up", Shift: true).ToInput(isDown: false, isRepeat: true);
        Assert.Equal(new KeyInput("Up", false, true, false, true, false), input);
    }

    [Theory]
    [InlineData("OemComma", true, false, false, "Ctrl+,", "Ctrl+OemComma")]  // 表記の置き換えあり
    [InlineData("D1", true, true, true, "Ctrl+Shift+Alt+1", "Ctrl+Shift+Alt+D1")]  // 数字キー
    [InlineData("Delete", false, false, false, "Delete", "Delete")]  // 長さが2でない
    [InlineData("F1", false, false, false, "F1", "F1")]              // D で始まらない
    [InlineData("DX", false, true, false, "Shift+DX", "Shift+DX")]   // 2文字目が数字でない
    [InlineData("Left", false, false, true, "Alt+←", "Alt+Left")]
    public void KeyChord_表示と保存の文字列(string key, bool ctrl, bool shift, bool alt, string display, string saved)
    {
        var chord = new KeyChord(key, ctrl, shift, alt);
        Assert.Equal(display, chord.DisplayText);
        Assert.Equal(saved, chord.ToString());
    }

    // ───────────── MidiTrigger ─────────────

    [Theory]
    [InlineData("Note:0:60", MidiTriggerKind.Note, 0, 60)]
    [InlineData("CC:15:127", MidiTriggerKind.ControlChange, 15, 127)]
    [InlineData("CC:3:0", MidiTriggerKind.ControlChange, 3, 0)]
    public void MidiTrigger_読める(string text, MidiTriggerKind kind, int channel, int number)
    {
        Assert.True(MidiTrigger.TryParse(text, out MidiTrigger trigger));
        Assert.Equal(new MidiTrigger(kind, channel, number), trigger);
        Assert.Equal(text, trigger.ToString());
    }

    /// <summary>「チャンネルが読めない || 15 超 || 番号が読めない || 127 超」の条件網羅。</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("Note:0")]       // 区切りが足りない
    [InlineData("PB:0:1")]       // 知らない種類
    [InlineData("Note:a:1")]     // チャンネルが読めない
    [InlineData("Note:-1:1")]    // 符号は読まない
    [InlineData("Note:16:1")]    // チャンネルが 15 超
    [InlineData("Note:0:x")]     // 番号が読めない
    [InlineData("CC:0:128")]     // 番号が 127 超
    public void MidiTrigger_読めない(string? text) => Assert.False(MidiTrigger.TryParse(text, out _));

    [Theory]
    [InlineData(MidiTriggerKind.Note, 0, 60, "ノート C4（ch1）")]
    [InlineData(MidiTriggerKind.Note, 9, 37, "ノート C#2（ch10）")]
    [InlineData(MidiTriggerKind.Note, 0, 0, "ノート C-1（ch1）")]
    [InlineData(MidiTriggerKind.ControlChange, 1, 20, "CC 20（ch2）")]
    public void MidiTrigger_表示(MidiTriggerKind kind, int channel, int number, string expected) =>
        Assert.Equal(expected, new MidiTrigger(kind, channel, number).DisplayText);

    // ───────────── ReservedKeys ─────────────

    /// <summary>Shift を問わない場合「!Ctrl && !Alt && キーが含まれる」の条件網羅。</summary>
    [Theory]
    [InlineData("A", false, false, false, true)]
    [InlineData("A", false, true, false, true)]   // Shift は問わない
    [InlineData("A", true, false, false, false)]  // Ctrl あり
    [InlineData("A", false, false, true, false)]  // Alt あり
    [InlineData("B", false, false, false, false)] // 含まれないキー
    public void ReservedKeys_Shiftを問わない(string key, bool ctrl, bool shift, bool alt, bool expected)
    {
        var reserved = new ReservedKeys("synth", new[] { "A" }, true, null, "鍵盤");
        Assert.Equal(expected, reserved.Contains(new KeyChord(key, ctrl, shift, alt)));
    }

    [Fact]
    public void ReservedKeys_完全一致だけ_nullは例外()
    {
        var reserved = new ReservedKeys(ModeIds.App, Array.Empty<string>(), false, new KeyChord("F4", Alt: true), "閉じる");
        Assert.True(reserved.Contains(new KeyChord("F4", Alt: true)));
        Assert.False(reserved.Contains(new KeyChord("F4", Alt: true, Shift: true)));
        Assert.Throws<ArgumentNullException>(() => reserved.Contains(null!));
    }

    // ───────────── ShortcutCatalog ─────────────

    [Fact]
    public void カタログ_モード切替は9番目までCtrlと数字_10番目はキーなし()
    {
        var modes = Enumerable.Range(1, 10).Select(i => ($"m{i}", $"モード{i}")).ToList();
        ShortcutCatalog catalog = ShortcutCatalog.Create(modes);
        Assert.Equal(
            new[] { new KeyChord("D9", Ctrl: true), new KeyChord("NumPad9", Ctrl: true) },
            catalog.Find("App.Mode.m9")!.DefaultKeys);
        Assert.Empty(catalog.Find("App.Mode.m10")!.DefaultKeys);
        Assert.Equal("「モード1」に切り替え", catalog.Find("App.Mode.m1")!.Name);
    }

    [Fact]
    public void カタログ_既存のキー操作が初期値になっている()
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(Modes);
        Assert.Equal(new KeyChord("OemComma", Ctrl: true), catalog.Find("App.Settings")!.DefaultKeys[0]);
        Assert.Equal(new KeyChord("Tab", Ctrl: true, Shift: true), catalog.Find("App.PreviousMode")!.DefaultKeys[0]);
        Assert.Empty(catalog.Find("App.KeyAssign")!.DefaultKeys);
        Assert.Equal(ModeIds.Player, catalog.Find("Player.PlayPause")!.Scope);
        Assert.Equal(2, catalog.Find("Edit.Redo")!.DefaultKeys.Count);
        Assert.Equal(ModeIds.App, catalog.Find("Edit.Undo")!.Scope);
        Assert.Equal(ShortcutCatalog.AudioEditScope, catalog.Find("AudioEdit.PlayStop")!.Scope);
        Assert.Null(catalog.Find("Nothing"));

        // ID の重なりがない
        Assert.Equal(catalog.Commands.Count, catalog.Commands.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void カタログ_場所の名前()
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(Modes);
        Assert.Equal("アプリ全体", catalog.ScopeName(ModeIds.App));
        Assert.Equal("シンセ", catalog.ScopeName(ModeIds.Synth));
        Assert.Equal("unknown", catalog.ScopeName("unknown"));
        Assert.Throws<ArgumentNullException>(() => ShortcutCatalog.Create(null!));
    }

    /// <summary>「a == b || a == App || b == App」の条件網羅。</summary>
    [Theory]
    [InlineData("player", "player", true)]
    [InlineData("app", "player", true)]
    [InlineData("player", "app", true)]
    [InlineData("player", "synth", false)]
    public void カタログ_場所の重なり(string a, string b, bool expected) => Assert.Equal(expected, ShortcutCatalog.Overlaps(a, b));

    [Fact]
    public void カタログ_鍵盤とメニューのキーは使えない一覧にある()
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(Modes);
        Assert.Contains(catalog.Reserved, r => r.Scope == ModeIds.Synth && r.Contains(new KeyChord("P")));
        Assert.Contains(catalog.Reserved, r => r.Scope == ShortcutCatalog.SamplerScope && r.Contains(new KeyChord("D1")));
        Assert.Contains(catalog.Reserved, r => r.Scope == ModeIds.App && r.Contains(new KeyChord("F4", Alt: true)));
        Assert.Contains(catalog.Reserved, r => r.Scope == ModeIds.App && r.Contains(new KeyChord("T", Alt: true)));
    }

    // Issue #123：使えないキーを OS ごとに切り替える（Mac は ⌘Q・⌘W・⌘H、Windows・その他は Alt+F4 とメニューの Alt+文字）
    [Theory]
    [InlineData(OsKind.Windows, "F4", false, true, "Windows の「閉じる」に使います")]
    [InlineData(OsKind.Windows, "F", false, true, "メニューを開くのに使います")]
    [InlineData(OsKind.Windows, "Q", true, false, null)]
    [InlineData(OsKind.Other, "F4", false, true, "Windows の「閉じる」に使います")]
    [InlineData(OsKind.Other, "W", true, false, null)]
    [InlineData(OsKind.MacOS, "Q", true, false, "Mac の「終了」（⌘Q）に使います")]
    [InlineData(OsKind.MacOS, "W", true, false, "Mac の「ウィンドウを閉じる」（⌘W）に使います")]
    [InlineData(OsKind.MacOS, "H", true, false, "Mac の「隠す」（⌘H）に使います")]
    [InlineData(OsKind.MacOS, "F4", false, true, null)]
    [InlineData(OsKind.MacOS, "F", false, true, null)]
    [InlineData(OsKind.MacOS, "Q", false, false, null)]
    public void カタログ_アプリ全体の使えないキーはOSごと(OsKind os, string key, bool ctrl, bool alt, string? expected)
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(Modes, os);
        var chord = new KeyChord(key, ctrl, false, alt);
        Assert.Equal(expected, catalog.Reserved.FirstOrDefault(r => r.Scope == ModeIds.App && r.Contains(chord))?.Reason);

        // 鍵盤の予約とコマンドは OS で変えない
        Assert.Contains(catalog.Reserved, r => r.Scope == ModeIds.Synth && r.Contains(new KeyChord("P")));
        Assert.Equal(ShortcutCatalog.Create(Modes).Commands.Count, catalog.Commands.Count);
    }

    [Fact]
    public void カタログ_OSを渡さなければWindowsと同じ()
    {
        Assert.Equal(
            ShortcutCatalog.Create(Modes, OsKind.Windows).Reserved.Select(r => r.Reason),
            ShortcutCatalog.Create(Modes).Reserved.Select(r => r.Reason));
        Assert.Throws<ArgumentNullException>(() => ShortcutCatalog.Create(null!, OsKind.MacOS));
    }
}
