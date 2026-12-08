using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>シェルの元に戻す・やり直し（Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z、編集メニュー）のテスト（U-SH-xx）。</summary>
public class ShellUndoTests
{
    private readonly FakeMode _player = new("player", 10);
    private readonly FakeUndoableMode _synth = new("synth", 20);
    private readonly FakeUndoableMode _seq = new("sequencer", 30);
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero));

    private ShellViewModel Create()
    {
        var shell = new ShellViewModel(
            new IModeModule[] { _player, _synth, _seq }, new MemorySettingsStore(), new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), "1.0.0", _time);
        shell.Initialize();
        return shell;
    }

    private static KeyInput Key(string key, bool down = true, bool ctrl = true, bool shift = false, bool alt = false) =>
        new(key, down, false, ctrl, shift, alt);

    private int value;

    private void Push(UndoHistory history, string name, int after)
    {
        int before = value;
        value = after;
        history.RecordChange(name, before, after, v => value = v);
    }

    [Fact]
    public void U_SH_01_対応していないモードでは履歴なし_メニューは押せない_キーはモードへ()
    {
        ShellViewModel shell = Create();
        Assert.Equal("player", shell.SelectedMode.Id);
        Assert.Null(shell.CurrentHistory);
        Assert.Equal("元に戻す", shell.UndoText);
        Assert.Equal("やり直し", shell.RedoText);
        Assert.False(shell.UndoCommand.CanExecute(null));
        Assert.False(shell.RedoCommand.CanExecute(null));
        Assert.False(shell.Undo());
        Assert.False(shell.Redo());
        Assert.Equal(0, shell.UndoSteps(1));
        Assert.False(shell.HandleKey(Key("Z")));
        Assert.Contains("Key:Z", _player.Calls);
    }

    [Fact]
    public void U_SH_02_作成直後_タブ未選択なら履歴なし()
    {
        var shell = new ShellViewModel(
            new IModeModule[] { _synth }, new MemorySettingsStore(), new UpdateCoordinator(new FakeUpdateClient()),
            new ImmediateDispatcher(), new RecordingLogger(), "1.0.0", _time);
        Assert.Null(shell.CurrentHistory);
        shell.Initialize();
        Assert.Same(_synth.History, shell.CurrentHistory);
    }

    [Fact]
    public void U_SH_03_CtrlZで元に戻し_CtrlYとCtrlShiftZでやり直す_ステータスに名前()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("synth");
        Push(_synth.History, "音色の変更", 1);
        _time.Advance(TimeSpan.FromSeconds(2));
        Push(_synth.History, "コード演奏をオン", 2);

        Assert.True(shell.HandleKey(Key("Z")));
        Assert.Equal(1, value);
        Assert.Equal("元に戻しました：コード演奏をオン", shell.StatusMessage);
        Assert.True(shell.HandleKey(Key("Z")));
        Assert.Equal(0, value);

        Assert.True(shell.HandleKey(Key("Y")));
        Assert.Equal(1, value);
        Assert.Equal("やり直しました：音色の変更", shell.StatusMessage);
        Assert.True(shell.HandleKey(Key("Z", shift: true)));
        Assert.Equal(2, value);

        // モードへは渡さない（鍵盤として鳴らさない）
        Assert.DoesNotContain(_synth.Calls, c => c.StartsWith("Key:", StringComparison.Ordinal));
    }

    [Fact]
    public void U_SH_04_戻すものがなくてもキーは処理済みにする()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("synth");
        Assert.True(shell.HandleKey(Key("Z")));
        Assert.True(shell.HandleKey(Key("Y")));
        Assert.Equal(string.Empty, shell.StatusMessage);
        Assert.DoesNotContain(_synth.Calls, c => c.StartsWith("Key:", StringComparison.Ordinal));
    }

    /// <summary>
    /// 複数条件網羅: 押した × Ctrl × Alt × 履歴あり の組と、キー（Z/Y/その他）× Shift の組。
    /// 処理するのは「押した・Ctrl・Altなし・履歴あり」で、Z（Shiftなし）、Y（Shiftなし）、Z（Shiftあり）のときだけ。
    /// </summary>
    [Theory]
    [InlineData("Z", true, true, false, false, true)]
    [InlineData("Z", false, true, false, false, false)] // 離した
    [InlineData("Z", true, false, false, false, false)] // Ctrl なし
    [InlineData("Z", true, true, false, true, false)] // Alt あり
    [InlineData("Z", true, true, true, false, true)] // Ctrl+Shift+Z
    [InlineData("Y", true, true, false, false, true)]
    [InlineData("Y", true, true, true, false, false)] // Ctrl+Shift+Y は対象外
    [InlineData("X", true, true, false, false, false)] // 別のキー
    [InlineData("X", true, true, true, false, false)]
    public void U_SH_05_キーの組み合わせ(string key, bool down, bool ctrl, bool shift, bool alt, bool handledByShell)
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("sequencer");
        _seq.KeyHandler = _ => false;
        Push(_seq.History, "a", 5);
        _seq.History.Undo();
        _seq.Calls.Clear();
        shell.HandleKey(Key(key, down, ctrl, shift, alt));
        bool passedToMode = _seq.Calls.Contains("Key:" + key);
        Assert.Equal(handledByShell, !passedToMode);
    }

    [Fact]
    public void U_SH_06_表示中のモードの履歴だけを使い_切り替えると追いかける()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("synth");
        Push(_synth.History, "シンセの操作", 1);
        var names = new List<string?>();
        shell.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        int undoChanged = 0;
        shell.UndoCommand.CanExecuteChanged += (_, _) => undoChanged++;

        shell.SwitchTo("sequencer");
        Assert.Same(_seq.History, shell.CurrentHistory);
        Assert.False(shell.UndoCommand.CanExecute(null));
        Assert.Contains(nameof(shell.UndoText), names);
        Assert.True(undoChanged > 0);

        // 見ていないモードの履歴が変わっても通知しない
        names.Clear();
        Push(_synth.History, "シンセの操作2", 2);
        Assert.DoesNotContain(nameof(shell.UndoText), names);

        Push(_seq.History, "シーケンサーの操作", 3);
        Assert.Contains(nameof(shell.UndoText), names);
        Assert.Equal("元に戻す：シーケンサーの操作", shell.UndoText);
        Assert.True(shell.UndoCommand.CanExecute(null));
        shell.UndoCommand.Execute(null);
        Assert.Equal("やり直し：シーケンサーの操作", shell.RedoText);
        Assert.True(shell.RedoCommand.CanExecute(null));
        shell.RedoCommand.Execute(null);
        Assert.Equal(3, value);

        // 対応していないモードへ切り替えると、前の履歴の通知は外す
        shell.SwitchTo("player");
        names.Clear();
        Push(_seq.History, "シーケンサーの操作2", 4);
        Assert.DoesNotContain(nameof(shell.UndoText), names);
        Assert.Equal("元に戻す", shell.UndoText);
    }

    [Fact]
    public void U_SH_07_履歴一覧で選んだ所まで戻す()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("synth");
        _synth.History.MergeWindow = TimeSpan.Zero;
        Push(_synth.History, "1", 1);
        Push(_synth.History, "2", 2);
        Push(_synth.History, "3", 3);
        Assert.Equal(0, shell.UndoSteps(0));
        Assert.Equal(2, shell.UndoSteps(2));
        Assert.Equal(1, value);
        Assert.Equal("2 個の操作を元に戻しました", shell.StatusMessage);
        Assert.Equal(1, shell.UndoSteps(10));
        Assert.Equal(0, shell.UndoSteps(1));
    }

    [Fact]
    public void U_SH_08_Undoの最中で戻せない場合はfalse()
    {
        ShellViewModel shell = Create();
        shell.SwitchTo("synth");
        Push(_synth.History, "a", 1);
        using (_synth.History.BeginGroup("g"))
        {
            Assert.False(shell.Undo());
            Assert.False(shell.Redo());
        }
    }
}
