using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// ツールチップ等のキー表記（ShortcutHints）とキーの一覧（ShortcutKeyList）の試験（Issue #182）。
/// 判定は テスト仕様書 3.x の MCC 表に対応する。
/// </summary>
public class ShortcutHintsTests
{
    private static ShortcutCatalog Catalog(OsKind os = OsKind.Windows) =>
        ShortcutCatalog.Create(new[] { ("player", "プレイヤー"), ("sequencer", "シーケンサー"), ("synth", "シンセ") }, os);

    private static ShortcutHints Hints(out ShortcutBindings bindings)
    {
        bindings = new ShortcutBindings(Catalog());
        var hints = new ShortcutHints();
        hints.Update(bindings);
        return hints;
    }

    // ───────────── Update / Changed ─────────────

    [Fact]
    public void Update_割り当てを入れ替えて変更を知らせる()
    {
        var hints = new ShortcutHints();
        Assert.Null(hints.Bindings);
        int count = 0;
        hints.Changed += (_, _) => count++;
        var bindings = new ShortcutBindings(Catalog());

        hints.Update(bindings);

        Assert.Same(bindings, hints.Bindings);
        Assert.Equal(1, count);
    }

    [Fact]
    public void Update_受け手がいなくても例外にならない_nullで割り当てなしに戻す()
    {
        var hints = new ShortcutHints();
        hints.Update(new ShortcutBindings(Catalog()));
        hints.Update(null);
        Assert.Null(hints.Bindings);
        Assert.Equal(string.Empty, hints.KeyTextOf("Player.PlayPause"));
    }

    [Fact]
    public void Default_アプリ全体で1つ()
    {
        Assert.Same(ShortcutHints.Default, ShortcutHints.Default);
    }

    // ───────────── KeyTextOf（判定：割り当てなし／IDが空／キーの数） ─────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void KeyTextOf_IDが空なら空文字(string? id)
    {
        Assert.Equal(string.Empty, Hints(out _).KeyTextOf(id));
    }

    [Fact]
    public void KeyTextOf_割り当て未設定なら空文字()
    {
        Assert.Equal(string.Empty, new ShortcutHints().KeyTextOf("Player.PlayPause"));
    }

    [Fact]
    public void KeyTextOf_初期値の先頭のキー_前後の空白は無視()
    {
        ShortcutHints hints = Hints(out _);
        Assert.Equal("Space", hints.KeyTextOf("Player.PlayPause"));
        Assert.Equal("Ctrl+Y", hints.KeyTextOf(" Edit.Redo "));
    }

    [Fact]
    public void KeyTextOf_割り当てを変えると新しいキー_キーなしは空文字_不明なIDも空文字()
    {
        ShortcutHints hints = Hints(out ShortcutBindings bindings);
        bindings.SetKeys("Player.PlayPause", new[] { new KeyChord("P", Ctrl: true) });
        bindings.SetKeys("Player.Mute", Array.Empty<KeyChord>());

        Assert.Equal("Ctrl+P", hints.KeyTextOf("Player.PlayPause"));
        Assert.Equal(string.Empty, hints.KeyTextOf("Player.Mute"));
        Assert.Equal(string.Empty, hints.KeyTextOf("Nothing.Here"));
    }

    // ───────────── KeysText ─────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void KeysText_IDが空なら空文字(string? ids)
    {
        Assert.Equal(string.Empty, Hints(out _).KeysText(ids));
    }

    [Fact]
    public void KeysText_複数のキーを斜線で並べる_空のIDと空白は飛ばす()
    {
        Assert.Equal("F11／Esc", Hints(out _).KeysText("Sequencer.FullScreen, ,Sequencer.ClearSelection,"));
    }

