using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.Tests;

/// <summary>
/// 録音・エフェクト、シンセ、サンプラーに足したコマンド（Issue #122）の一覧・振り分け・衝突の試験。
/// </summary>
public class ShortcutInstrumentCommandTests
{
    private static readonly (string, string)[] Modes =
    {
        (ModeIds.Player, "プレイヤー"), (ModeIds.Synth, "シンセ"), (ModeIds.Sequencer, "シーケンサー"),
        (ModeIds.Recorder, "録音・エフェクト"), (ShortcutCatalog.SamplerScope, "サンプラー"),
    };

    private readonly ShortcutCatalog _catalog = ShortcutCatalog.Create(Modes);

    private static KeyInput Down(string key) => new(key, true, false, false, false, false);

    [Theory]
    [InlineData("Recorder.RecordStop", ModeIds.Recorder, "R")]
    [InlineData("Recorder.PauseResume", ModeIds.Recorder, "Space")]
    [InlineData("Recorder.Tuner", ModeIds.Recorder, "T")]
    [InlineData("Synth.PreviousPreset", ModeIds.Synth, "Prior")]
    [InlineData("Synth.NextPreset", ModeIds.Synth, "Next")]
    [InlineData("Sampler.PreviousKit", ShortcutCatalog.SamplerScope, "Prior")]
    [InlineData("Sampler.NextKit", ShortcutCatalog.SamplerScope, "Next")]
    public void 一覧_コマンドと初期値のキー(string id, string scope, string key)
    {
        ShortcutCommand command = _catalog.Find(id)!;
        Assert.Equal(scope, command.Scope);
        Assert.Equal(new[] { new KeyChord(key) }, command.DefaultKeys);
    }

    [Fact]
    public void 一覧_IDは重ならず_初期値は鍵盤や他のコマンドと重ならない()
    {
        Assert.Equal(_catalog.Commands.Count, _catalog.Commands.Select(c => c.Id).Distinct().Count());
        var bindings = new ShortcutBindings(_catalog);
        foreach (string id in new[] { "Recorder.RecordStop", "Recorder.PauseResume", "Recorder.Tuner", "Synth.PreviousPreset", "Synth.NextPreset", "Sampler.PreviousKit", "Sampler.NextKit" })
        {
            KeyChord chord = _catalog.Find(id)!.DefaultKeys[0];
            Assert.Empty(ShortcutConflicts.FindKeyConflicts(bindings, id, chord));
            Assert.Null(ShortcutConflicts.FindReserved(bindings, id, chord));
        }
    }

    [Fact]
    public void 表示_PriorとNextはPageUpとPageDown()
    {
        Assert.Equal("PageUp", new KeyChord("Prior").DisplayText);
        Assert.Equal("PageDown", new KeyChord("Next").DisplayText);
    }

    [Fact]
    public void 振り分け_付け替えたキーは録音画面で元のキーに読み替え_元のキーは止める()
    {
        var bindings = new ShortcutBindings(_catalog);
        bindings.SetKeys("Recorder.RecordStop", new[] { new KeyChord("F9") });
        var router = new ShortcutRouter(bindings);

        KeyRoute route = router.Resolve(Down("F9"), ModeIds.Recorder);
        Assert.Equal(KeyRouteKind.Translated, route.Kind);
        Assert.Equal("R", route.Key!.Key);
        Assert.Equal("Recorder.RecordStop", route.CommandId);
        Assert.Equal(KeyRouteKind.Blocked, router.Resolve(Down("R"), ModeIds.Recorder).Kind);

        // 他のモードでは関係しない（プレイヤーの F9 はそのまま）
        Assert.Equal(KeyRouteKind.PassThrough, router.Resolve(Down("F9"), ModeIds.Player).Kind);
    }

    [Fact]
    public void MIDI_フットスイッチのCC64を録音開始停止に割り当てられる()
    {
        var bindings = new ShortcutBindings(_catalog);
        var pedal = new MidiTrigger(MidiTriggerKind.ControlChange, 0, 64);
        bindings.SetMidi("Recorder.RecordStop", pedal);
        var router = new ShortcutRouter(bindings);

        Assert.Equal("Recorder.RecordStop", router.ResolveMidi(pedal, ModeIds.Recorder)!.Id);
        Assert.Null(router.ResolveMidi(pedal, ModeIds.Player));   // 録音画面以外では動かない
        Assert.Equal("CC 64（ch1）", pedal.DisplayText);
    }
}
