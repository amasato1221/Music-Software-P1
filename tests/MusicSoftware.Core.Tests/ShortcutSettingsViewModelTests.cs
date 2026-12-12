using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>キー割り当て画面の試験。</summary>
public class ShortcutSettingsViewModelTests
{
    private readonly ShortcutBindings _current;
    private readonly ImmediateDispatcher _dispatcher = new();
    private readonly MidiShortcutFilter _midi;

    public ShortcutSettingsViewModelTests()
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(new[] { (ModeIds.Player, "プレイヤー"), (ModeIds.Sequencer, "シーケンサー") });
        _current = new ShortcutBindings(catalog);
        _midi = new MidiShortcutFilter(() => ModeIds.Player, () => new ShortcutRouter(_current), _ => { });
    }

    private ShortcutSettingsViewModel Create(bool withMidi = true) => new(_current, withMidi ? _midi : null, _dispatcher);

    private static ShortcutRowViewModel Row(ShortcutSettingsViewModel vm, string id) => vm.Rows.Single(r => r.Command.Id == id);

    private static ShortcutSettingsViewModel Select(ShortcutSettingsViewModel vm, string id)
    {
        vm.SelectedRow = Row(vm, id);
        return vm;
    }

    [Fact]
    public void 作成_nullは例外_今の割り当ては複製して編集()
    {
        Assert.Throws<ArgumentNullException>(() => new ShortcutSettingsViewModel(null!, null, _dispatcher));
        Assert.Throws<ArgumentNullException>(() => new ShortcutSettingsViewModel(_current, null, null!));
        Assert.Throws<ArgumentNullException>(() => new ShortcutRowViewModel(null!, "x"));

        ShortcutSettingsViewModel vm = Create();
        Assert.NotSame(_current, vm.Bindings);
        Assert.Equal(_current.Catalog.Commands.Count, vm.Rows.Count);
        Assert.Equal(new[] { "すべて", "アプリ全体", "プレイヤー", "シーケンサー", "audioedit", "recorder", "synth", "sampler" }, vm.ScopeChoices.Select(c => c.Name));   // 渡していないモードは ID のまま
        Assert.False(vm.HasSelection);
        Assert.Equal("一覧から操作を選んでください", vm.SelectionHint);
        Assert.False(vm.CaptureKeyCommand.CanExecute(null));
        Assert.False(vm.LearnMidiCommand.CanExecute(null));   // 行を選んでいない
        Assert.True(vm.ResetAllCommand.CanExecute(null));
        Assert.False(vm.CancelInputCommand.CanExecute(null));
    }

    [Fact]
    public void 行_表示()
    {
        ShortcutSettingsViewModel vm = Create();
        ShortcutRowViewModel row = Row(vm, "Edit.Redo");
        Assert.Equal("やり直し", row.Name);
        Assert.Equal("アプリ全体", row.ScopeName);
        Assert.Equal("Ctrl+Y, Ctrl+Shift+Z", row.KeyText);
        Assert.Equal("（なし）", row.MidiText);
        Assert.Equal(string.Empty, row.ChangedMark);
        Assert.False(row.IsCustomized);
        Assert.Throws<ArgumentNullException>(() => row.Refresh(null!));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("  ", true)]
    [InlineData("やり直", true)]       // 名前
    [InlineData("アプリ全体", true)]    // 場所
    [InlineData("ctrl+shift", true)]   // キー（大文字小文字を問わない）
    [InlineData("なし", true)]         // MIDI
    [InlineData("該当なしの文字", false)]
    public void 行_検索に合うか(string? search, bool expected)
    {
        ShortcutRowViewModel row = Row(Create(), "Edit.Redo");
        Assert.Equal(expected, row.Matches(search));
    }

    [Fact]
    public void 絞り込み_場所と検索_nullは既定に戻す()
    {
        ShortcutSettingsViewModel vm = Create();
        vm.SelectedScope = vm.ScopeChoices[2];
        vm.SelectedScope = vm.ScopeChoices[2];   // 同じなら作り直さない
        Assert.All(vm.Rows, r => Assert.Equal(ModeIds.Player, r.Command.Scope));
        vm.SearchText = "音量";
        Assert.Equal(new[] { "Player.VolumeUp", "Player.VolumeDown" }, vm.Rows.Select(r => r.Command.Id));

        Select(vm, "Player.VolumeUp");
        vm.SearchText = "音量";   // 同じ文字なら作り直さない
        Assert.True(vm.HasSelection);
        Assert.Equal("Player.VolumeUp", vm.SelectedRow!.Command.Id);
        Assert.Equal(string.Empty, vm.SelectionHint);
        vm.SearchText = null!;
        Assert.Equal(string.Empty, vm.SearchText);
        Assert.False(vm.HasSelection);   // 作り直すと選択は外れる

        vm.SelectedScope = null!;
        Assert.Same(vm.ScopeChoices[0], vm.SelectedScope);
        Assert.Equal(_current.Catalog.Commands.Count, vm.Rows.Count);
    }

    [Fact]
    public void キー登録_待っていないときは受け取らない()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        Assert.False(vm.SubmitKey(new KeyChord("N")));
        Assert.Throws<ArgumentNullException>(() => vm.SubmitKey(null!));
    }

    [Fact]
    public void キー登録_置き換え_修飾キーだけなら待ち続ける()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.CaptureKeyCommand.Execute(null);
        Assert.True(vm.IsCapturingKey);
        Assert.False(vm.CaptureKeyCommand.CanExecute(null));
        Assert.True(vm.CancelInputCommand.CanExecute(null));

        Assert.True(vm.SubmitKey(new KeyChord("LeftCtrl", Ctrl: true)));
        Assert.True(vm.IsCapturingKey);
        Assert.True(vm.SubmitKey(new KeyChord("B", Ctrl: true)));   // Ctrl+N はファイルの「新規」が使う
        Assert.False(vm.IsCapturingKey);
        Assert.Equal("Ctrl+B", Row(vm, "Player.Mute").KeyText);
        Assert.Equal("●", Row(vm, "Player.Mute").ChangedMark);
        Assert.True(Row(vm, "Player.Mute").IsCustomized);
        Assert.Equal("「ミュート」に Ctrl+B を割り当てました", vm.Message);
        Assert.Equal(new[] { new KeyChord("M") }, _current.KeysOf("Player.Mute"));   // 元は変えない
    }

    [Fact]
    public void キー登録_追加()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.AddKeyCommand.Execute(null);
        vm.SubmitKey(new KeyChord("F8"));
        Assert.Equal("M, F8", Row(vm, "Player.Mute").KeyText);
    }

    [Fact]
    public void キー登録_使えないキーは登録しない()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Sequencer.Quantize");
        vm.CaptureKeyCommand.Execute(null);
        Assert.True(vm.SubmitKey(new KeyChord("A")));
        Assert.Equal("A は割り当てられません（シーケンサーの鍵盤に使います）", vm.Message);
        Assert.Equal("Q", Row(vm, "Sequencer.Quantize").KeyText);
        Assert.False(vm.HasPendingConflict);
    }

    [Fact]
    public void キー登録_重なり_付け替えると相手から外す()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.CaptureKeyCommand.Execute(null);
        vm.SubmitKey(new KeyChord("Space"));
        Assert.True(vm.HasPendingConflict);
        Assert.Equal("Space は 「再生／一時停止」（プレイヤー） で使っています。付け替えますか？", vm.Message);
        Assert.False(vm.CaptureKeyCommand.CanExecute(null));
        Assert.False(vm.ResetAllCommand.CanExecute(null));
        Assert.True(vm.ConfirmConflictCommand.CanExecute(null));

        vm.ConfirmConflictCommand.Execute(null);
        Assert.False(vm.HasPendingConflict);
        Assert.Equal("Space", Row(vm, "Player.Mute").KeyText);
        Assert.Equal("（なし）", Row(vm, "Player.PlayPause").KeyText);
    }

    [Fact]
    public void キー登録_重なり_やめると変えない_選択を変えても確認をやめる()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.CaptureKeyCommand.Execute(null);
        vm.SubmitKey(new KeyChord("Space"));
        vm.CancelConflictCommand.Execute(null);
        Assert.False(vm.HasPendingConflict);
        Assert.Equal("登録をやめました", vm.Message);
        Assert.Equal("M", Row(vm, "Player.Mute").KeyText);

        vm.CaptureKeyCommand.Execute(null);
        vm.SubmitKey(new KeyChord("Space"));
        Select(vm, "Player.Next");
        Assert.False(vm.HasPendingConflict);
        Assert.Equal("Space", Row(vm, "Player.PlayPause").KeyText);
    }

    [Fact]
    public void キー登録_待ちをやめる_選択を変えてもやめる()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.CaptureKeyCommand.Execute(null);
        vm.CancelInputCommand.Execute(null);
        Assert.False(vm.IsCapturingKey);
        Assert.Equal(string.Empty, vm.Message);

        vm.CaptureKeyCommand.Execute(null);
        vm.SelectedRow = null;
        Assert.False(vm.IsCapturingKey);
        Assert.False(vm.SubmitKey(new KeyChord("N")));
    }

    [Fact]
    public void キーなし_MIDIなし_この操作を初期値に戻す()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.ClearKeysCommand.Execute(null);
        Assert.Equal("（なし）", Row(vm, "Player.Mute").KeyText);
        Assert.Equal("キーをなしにしました", vm.Message);

        vm.Bindings.SetMidi("Player.Mute", new MidiTrigger(MidiTriggerKind.Note, 0, 1));
        vm.ClearMidiCommand.Execute(null);
        Assert.Null(vm.Bindings.MidiOf("Player.Mute"));
        Assert.Equal("MIDI をなしにしました", vm.Message);

        vm.Bindings.SetMidi("Player.Mute", new MidiTrigger(MidiTriggerKind.Note, 0, 1));
        vm.ResetRowCommand.Execute(null);
        Assert.Equal("M", Row(vm, "Player.Mute").KeyText);
        Assert.Null(vm.Bindings.MidiOf("Player.Mute"));
        Assert.Equal("初期値に戻しました", vm.Message);
    }

    [Fact]
    public void すべて初期値に戻す_待ちもやめる()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.Bindings.SetKeys("Player.Next", new[] { new KeyChord("N") });
        vm.LearnMidiCommand.Execute(null);
        vm.ResetAllCommand.Execute(null);
        Assert.False(vm.IsLearningMidi);
        Assert.False(_midi.IsLearning);
        Assert.Equal("Ctrl+→", Row(vm, "Player.Next").KeyText);
        Assert.Equal("すべて初期値に戻しました", vm.Message);
    }

    [Fact]
    public void MIDI登録_機器がなければ押せない()
    {
        ShortcutSettingsViewModel vm = Select(Create(withMidi: false), "Player.Mute");
        Assert.False(vm.LearnMidiCommand.CanExecute(null));
    }

    [Fact]
    public void MIDI登録_受け取ったメッセージを登録する()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        Assert.True(vm.LearnMidiCommand.CanExecute(null));
        vm.LearnMidiCommand.Execute(null);
        Assert.True(vm.IsLearningMidi);
        Assert.True(_midi.IsLearning);
        Assert.False(vm.CaptureKeyCommand.CanExecute(null));   // MIDI 待ちの間はほかの登録をしない
        Assert.Equal("MIDI 機器の鍵盤・パッド・ボタン・つまみを動かしてください", vm.Message);

        _midi.Process(MidiShortcutEventKind.ControlChange, 0, 20, 127);
        Assert.False(vm.IsLearningMidi);
        Assert.Equal("CC 20（ch1）", Row(vm, "Player.Mute").MidiText);
        Assert.Equal("「ミュート」に CC 20（ch1） を割り当てました", vm.Message);
    }

    [Fact]
    public void MIDI登録_待っていないときは無視_nullは例外()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.SubmitMidi(new MidiTrigger(MidiTriggerKind.Note, 0, 1));
        Assert.Null(vm.Bindings.MidiOf("Player.Mute"));
        Assert.Throws<ArgumentNullException>(() => vm.SubmitMidi(null!));
    }

    [Fact]
    public void MIDI登録_重なり_付け替えると相手から外す()
    {
        var trigger = new MidiTrigger(MidiTriggerKind.Note, 0, 36);
        _current.SetMidi("App.NextMode", trigger);
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.LearnMidiCommand.Execute(null);
        vm.SubmitMidi(trigger);
        Assert.True(vm.HasPendingConflict);
        Assert.Contains("「次のモードへ」（アプリ全体）", vm.Message, StringComparison.Ordinal);

        vm.ConfirmConflictCommand.Execute(null);
        Assert.Equal(trigger, vm.Bindings.MidiOf("Player.Mute"));
        Assert.Null(vm.Bindings.MidiOf("App.NextMode"));
    }

    [Fact]
    public void 閉じる_MIDIの待ちをやめる()
    {
        ShortcutSettingsViewModel vm = Select(Create(), "Player.Mute");
        vm.LearnMidiCommand.Execute(null);
        vm.Close();
        Assert.False(_midi.IsLearning);
        Assert.False(vm.IsLearningMidi);
        Assert.Equal(string.Empty, vm.Message);
        vm.Close();   // 待っていなくても何もしない
    }
}
