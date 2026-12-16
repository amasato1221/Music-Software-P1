using MusicSoftware.Core.Help;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>シェルのキーの案内（ツールチップの表記元・ヘルプ → キーの一覧、Issue #182）と機能を探す（Issue #191）の試験。</summary>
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

    // ───────────── 機能を探す（Issue #191） ─────────────

    private static FeatureEntry Op(string scope, string commandId) =>
        new("op." + commandId, commandId, scope, "説明", commandId, null, Array.Empty<string>());

    private static FeatureEntry Place(string? modeId, string scope) =>
        new("place." + scope, "場所", scope, "説明", null, new TourStep(modeId, "target", "題", "文"), Array.Empty<string>());

    [Fact]
    public void 機能を探す_メニューとコマンドIDのどちらからでも開く_受け手なしでも例外なし()
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        shell.ShowFeatureSearchCommand.Execute(null);
        Assert.True(shell.ExecuteShortcut(FeatureSearch.CommandId));

        int requested = 0;
        shell.FeatureSearchRequested += (_, _) => requested++;
        shell.ShowFeatureSearchCommand.Execute(null);
        Assert.True(shell.ExecuteShortcut(FeatureSearch.CommandId));
        Assert.Equal(2, requested);
        Assert.Equal("Ctrl+Shift+P", shell.KeyTextOf(FeatureSearch.CommandId));
    }

    [Fact]
    public void 機能を探す_一覧はあるモードの分だけ_同じものを使い回す_窓は表示中のモードと今のキー()
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        IReadOnlyList<FeatureEntry> entries = shell.FeatureEntries;
        Assert.Same(entries, shell.FeatureEntries);
        Assert.All(entries, e => Assert.Contains(e.Scope, new[] { "app", "player", "sequencer" }));
        Assert.Contains(entries, e => e.CommandId == "Sequencer.PlayStop");
        Assert.DoesNotContain(entries, e => e.Scope == "synth");

        shell.SwitchModeCommand.Execute("sequencer");
        FeatureSearchViewModel vm = shell.CreateFeatureSearch();
        Assert.Equal("sequencer", vm.Results[0].Entry.Scope);
        vm.Query = "再生／停止";
        Assert.Contains(vm.Results, r => r.Entry.CommandId == "Sequencer.PlayStop" && r.KeyText == "Space");
    }

    [Fact]
    public void 機能を探す_nullは例外()
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        Assert.Throws<ArgumentNullException>(() => shell.RunFeature(null!));
    }

    [Theory]
    [InlineData("player", "sequencer", "sequencer", true)]    // ほかのモードの操作 → 切り替えて実行
    [InlineData("sequencer", "sequencer", "sequencer", true)] // 表示中のモードの操作 → そのまま実行
    [InlineData("player", "app", "player", true)]              // アプリ全体の操作 → 切り替えない
    public void 機能を探す_操作は必要ならモードを切り替えて実行(string current, string scope, string expectedMode, bool handled)
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        _seq.KeyHandler = _ => true;
        shell.SwitchModeCommand.Execute(current);
        int keyList = 0;
        shell.KeyListRequested += (_, _) => keyList++;
        string commandId = scope == "app" ? "App.KeyList" : "Sequencer.PlayStop";

        Assert.Equal(handled, shell.RunFeature(Op(scope, commandId)));
        Assert.Equal(expectedMode, shell.CurrentModeId);
        Assert.Equal(scope == "app" ? 1 : 0, keyList);
    }

    [Fact]
    public void 機能を探す_モードが処理しなければfalse()
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        _seq.KeyHandler = _ => false;
        Assert.False(shell.RunFeature(Op("sequencer", "Sequencer.PlayStop")));
        Assert.Equal("sequencer", shell.CurrentModeId);
    }

    [Theory]
    [InlineData("sequencer", "sequencer")] // モードあり → 切り替えて示す
    [InlineData(null, "player")]           // モードなし（アプリ全体の場所）→ 切り替えない
    public void 機能を探す_キーのない機能は場所を示す(string? modeId, string expectedMode)
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        Assert.True(shell.RunFeature(Place(modeId, modeId ?? "app")));   // 受け手なし
        Assert.Equal(expectedMode, shell.CurrentModeId);

        TourStep? shown = null;
        shell.FeatureLocateRequested += (_, step) => shown = step;
        FeatureEntry entry = Place(modeId, modeId ?? "app");
        Assert.True(shell.RunFeature(entry));
        Assert.Same(entry.Location, shown);
    }

    [Fact]
    public void 機能を探す_操作も場所もなければ何もしない()
    {
        ShellViewModel shell = CreateShell(new ShortcutHints());
        Assert.False(shell.RunFeature(new FeatureEntry("x", "x", "app", "説明", null, null, Array.Empty<string>())));
    }
}
