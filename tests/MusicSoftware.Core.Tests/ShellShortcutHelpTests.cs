using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>シェルのキーの案内（ツールチップの表記元・ヘルプ → キーの一覧、Issue #182）の試験。</summary>
public class ShellShortcutHelpTests
{
    private readonly FakeMode _player = new("player", 10);
    private readonly FakeMode _seq = new("sequencer", 30);
    private readonly MemorySettingsStore _settings = new();

    private ShellViewModel CreateShell(ShortcutHints hints)
    {
        var shell = new ShellViewModel(new[] { _player, _seq }, _settings, new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), new RecordingLogger(), "0.1.0")
        {
            ShortcutHints = hints,
        };
        shell.Initialize();
        return shell;
    }

    [Fact]
    public void 表記元_既定はアプリ全体のもの()
    {
        var shell = new ShellViewModel(new[] { _player }, _settings, new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), new RecordingLogger(), "0.1.0");
        Assert.Same(ShortcutHints.Default, shell.ShortcutHints);
    }

    [Fact]
    public void 表記元_起動時に読んだ割り当てを渡し_保存したら新しい割り当てを知らせる()
    {
        var hints = new ShortcutHints();
        int changed = 0;
        hints.Changed += (_, _) => changed++;
        ShellViewModel shell = CreateShell(hints);
        Assert.Same(shell.Shortcuts, hints.Bindings);
        Assert.Equal(1, changed);

        ShortcutBindings edited = shell.Shortcuts.Clone();
        edited.SetKeys("Sequencer.PlayStop", new[] { new KeyChord("Return") });
        shell.ApplyShortcuts(edited);

        Assert.Same(edited, hints.Bindings);
        Assert.Equal(2, changed);
        Assert.Equal("再生・停止（Enter）", hints.ToolTipText("再生・停止", "Sequencer.PlayStop"));
    }

    [Fact]
    public void キーの一覧_メニューとコマンドIDのどちらからでも開く()
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        int requested = 0;
        shell.KeyListRequested += (_, _) => requested++;

        shell.ShowKeyListCommand.Execute(null);
        Assert.True(shell.ExecuteShortcut("App.KeyList"));

        Assert.Equal(2, requested);
    }

    [Fact]
    public void キーの一覧_受け手がいなくても例外にならない()
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        shell.ShowKeyListCommand.Execute(null);
        Assert.True(shell.ExecuteShortcut("App.KeyList"));
    }

    [Fact]
    public void キーの一覧_表示中のモードの行と変えられないキー()
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        shell.SwitchModeCommand.Execute("sequencer");

        IReadOnlyList<ShortcutKeyRow> rows = shell.BuildKeyList(allModes: false);
        Assert.Contains(rows, r => r.Name == "クオンタイズ" && r.KeyText == "Q");
        Assert.DoesNotContain(rows, r => r.Name == "ミュート");
        Assert.Contains(shell.BuildKeyList(allModes: true), r => r.Name == "ミュート");
        Assert.Contains(shell.BuildReservedKeyNotes(allModes: false), n => n.StartsWith("名前sequencer：", StringComparison.Ordinal));
        Assert.DoesNotContain(shell.BuildReservedKeyNotes(allModes: false), n => n.Contains("シンセ", StringComparison.Ordinal));
    }
}
