using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// シーケンサーに足したコマンド（複製・ツールの切り替え、Issue #167）の一覧・衝突・読み替えの試験。
/// </summary>
public class ShortcutPianoRollCommandTests
{
    private static readonly (string, string)[] Modes =
    {
        (ModeIds.Player, "プレイヤー"), (ModeIds.Synth, "シンセ"), (ModeIds.Sequencer, "シーケンサー"),
        (ModeIds.Recorder, "録音・エフェクト"), (ShortcutCatalog.SamplerScope, "サンプラー"),
    };

    private static readonly string[] NewIds = { "Sequencer.Duplicate", "Sequencer.ToolSelect", "Sequencer.ToolPencil", "Sequencer.ToolEraser", "Sequencer.ToolChord" };

    private readonly ShortcutCatalog _catalog = ShortcutCatalog.Create(Modes);

    private static KeyInput Down(string key) => new(key, true, false, false, false, false);

    [Theory]
    [InlineData("Sequencer.Duplicate", "D", true)]
    [InlineData("Sequencer.ToolSelect", "D1", false)]
    [InlineData("Sequencer.ToolPencil", "D2", false)]
    [InlineData("Sequencer.ToolEraser", "D3", false)]
    [InlineData("Sequencer.ToolChord", "D4", false)]
    public void 一覧_コマンドと初期値のキー(string id, string key, bool ctrl)
    {
        ShortcutCommand command = _catalog.Find(id)!;
        Assert.Equal(ModeIds.Sequencer, command.Scope);
        Assert.Equal(new[] { new KeyChord(key, Ctrl: ctrl) }, command.DefaultKeys);
    }

    [Theory]
    [InlineData(OsKind.Windows)]
    [InlineData(OsKind.MacOS)]
    public void 一覧_初期値は鍵盤や他のコマンドと重ならない(OsKind os)
    {
        ShortcutCatalog catalog = ShortcutCatalog.Create(Modes, os);
        var bindings = new ShortcutBindings(catalog);
        foreach (string id in NewIds)
        {
            KeyChord chord = catalog.Find(id)!.DefaultKeys[0];
            Assert.Empty(ShortcutConflicts.FindKeyConflicts(bindings, id, chord));
            Assert.Null(ShortcutConflicts.FindReserved(bindings, id, chord));
        }
    }

    [Fact]
    public void 表示_数字キーは数字で出す()
    {
        Assert.Equal("1", new KeyChord("D1").DisplayText);
    }

    [Fact]
    public void 振り分け_付け替えたキーはシーケンサーで元のキーに読み替える()
    {
        var bindings = new ShortcutBindings(_catalog);
        bindings.SetKeys("Sequencer.ToolPencil", new[] { new KeyChord("F6") });
        var router = new ShortcutRouter(bindings);

        KeyRoute route = router.Resolve(Down("F6"), ModeIds.Sequencer);
        Assert.Equal(KeyRouteKind.Translated, route.Kind);
        Assert.Equal("D2", route.Key!.Key);
        Assert.Equal(KeyRouteKind.Blocked, router.Resolve(Down("D2"), ModeIds.Sequencer).Kind);
    }
}