    [Fact]
    public void KeysText_キーのないコマンドは飛ばし_同じ表記は1つ_どれもなければ空文字()
    {
        ShortcutHints hints = Hints(out ShortcutBindings bindings);
        bindings.SetKeys("Player.VolumeDown", new[] { new KeyChord("Up") });
        Assert.Equal("↑", hints.KeysText("Player.VolumeUp,Player.VolumeDown"));
        Assert.Equal("Space", hints.KeysText("App.KeyAssign,Player.PlayPause"));
        Assert.Equal(string.Empty, hints.KeysText("App.KeyAssign,File.Export"));
    }

    // ───────────── ToolTipText（複数条件網羅：説明が空か × キーが空か） ─────────────

    [Theory]
    [InlineData("再生", "Player.PlayPause", "再生（Space）")]   // 説明あり × キーあり
    [InlineData("書き出し", "File.Export", "書き出し")]          // 説明あり × キーなし
    [InlineData("", "Player.PlayPause", "Space")]              // 説明なし × キーあり
    [InlineData(null, "Player.PlayPause", "Space")]            // 説明 null × キーあり
    [InlineData("", "File.Export", "")]                        // 説明なし × キーなし
    [InlineData(null, null, "")]                               // 説明 null × ID null
    public void ToolTipText_説明とキーの組み合わせ(string? text, string? ids, string expected)
    {
        Assert.Equal(expected, Hints(out _).ToolTipText(text, ids));
    }

    [Fact]
    public void ToolTipText_割り当てを変えると表記も変わる()
    {
        ShortcutHints hints = Hints(out ShortcutBindings bindings);
        Assert.Equal("上書き保存（Ctrl+S）", hints.ToolTipText("上書き保存", "File.Save"));
        bindings.SetKeys("File.Save", new[] { new KeyChord("F2") });
        Assert.Equal("上書き保存（F2）", hints.ToolTipText("上書き保存", "File.Save"));
    }

    // ───────────── ShortcutKeyList.Build ─────────────

    [Fact]
    public void キーの一覧_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => ShortcutKeyList.Build(null!, "player", false));
        Assert.Throws<ArgumentNullException>(() => ShortcutKeyList.ReservedNotes(null!, "player", false));
    }

    // 行を出すか（複数条件網羅：allModes × アプリ全体か × 表示中のモードか）
    [Theory]
    [InlineData(false, "App.Settings", true)]          // F × app
    [InlineData(false, "Player.PlayPause", true)]      // F × 表示中
    [InlineData(false, "Sequencer.PlayStop", false)]   // F × ほかのモード
    [InlineData(true, "App.Settings", true)]           // T × app
    [InlineData(true, "Player.PlayPause", true)]       // T × 表示中
    [InlineData(true, "Sequencer.PlayStop", true)]     // T × ほかのモード
    public void キーの一覧_場所で絞る(bool allModes, string id, bool shown)
    {
        var bindings = new ShortcutBindings(Catalog());
        ShortcutCommand command = bindings.Catalog.Find(id)!;
        IReadOnlyList<ShortcutKeyRow> rows = ShortcutKeyList.Build(bindings, "player", allModes);
        Assert.Equal(shown, rows.Any(r => r.Name == command.Name && r.Scope == bindings.Catalog.ScopeName(command.Scope)));
    }

    [Fact]
    public void キーの一覧_モードがnullならアプリ全体だけ()
    {
        var bindings = new ShortcutBindings(Catalog());
        IReadOnlyList<ShortcutKeyRow> rows = ShortcutKeyList.Build(bindings, null, allModes: false);
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal("アプリ全体", r.Scope));
    }

    // 行に入れるか（複数条件網羅：キーがあるか × MIDI があるか）
    [Fact]
    public void キーの一覧_キーもMIDIもない操作は出さず_片方だけなら出す()
    {
        var bindings = new ShortcutBindings(Catalog());
        bindings.SetKeys("Player.Mute", Array.Empty<KeyChord>());                                   // キーなし × MIDIなし
        bindings.SetKeys("Player.Next", Array.Empty<KeyChord>());
        bindings.SetMidi("Player.Next", new MidiTrigger(MidiTriggerKind.ControlChange, 0, 21));      // キーなし × MIDIあり
        bindings.SetMidi("Player.PlayPause", new MidiTrigger(MidiTriggerKind.Note, 0, 36));          // キーあり × MIDIあり
        IReadOnlyList<ShortcutKeyRow> rows = ShortcutKeyList.Build(bindings, "player", allModes: false);

        Assert.DoesNotContain(rows, r => r.Name == "ミュート");
        ShortcutKeyRow next = rows.Single(r => r.Name == "次の曲");
        Assert.Equal(string.Empty, next.KeyText);
        Assert.NotEqual(string.Empty, next.MidiText);
        ShortcutKeyRow play = rows.Single(r => r.Name == "再生／一時停止");
        Assert.Equal("Space", play.KeyText);
        Assert.NotEqual(string.Empty, play.MidiText);
        ShortcutKeyRow back = rows.Single(r => r.Name == "少し戻る");                                    // キーあり × MIDIなし
        Assert.Equal("←", back.KeyText);
        Assert.Equal(string.Empty, back.MidiText);
        Assert.DoesNotContain(rows, r => r.Name == "キー割り当てを開く");                                // 初期値でキーなし
    }

    [Fact]
    public void キーの一覧_表示中のモード_ほかのモード_アプリ全体の順_複数キーはカンマ()
    {
        var bindings = new ShortcutBindings(Catalog());
        IReadOnlyList<ShortcutKeyRow> rows = ShortcutKeyList.Build(bindings, "sequencer", allModes: true);
        int lastSeq = rows.Select((r, i) => (r, i)).Last(x => x.r.Scope == "シーケンサー").i;
        int firstOther = rows.Select((r, i) => (r, i)).First(x => x.r.Scope == "プレイヤー").i;
        int firstApp = rows.Select((r, i) => (r, i)).First(x => x.r.Scope == "アプリ全体").i;
        int lastOther = rows.Select((r, i) => (r, i)).Last(x => x.r.Scope == "プレイヤー").i;
        Assert.Equal("シーケンサー", rows[0].Scope);
        Assert.True(lastSeq < firstOther);
        Assert.True(lastOther < firstApp);
        Assert.Equal("Ctrl+Y, Ctrl+Shift+Z", rows.Single(r => r.Name == "やり直し").KeyText);
    }

    // ───────────── ShortcutKeyList.ReservedNotes ─────────────

    [Fact]
    public void 変えられないキー_表示中のモードとアプリ全体_組み合わせとキーの並び()
    {
        IReadOnlyList<string> notes = ShortcutKeyList.ReservedNotes(Catalog(), "synth", allModes: false);
        Assert.Contains("アプリ全体：Alt+F4 … Windows の「閉じる」に使います", notes);
        Assert.Contains(notes, n => n.StartsWith("シンセ：A W S", StringComparison.Ordinal) && n.EndsWith("シンセの鍵盤に使います", StringComparison.Ordinal));
        Assert.DoesNotContain(notes, n => n.StartsWith("シーケンサー", StringComparison.Ordinal));
    }

    [Fact]
    public void 変えられないキー_すべてのモード_モードnullはアプリ全体だけ()
    {
        Assert.Contains(ShortcutKeyList.ReservedNotes(Catalog(), "synth", allModes: true), n => n.StartsWith("シーケンサー", StringComparison.Ordinal));
        Assert.All(ShortcutKeyList.ReservedNotes(Catalog(), null, allModes: false), n => Assert.StartsWith("アプリ全体", n, StringComparison.Ordinal));
        Assert.Contains("アプリ全体：Ctrl+Q … Mac の「終了」（⌘Q）に使います", ShortcutKeyList.ReservedNotes(Catalog(OsKind.MacOS), ModeIds.App, false));
    }
}
